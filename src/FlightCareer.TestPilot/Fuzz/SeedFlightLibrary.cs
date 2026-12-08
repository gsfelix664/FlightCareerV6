using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        string? AircraftModel = null);

    /// <summary>
    /// Carrega uma única vez os voos gravados usados como sementes pelo lote <c>fuzz</c>.
    /// </summary>
    public sealed class SeedFlightLibrary
    {
        private static readonly Regex InputSuffixRegex = new(@"-input\.jsonl(\.gz)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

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

        public static Task<SeedFlightLibrary> LoadAsync(IEnumerable<string> paths)
        {
            ArgumentNullException.ThrowIfNull(paths);

            var resolvedInputs = new List<(string InputPath, bool FromDirectory)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var rawPath in paths)
            {
                if (string.IsNullOrWhiteSpace(rawPath))
                {
                    continue;
                }

                string full = Path.GetFullPath(rawPath);
                if (Directory.Exists(full))
                {
                    var files = Directory.EnumerateFiles(full, "*-input.jsonl.gz", SearchOption.TopDirectoryOnly)
                        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
                    foreach (var file in files)
                    {
                        if (seen.Add(file))
                        {
                            resolvedInputs.Add((file, true));
                        }
                    }
                }
                else if (File.Exists(full))
                {
                    if (seen.Add(full))
                    {
                        resolvedInputs.Add((full, false));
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

            var seeds = new List<SeedFlight>(resolvedInputs.Count);
            foreach (var (inputPath, fromDirectory) in resolvedInputs)
            {
                try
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

                    seeds.Add(new SeedFlight(
                        ResolveFlightName(inputPath),
                        inputPath,
                        timeline,
                        ExtractFirstTelTitle(timeline)));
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
