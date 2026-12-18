using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlightCareer.Infrastructure.Services
{
    /// <summary>Uma linha do <c>-input.jsonl.gz</c>: segundos desde o início da gravação, tipo e conteúdo.</summary>
    public sealed record SimInputEntry(double OffsetSeconds, string Kind, JsonElement Data)
    {
        public DateTime Utc { get; init; }
        public T As<T>() => Data.Deserialize<T>(SimInputLogReader.JsonOptions)!;
    }

    /// <summary>Gravação lida inteira, com os marcadores do piloto para escolher de onde reproduzir.</summary>
    public sealed class SimInputLog
    {
        public IReadOnlyList<SimInputEntry> Entries { get; }
        public DateTime StartUtc => Entries.Count == 0 ? DateTime.MinValue : Entries[0].Utc;
        public double DurationSeconds => Entries.Count == 0 ? 0 : Entries[^1].OffsetSeconds;
        public IReadOnlyList<(double OffsetSeconds, string Text)> Marks { get; }
        /// <summary>Linhas ignoradas (fim do arquivo cortado se o app fechou no meio da gravação).</summary>
        public int SkippedLines { get; }

        public SimInputLog(IReadOnlyList<SimInputEntry> entries, int skippedLines)
        {
            Entries = entries;
            SkippedLines = skippedLines;
            Marks = entries
                .Where(e => e.Kind == "mark" && e.Data.TryGetProperty("text", out _))
                .Select(e => (e.OffsetSeconds, e.Data.GetProperty("text").GetString() ?? string.Empty))
                .ToList();
        }

        /// <summary>Índice da primeira entrada em ou depois de <paramref name="offsetSeconds"/>.</summary>
        public int IndexAt(double offsetSeconds)
        {
            for (int i = 0; i < Entries.Count; i++)
            {
                if (Entries[i].OffsetSeconds >= offsetSeconds) return i;
            }
            return Entries.Count;
        }
    }

    /// <summary>
    /// Lê a gravação da entrada do addon feita pelo <see cref="SimInputRecorder"/> (reprodução no modo Debug, TP-0).
    /// </summary>
    public static class SimInputLogReader
    {
        internal static readonly JsonSerializerOptions JsonOptions = new()
        {
            IncludeFields = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        public static SimInputLog Read(string path)
        {
            using var file = File.OpenRead(path);
            Stream stream = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
                ? new GZipStream(file, CompressionMode.Decompress)
                : file;
            using var reader = new StreamReader(stream);
            return Read(reader);
        }

        public static SimInputLog Read(TextReader reader)
        {
            var entries = new List<SimInputEntry>();
            int skipped = 0;
            DateTime? start = null;

            while (true)
            {
                string? line;
                try
                {
                    line = reader.ReadLine();
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException)
                {
                    // gzip cortado (app fechado sem parar o REC): usa o que foi lido até aqui
                    Debug.WriteLine($"[SimInputLogReader] Fim do arquivo ilegível: {ex.Message}");
                    skipped++;
                    break;
                }
                if (line == null) break;
                if (line.Length == 0) continue;

                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var root = doc.RootElement;
                    var parsed = DateTime.Parse(root.GetProperty("t").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                    var utc = parsed.Kind switch
                    {
                        DateTimeKind.Utc => parsed,
                        DateTimeKind.Local => parsed.ToUniversalTime(),
                        _ => DateTime.SpecifyKind(parsed, DateTimeKind.Utc)
                    };
                    start ??= utc;
                    entries.Add(new SimInputEntry(
                        (utc - start.Value).TotalSeconds,
                        root.GetProperty("k").GetString() ?? string.Empty,
                        root.GetProperty("d").Clone())
                    {
                        Utc = utc
                    });
                }
                catch (Exception ex) when (ex is JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
                {
                    Debug.WriteLine($"[SimInputLogReader] Linha ignorada: {ex.Message}");
                    skipped++;
                }
            }

            return new SimInputLog(entries, skipped);
        }
    }
}
