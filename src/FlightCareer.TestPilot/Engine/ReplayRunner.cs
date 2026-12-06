using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using FlightCareer.Domain.Sensors;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using FlightCareer.TestPilot.Audit;
using FlightCareer.UI.Services;

namespace FlightCareer.TestPilot.Engine
{
    public static class ReplayRunner
    {
        private static readonly Regex InputSuffixRegex = new(@"-input\.jsonl(\.gz)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static async Task<ReplayResult> RunAsync(ReplayOptions options, FlightTimeline? timeline = null)
        {
            ArgumentNullException.ThrowIfNull(options);

            var wall = Stopwatch.StartNew();
            var result = new ReplayResult();
            var logLines = new List<string>();

            string runDir = CreateRunDirectory(options.OutDir);
            result.RunDirectory = runDir;

            string flightsLogDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "flights");
            var beforeBlackboxes = SnapshotBlackboxes(flightsLogDir);

            string appErrorsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "app-errors.log");
            result.AppErrorsBytesBefore = File.Exists(appErrorsPath) ? new FileInfo(appErrorsPath).Length : 0L;

            if (timeline == null)
            {
                if (string.IsNullOrWhiteSpace(options.InputPath) || !File.Exists(options.InputPath))
                {
                    throw new FileNotFoundException($"Arquivo de entrada não encontrado: {options.InputPath}", options.InputPath);
                }

                var inputLog = SimInputLogReader.Read(options.InputPath);
                var recPaths = ResolveRecPaths(options.InputPath, options.RecPaths);
                var frames = new List<SensorFrame>();
                foreach (var recPath in recPaths)
                {
                    frames.AddRange(SensorLogReader.ReadFrames(recPath));
                }

                logLines.Add($"Entrada: {options.InputPath} ({inputLog.Entries.Count} pacotes, {inputLog.SkippedLines} ignorados)");
                logLines.Add($"RECs ({recPaths.Count}): {(recPaths.Count == 0 ? "(nenhum)" : string.Join(", ", recPaths.Select(Path.GetFileName)))} ({frames.Count} frames)");
                timeline = FlightTimeline.Build(inputLog, frames);
            }

            if (timeline.Events.Count == 0)
            {
                throw new InvalidOperationException("A linha do tempo está vazia.");
            }

            string dbPath = ResolveDatabasePath(options.DbPath);
            string workDir = Path.Combine(
                Path.GetTempPath(),
                "FlightCareer-TestPilot",
                $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}"[..24]);

            string workDbPath = await DatabaseCopy.CreateAsync(dbPath, workDir);
            logLines.Add($"Banco origem: {dbPath}");

