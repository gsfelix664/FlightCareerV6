using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FlightCareer.TestPilot.Engine;

namespace FlightCareer.TestPilot.Audit
{
    public sealed record OriginalBlackboxInfo(
        string Path,
        string FileName,
        DateTime FirstDataLocal,
        string? FinalStatus);

    /// <summary>
    /// Lê e localiza arquivos blackbox gravados pelo app (<c>flight_*.csv</c>) para inferir o desfecho esperado de uma perna.
    /// </summary>
    public static class OriginalBlackbox
    {
        private const string StatusPrefix = "# Status Final:";

        public static OriginalBlackboxInfo? Read(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                DateTime? firstDataLocal = null;
                string? finalStatus = null;

                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;

                    string trimmed = line.Trim();
                    if (trimmed.StartsWith('#'))
                    {
                        if (trimmed.StartsWith(StatusPrefix, StringComparison.OrdinalIgnoreCase))
                        {
                            string status = trimmed[StatusPrefix.Length..].Trim();
                            if (!string.IsNullOrEmpty(status))
                            {
                                finalStatus = status;
                            }
                        }
                        continue;
                    }

                    if (!firstDataLocal.HasValue)
                    {
                        int sep = line.IndexOf(';');
                        string firstCol = sep >= 0 ? line[..sep].Trim() : trimmed;
                        if (DateTime.TryParseExact(
                            firstCol,
                            "yyyy-MM-dd HH:mm:ss",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out var parsed))
                        {
                            firstDataLocal = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
                        }
                    }
                }

                if (!firstDataLocal.HasValue)
                {
                    return null;
                }

                return new OriginalBlackboxInfo(
                    path,
                    System.IO.Path.GetFileName(path),
                    firstDataLocal.Value,
                    finalStatus);
            }
            catch (IOException ex)
            {
                Debug.WriteLine($"[OriginalBlackbox] Falha de leitura em '{path}': {ex.Message}");
                return null;
            }
        }

        public static string? ReadFinalStatus(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                string? finalStatus = null;
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith(StatusPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        string status = trimmed[StatusPrefix.Length..].Trim();
                        if (!string.IsNullOrEmpty(status))
                        {
                            finalStatus = status;
                        }
                    }
                }

                return finalStatus;
            }
            catch (IOException ex)
            {
                Debug.WriteLine($"[OriginalBlackbox] Falha ao ler status final de '{path}': {ex.Message}");
                return null;
            }
        }

        public static OriginalBlackboxInfo? Find(string dir, DateTime legStartUtc, DateTime legEndUtc, TimeZoneInfo tz)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                return null;
            }
            ArgumentNullException.ThrowIfNull(tz);

            DateTime startUtc = ToUtc(legStartUtc);
            DateTime endUtc = ToUtc(legEndUtc);
            DateTime windowStartUtc = startUtc.AddSeconds(-60.0);
            DateTime windowEndUtc = endUtc;

            var candidates = new List<(DateTime FirstUtc, OriginalBlackboxInfo Info)>();

            foreach (var file in Directory.EnumerateFiles(dir, "flight_*.csv", SearchOption.TopDirectoryOnly))
            {
                var info = Read(file);
                if (info == null) continue;

                DateTime local = DateTime.SpecifyKind(info.FirstDataLocal, DateTimeKind.Unspecified);
                if (tz.IsInvalidTime(local))
                {
                    local = local.AddHours(1);
                }

                DateTime firstUtc = TimeZoneInfo.ConvertTimeToUtc(local, tz);
                if (firstUtc >= windowStartUtc && firstUtc <= windowEndUtc)
                {
                    candidates.Add((firstUtc, info));
                }
            }

            return candidates
                .OrderBy(c => c.FirstUtc)
                .ThenBy(c => c.Info.FileName, StringComparer.OrdinalIgnoreCase)
                .Select(c => c.Info)
                .FirstOrDefault();
        }

        public static string NormalizeExpect(string? expectOption)
        {
            if (string.IsNullOrWhiteSpace(expectOption))
            {
                return "auto";
            }

            string norm = expectOption.Trim().ToLowerInvariant();
            return norm switch
            {
                "auto" or "concluido" or "forcado" or "perda" => norm,
                _ => throw new ArgumentException(
                    $"Valor inválido para --expect: '{expectOption}'. Use auto, concluido, forcado ou perda.",
                    nameof(expectOption))
            };
        }

        public static string FormatOutcome(ExpectedOutcome outcome) => outcome switch
        {
            ExpectedOutcome.Concluido => "concluido",
            ExpectedOutcome.Forcado => "forcado",
            ExpectedOutcome.Perda => "perda",
            _ => outcome.ToString().ToLowerInvariant()
        };

        public static (ExpectedOutcome Outcome, string Source) ResolveExpectedOutcome(
            string? expectOption,
            string? blackboxDir,
            DateTime legStartUtc,
            DateTime legEndUtc,
            TimeZoneInfo? tz = null)
        {
            string norm = NormalizeExpect(expectOption);
            if (norm != "auto")
            {
                ExpectedOutcome explicitOutcome = norm switch
                {
                    "concluido" => ExpectedOutcome.Concluido,
                    "forcado" => ExpectedOutcome.Forcado,
                    "perda" => ExpectedOutcome.Perda,
                    _ => ExpectedOutcome.Concluido
                };
                return (explicitOutcome, "--expect");
            }

            if (string.IsNullOrWhiteSpace(blackboxDir))
            {
                return (ExpectedOutcome.Concluido, "padrão (blackbox original não encontrado)");
            }

            var found = Find(blackboxDir, legStartUtc, legEndUtc, tz ?? TimeZoneInfo.Local);
            if (found == null)
            {
                return (ExpectedOutcome.Concluido, "padrão (blackbox original não encontrado)");
            }

            string status = found.FinalStatus?.Trim() ?? string.Empty;
            if (string.Equals(status, "VOO_CONCLUIDO", StringComparison.OrdinalIgnoreCase))
            {
                return (ExpectedOutcome.Concluido, $"blackbox {found.FileName}");
            }
            if (string.Equals(status, "POUSO_FORCADO", StringComparison.OrdinalIgnoreCase))
            {
                return (ExpectedOutcome.Forcado, $"blackbox {found.FileName}");
            }
            if (string.Equals(status, "PERDA_TOTAL_DESTRUIDA", StringComparison.OrdinalIgnoreCase))
            {
                return (ExpectedOutcome.Perda, $"blackbox {found.FileName}");
            }

            string raw = string.IsNullOrWhiteSpace(status) ? "(ausente)" : status;
            return (ExpectedOutcome.Concluido, $"padrão (status original {raw} não tratado)");
        }

        private static DateTime ToUtc(DateTime dt) => dt.Kind switch
        {
            DateTimeKind.Utc => dt,
            DateTimeKind.Local => dt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
        };
    }
}
