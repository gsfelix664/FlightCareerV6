using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Sensors;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using FlightCareer.TestPilot.Engine;

namespace FlightCareer.TestPilot.Fuzz
{
    public sealed record HangarAircraft(string Prefix, string Model);

    public sealed record SeedFlight(
        string Name,
        string InputPath,
        FlightTimeline Timeline,
        string? AircraftTitle = null,
        string? AircraftModel = null,
        string Start = "auto",
        string Expect = "auto",
        bool IsChainable = false,
        string? ChainExpect = null);

    /// <summary>
    /// Carrega uma única vez os voos gravados usados como sementes pelo lote <c>fuzz</c>.
    /// </summary>
    public sealed class SeedFlightLibrary
    {
        private static readonly Regex InputSuffixRegex = new(@"-input\.jsonl(\.gz)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex StartSuffixRegex = new(@"^(auto|\d+([.,]\d+)?)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public IReadOnlyList<SeedFlight> Flights { get; }

        public SeedFlightLibrary(IEnumerable<SeedFlight> flights)
        {
            ArgumentNullException.ThrowIfNull(flights);
            var list = flights.ToList();
            if (list.Count == 0)
            {
                throw new ArgumentException("Nenhuma semente de voo informada.", nameof(flights));
            }
            Flights = list;
        }

        public static string DefaultSensorLogsDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightCareer", "sensor-logs");

        public static (string Path, string Start) ParseFlightSpec(string rawSpec)
        {
            var (path, start, _) = ParseFlightSpecInternal(rawSpec);
            return (path, start);
        }

        private static (string Path, string Start, bool HasAtSuffix) ParseFlightSpecInternal(string rawSpec)
        {
            if (string.IsNullOrWhiteSpace(rawSpec))
            {
                return (string.Empty, "auto", false);
            }

            string trimmed = rawSpec.Trim();
            int atIdx = trimmed.LastIndexOf('@');
            if (atIdx > 0)
            {
                string suffix = trimmed[(atIdx + 1)..];
                if (StartSuffixRegex.IsMatch(suffix))
                {
                    string start = string.Equals(suffix, "auto", StringComparison.OrdinalIgnoreCase)
                        ? "auto"
                        : suffix;
                    return (trimmed[..atIdx], start, true);
                }
            }

            return (trimmed, "auto", false);
        }

        private static string NormalizeStartKey(string start)
        {
            if (string.IsNullOrWhiteSpace(start) || string.Equals(start, "auto", StringComparison.OrdinalIgnoreCase))
            {
                return "auto";
            }

            string normalized = start.Trim().Replace(',', '.');
            return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
                ? seconds.ToString("G", CultureInfo.InvariantCulture)
                : normalized;
        }

        public static Task<SeedFlightLibrary> LoadAsync(IEnumerable<string> paths)
        {
            ArgumentNullException.ThrowIfNull(paths);

            var resolvedInputs = new List<(string InputPath, string Start, bool FromDirectory)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var rawPath in paths)
            {
                if (string.IsNullOrWhiteSpace(rawPath))
                {
                    continue;
                }

                var (parsedPath, start, hasAtSuffix) = ParseFlightSpecInternal(rawPath);
                string full = Path.GetFullPath(parsedPath);
                if (Directory.Exists(full))
                {
                    if (hasAtSuffix)
                    {
                        throw new ArgumentException($"Pasta de sementes não aceita sufixo '@início': '{rawPath}'.", nameof(paths));
                    }

                    var files = Directory.EnumerateFiles(full, "*-input.jsonl.gz", SearchOption.TopDirectoryOnly)
                        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
                    foreach (var file in files)
                    {
                        if (seen.Add($"{file}|auto"))
                        {
                            resolvedInputs.Add((file, "auto", true));
                        }
                    }
                }
                else if (File.Exists(full))
                {
                    string key = $"{full}|{NormalizeStartKey(start)}";
                    if (seen.Add(key))
                    {
                        resolvedInputs.Add((full, start, false));
                    }
                }
                else
                {
                    throw new FileNotFoundException($"Arquivo ou pasta de sementes não encontrado: {rawPath}", rawPath);
                }
            }

            if (resolvedInputs.Count == 0)
            {
                throw new FileNotFoundException("Nenhum arquivo '*-input.jsonl.gz' encontrado nas sementes informadas.");
            }

            var loadedTimelines = new Dictionary<string, (FlightTimeline Timeline, string? Title)>(StringComparer.OrdinalIgnoreCase);
            var seeds = new List<SeedFlight>(resolvedInputs.Count);
            foreach (var (inputPath, start, fromDirectory) in resolvedInputs)
            {
                try
                {
                    if (!loadedTimelines.TryGetValue(inputPath, out var cached))
                    {
                        var inputLog = SimInputLogReader.Read(inputPath);
                        var recPaths = ReplayRunner.ResolveRecPaths(inputPath, Array.Empty<string>());
                        var frames = new List<SensorFrame>();
                        foreach (var recPath in recPaths)
                        {
                            frames.AddRange(SensorLogReader.ReadFrames(recPath));
                        }

                        var timeline = FlightTimeline.Build(inputLog, frames);
                        if (timeline.Events.Count == 0)
                        {
                            throw new InvalidOperationException($"A semente '{inputPath}' produziu uma linha do tempo vazia.");
                        }

                        cached = (timeline, ExtractFirstTelTitle(timeline));
                        loadedTimelines[inputPath] = cached;
                    }

                    string baseName = ResolveFlightName(inputPath);
                    string seedName = string.Equals(start, "auto", StringComparison.OrdinalIgnoreCase)
                        ? baseName
                        : $"{baseName}@{start}";

                    bool isChainable = ReplayRunner.TryResolveChainWindows(cached.Timeline, start, out _, out _);

                    seeds.Add(new SeedFlight(
                        seedName,
                        inputPath,
                        cached.Timeline,
                        cached.Title,
                        Start: start,
                        IsChainable: isChainable));
                }
                catch (IOException ex) when (fromDirectory)
                {
                    Debug.WriteLine($"[SeedFlightLibrary] Semente ignorada por estar em uso '{inputPath}': {ex.Message}");
                    Console.Error.WriteLine($"[AVISO] Semente ignorada (em uso por outro processo): {Path.GetFileName(inputPath)}");
                }
            }

            if (seeds.Count == 0)
            {
                throw new FileNotFoundException("Nenhuma semente legível encontrada (arquivos ausentes ou em uso por outro processo).");
            }

            return Task.FromResult(new SeedFlightLibrary(seeds));
        }

        public static string? ExtractFirstTelTitle(FlightTimeline timeline)
        {
            if (timeline == null) return null;

            foreach (var e in timeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (!string.IsNullOrWhiteSpace(tel.Title))
                {
                    return tel.Title.Trim();
                }
            }

            return null;
        }

        public static string? ResolveModelFromTitle(string? title, IEnumerable<string> knownModels)
        {
            if (string.IsNullOrWhiteSpace(title) || knownModels == null)
            {
                return null;
            }

            string trimmedTitle = title.Trim();
            return knownModels
                .Where(m => !string.IsNullOrWhiteSpace(m) &&
                            trimmedTitle.StartsWith(m.Trim(), StringComparison.OrdinalIgnoreCase))
                .Select(m => m.Trim())
                .OrderByDescending(m => m.Length)
                .FirstOrDefault();
        }

        private static string ResolveFlightName(string inputPath)
        {
            string fileName = Path.GetFileName(inputPath);
            if (InputSuffixRegex.IsMatch(fileName))
            {
                return InputSuffixRegex.Replace(fileName, string.Empty);
            }
            return Path.GetFileNameWithoutExtension(fileName);
        }
    }
}