            FlightPipeline? pipeline = null;
            try
            {
                DateTime startUtc = ResolveStartUtc(options.Start, timeline);
                logLines.Add($"Início da reprodução: {startUtc:O} (opção --start {options.Start})");

                pipeline = new FlightPipeline(workDbPath, timeline.StartUtc, options.Seed);

                SimTelemetry? lastTel = null;
                SimFuelState? lastFuel = null;
                SimWeightState? lastWeight = null;
                SimIntegrityState? lastIntegrity = null;
                SimFailureState? lastFailure = null;
                SensorFrame? lastFrame = null;

                int firstIdx = 0;
                while (firstIdx < timeline.Events.Count && timeline.Events[firstIdx].Utc < startUtc)
                {
                    var e = timeline.Events[firstIdx];
                    UpdateLastStates(e, ref lastTel, ref lastFuel, ref lastWeight, ref lastIntegrity, ref lastFailure, ref lastFrame);
                    firstIdx++;
                }

                if (!lastTel.HasValue)
                {
                    for (int i = firstIdx; i < timeline.Events.Count && timeline.Events[i].Utc == startUtc; i++)
                    {
                        UpdateLastStates(timeline.Events[i], ref lastTel, ref lastFuel, ref lastWeight, ref lastIntegrity, ref lastFailure, ref lastFrame);
                    }
                    lastTel ??= timeline.LastTelAtOrBefore(startUtc);
                }

                if (!lastTel.HasValue)
                {
                    throw new InvalidOperationException($"Nenhum pacote 'tel' encontrado até {startUtc:O}.");
                }

                pipeline.Clock.AdvanceTo(startUtc);

                if (lastFuel.HasValue) pipeline.Sim.InjectDebugFuel(lastFuel.Value);
                if (lastWeight.HasValue) pipeline.Sim.InjectDebugWeight(lastWeight.Value);
                if (lastIntegrity.HasValue) pipeline.Sim.InjectDebugIntegrity(lastIntegrity.Value);
                if (lastFailure.HasValue) pipeline.Sim.InjectDebugFailure(lastFailure.Value);
                if (lastFrame != null) pipeline.Frames.InjectDebugFrame(lastFrame);
                pipeline.Sim.SetDebugData(lastTel.Value);

                var track = ExtractTrack(timeline, firstIdx, startUtc, lastTel.Value);
                var finalGroundTel = timeline.FinalGroundTel();
                var prep = await FlightPreparation.PrepareAsync(
                    pipeline.Factory,
                    pipeline.PartCatalog,
                    pipeline.Clock,
                    options,
                    startUtc,
                    lastTel.Value,
                    lastWeight,
                    finalGroundTel,
                    track);

                result.Prepared = prep.Summary;
                result.Before = await CareerSnapshot.TakeAsync(
                    pipeline.Factory,
                    prep.Pilot.Id,
                    prep.Aircraft.Id,
                    prep.Mission.Id);

                foreach (var adj in prep.Summary.Adjustments)
                {
                    logLines.Add($"[AJUSTE] {adj}");
                }

                DateTime? activeStartUtc = null;
                DateTime? activeEndUtc = null;
                var finishedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

                pipeline.Monitor.OnAlert += (title, message, isCritical) =>
                {
                    string prefix = isCritical ? "[CRÍTICO]" : "[ALERTA]";
                    string line = $"{prefix} {title}: {message}";
                    result.Alerts.Add(line);
                    logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z {line}");
                };

                pipeline.Monitor.OnStatusChanged += status =>
                {
                    var nowUtc = pipeline.Clock.UtcNow;
                    result.StatusLog.Add((nowUtc, status));
                    logLines.Add($"{nowUtc:HH:mm:ss}Z [STATUS] {status}");

                    if (!activeStartUtc.HasValue && string.Equals(status, "VOO ATIVO", StringComparison.OrdinalIgnoreCase))
                    {
                        activeStartUtc = nowUtc;
                    }
                };

                pipeline.Monitor.OnFlightFinished += outcome =>
                {
                    result.Finished = true;
                    result.Outcome = outcome;
                    activeEndUtc ??= pipeline.Clock.UtcNow;
                    logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [FIM] Success={outcome.Success}, Receita={outcome.Revenue:F2}, XP={outcome.XP}, Msg={outcome.Message}");
                    finishedTcs.TrySetResult(true);
                };

                pipeline.Monitor.OnMonitoringCancelled += () =>
                {
                    result.Cancelled = true;
                    activeEndUtc ??= pipeline.Clock.UtcNow;
                    logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [CANCELADO] Monitoramento cancelado antes da decolagem.");
                    finishedTcs.TrySetResult(true);
                };

                pipeline.Monitor.OnTotalLoss += aircraft =>
                {
                    result.TotalLoss = true;
                    activeEndUtc ??= pipeline.Clock.UtcNow;
                    string line = $"[PERDA TOTAL] Aeronave {aircraft.Prefix}";
                    result.Alerts.Add(line);
                    logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z {line}");
                    finishedTcs.TrySetResult(true);
                };

                bool started = pipeline.Monitor.StartMonitoring(prep.Pilot, prep.Aircraft, new List<Mission> { prep.Mission });
                if (!started)
                {
                    result.Started = false;
                    result.StartBlockedReason = result.Alerts.LastOrDefault() ?? "StartMonitoring retornou false.";
                    logLines.Add($"[BLOQUEADO] {result.StartBlockedReason}");
                    return result;
                }

                result.Started = true;

                for (int i = firstIdx; i < timeline.Events.Count; i++)
                {
                    if (finishedTcs.Task.IsCompleted) break;

                    var e = timeline.Events[i];
                    pipeline.Clock.AdvanceTo(e.Utc);
                    UpdateLastStates(e, ref lastTel, ref lastFuel, ref lastWeight, ref lastIntegrity, ref lastFailure, ref lastFrame);

                    InputDispatcher.Dispatch(pipeline, e, result);
                    result.EventsDelivered++;

                    if (e.Input is { Kind: "mark" })
                    {
                        logLines.Add($"{e.Utc:HH:mm:ss}Z [MARCA] {result.Marks[^1]}");
                    }

                    await Task.Yield();
                }

                for (int sec = 1; sec <= 6 && !finishedTcs.Task.IsCompleted; sec++)
                {
                    pipeline.Clock.Advance(TimeSpan.FromSeconds(1));
                    if (lastFuel.HasValue) pipeline.Sim.InjectDebugFuel(lastFuel.Value);
                    if (lastWeight.HasValue) pipeline.Sim.InjectDebugWeight(lastWeight.Value);
                    if (lastIntegrity.HasValue) pipeline.Sim.InjectDebugIntegrity(lastIntegrity.Value);
                    if (lastTel.HasValue) pipeline.Sim.SetDebugData(lastTel.Value);
                    await Task.Yield();
                }

                if (!finishedTcs.Task.IsCompleted)
                {
                    var completed = await Task.WhenAny(finishedTcs.Task, Task.Delay(TimeSpan.FromSeconds(60)));
                    if (completed != finishedTcs.Task)
                    {
                        result.Finished = false;
                        logLines.Add($"{pipeline.Clock.UtcNow:HH:mm:ss}Z [TIMEOUT] Voo não terminou em 60 s de relógio real.");
                    }
                }

                if (activeStartUtc.HasValue)
                {
                    var end = activeEndUtc ?? pipeline.Clock.UtcNow;
                    result.VirtualFlightSeconds = Math.Max(0.0, (end - activeStartUtc.Value).TotalSeconds);
                }

                if (lastTel.HasValue)
                {
                    double finalEx1 = lastWeight.HasValue ? lastWeight.Value.FuelTotalGallonsEx1 : 0.0;
                    result.FinalOnboardFuelGallons = SimLoadMath.TotalFuelGallons(
                        finalEx1,
                        lastTel.Value.FuelTotalGallons,
                        lastTel.Value.UnusableFuelGallons);
                }

                result.After = await CareerSnapshot.TakeAsync(
                    pipeline.Factory,
                    prep.Pilot.Id,
                    prep.Aircraft.Id,
                    prep.Mission.Id,
                    result.Before.TransactionIds,
                    result.Before.FlightIds);

                result.BlackboxPath = FindUpdatedBlackbox(flightsLogDir, beforeBlackboxes);
                return result;
            }
            finally
            {
                wall.Stop();
                result.WallSeconds = wall.Elapsed.TotalSeconds;

                pipeline?.Dispose();
                result.AppErrorsNewText = ReadAppErrorsDelta(appErrorsPath, result.AppErrorsBytesBefore, maxBytes: 4096);
                result.BlackboxPath ??= FindUpdatedBlackbox(flightsLogDir, beforeBlackboxes);
                DatabaseCopy.Cleanup(workDir, workDbPath, options.KeepDb, runDir, line => logLines.Add(line));

                try
                {
                    await File.WriteAllLinesAsync(Path.Combine(runDir, "execucao.log"), logLines, Encoding.UTF8);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ReplayRunner] Falha ao gravar execucao.log: {ex.Message}");
                }
            }
        }

        private static List<(DateTime Utc, SimTelemetry Tel)> ExtractTrack(
            FlightTimeline timeline,
            int firstIdx,
            DateTime startUtc,
            SimTelemetry startTel)
        {
            var track = new List<(DateTime Utc, SimTelemetry Tel)>();
            if (IsValidPosition(startTel))
            {
                track.Add((startUtc, startTel));
            }

            for (int i = firstIdx; i < timeline.Events.Count; i++)
            {
                var e = timeline.Events[i];
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (IsValidPosition(tel))
                {
                    track.Add((e.Utc, tel));
                }
            }

            return track;
        }

        private static bool IsValidPosition(in SimTelemetry tel)
        {
            if (!double.IsFinite(tel.Latitude) || !double.IsFinite(tel.Longitude)) return false;
            bool invalid = Math.Abs(tel.Latitude) < 0.001 &&
                           (Math.Abs(tel.Longitude) < 0.001 || Math.Abs(Math.Abs(tel.Longitude) - 90.0) < 0.01);
            return !invalid;
        }

        private static string ReadAppErrorsDelta(string appErrorsPath, long bytesBefore, int maxBytes)
        {
            try
            {
                if (!File.Exists(appErrorsPath)) return string.Empty;

                using var fs = new FileStream(appErrorsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                long length = fs.Length;
                if (length == 0) return string.Empty;

                long offset = length >= bytesBefore ? bytesBefore : 0L;
                long delta = length - offset;
                if (delta <= 0) return string.Empty;

                int toRead = (int)Math.Min(delta, maxBytes);
                fs.Seek(offset, SeekOrigin.Begin);
                byte[] buffer = new byte[toRead];
                int totalRead = 0;
                while (totalRead < toRead)
                {
                    int n = fs.Read(buffer, totalRead, toRead - totalRead);
                    if (n <= 0) break;
                    totalRead += n;
                }

                return totalRead > 0 ? Encoding.UTF8.GetString(buffer, 0, totalRead) : string.Empty;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ReplayRunner] Falha ao ler delta de app-errors.log: {ex.Message}");
                return string.Empty;
            }
        }

        private static void UpdateLastStates(
            TimelineEvent e,
            ref SimTelemetry? lastTel,
            ref SimFuelState? lastFuel,
            ref SimWeightState? lastWeight,
            ref SimIntegrityState? lastIntegrity,
            ref SimFailureState? lastFailure,
            ref SensorFrame? lastFrame)
        {
            if (e.Frame != null)
            {
                lastFrame = e.Frame;
                return;
            }

            if (e.Input == null) return;

            switch (e.Input.Kind)
            {
                case "tel": lastTel = e.Input.As<SimTelemetry>(); break;
                case "fuel": lastFuel = e.Input.As<SimFuelState>(); break;
                case "weight": lastWeight = e.Input.As<SimWeightState>(); break;
                case "integrity": lastIntegrity = e.Input.As<SimIntegrityState>(); break;
                case "failure": lastFailure = e.Input.As<SimFailureState>(); break;
            }
        }

        private static DateTime ResolveStartUtc(string startOption, FlightTimeline timeline)
        {
            if (string.IsNullOrWhiteSpace(startOption) ||
                string.Equals(startOption.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
            {
                return timeline.FindAutoStartUtc();
            }

            string normalized = startOption.Trim().Replace(',', '.');
            if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) ||
                !double.IsFinite(seconds) ||
                seconds < 0)
            {
                throw new ArgumentException($"Valor inválido para --start: '{startOption}'. Use 'auto' ou segundos >= 0.");
            }

            return timeline.StartUtc.AddSeconds(seconds);
        }

        private static List<string> ResolveRecPaths(string inputPath, IReadOnlyList<string> explicitRecPaths)
        {
            if (explicitRecPaths.Count > 0)
            {
                foreach (var p in explicitRecPaths)
                {
                    if (!File.Exists(p))
                    {
                        throw new FileNotFoundException($"Arquivo REC não encontrado: {p}", p);
                    }
                }
                return explicitRecPaths.ToList();
            }

            string fullInput = Path.GetFullPath(inputPath);
            string dir = Path.GetDirectoryName(fullInput) ?? ".";
            string fileName = Path.GetFileName(fullInput);

            if (!InputSuffixRegex.IsMatch(fileName))
            {
                return new List<string>();
            }

            string prefix = InputSuffixRegex.Replace(fileName, string.Empty);
            var found = new List<string>();

            string firstCsv = Path.Combine(dir, $"{prefix}.csv");
            if (File.Exists(firstCsv)) found.Add(firstCsv);

            var numbered = new List<(int Index, string Path)>();
            var partRegex = new Regex($"^{Regex.Escape(prefix)}-(\\d+)\\.csv$", RegexOptions.IgnoreCase);
            foreach (var candidate in Directory.EnumerateFiles(dir, $"{prefix}-*.csv"))
            {
                var m = partRegex.Match(Path.GetFileName(candidate));
                if (m.Success && int.TryParse(m.Groups[1].Value, out int n))
                {
                    numbered.Add((n, candidate));
                }
            }

            foreach (var item in numbered.OrderBy(x => x.Index))
            {
                found.Add(item.Path);
            }

            return found;
        }

        private static string ResolveDatabasePath(string? dbOption)
        {
            if (!string.IsNullOrWhiteSpace(dbOption))
            {
                string explicitPath = Path.GetFullPath(dbOption);
                if (!File.Exists(explicitPath))
                {
                    throw new FileNotFoundException($"Banco de dados não encontrado: {explicitPath}", explicitPath);
                }
                return explicitPath;
            }

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string slnPath = Path.Combine(dir.FullName, "src", "FlightCareer.slnx");
                if (File.Exists(slnPath))
                {
                    string candidate = Path.Combine(dir.FullName, "src", "FlightCareer.UI", "bin", "Debug", "net10.0-windows", "flightcareer.db");
                    if (File.Exists(candidate)) return candidate;
                    throw new FileNotFoundException(
                        $"Banco padrão não encontrado em '{candidate}'. Informe --db <caminho do flightcareer.db>.",
                        candidate);
                }
                dir = dir.Parent;
            }

            throw new FileNotFoundException("Solução src/FlightCareer.slnx não encontrada para localizar o banco padrão. Informe --db <caminho>.");
        }

        private static string CreateRunDirectory(string? outOption)
        {
            string baseOut = string.IsNullOrWhiteSpace(outOption)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "test-pilot")
                : Path.GetFullPath(outOption);

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string runDir = Path.Combine(baseOut, stamp);
            int suffix = 2;
            while (Directory.Exists(runDir))
            {
                runDir = Path.Combine(baseOut, $"{stamp}-{suffix++}");
            }

            Directory.CreateDirectory(runDir);
            return runDir;
        }

        private static Dictionary<string, DateTime> SnapshotBlackboxes(string flightsLogDir)
        {
            var dict = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(flightsLogDir)) return dict;

            foreach (var file in Directory.EnumerateFiles(flightsLogDir, "*.csv"))
            {
                dict[file] = File.GetLastWriteTimeUtc(file);
            }
            return dict;
        }

        private static string? FindUpdatedBlackbox(string flightsLogDir, Dictionary<string, DateTime> before)
        {
            if (!Directory.Exists(flightsLogDir)) return null;

            return Directory.EnumerateFiles(flightsLogDir, "*.csv")
                .Where(f => !before.TryGetValue(f, out var prev) || File.GetLastWriteTimeUtc(f) > prev)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
    }
}
