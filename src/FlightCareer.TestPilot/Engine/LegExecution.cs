using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Sensors;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.TestPilot.Audit;

namespace FlightCareer.TestPilot.Engine
{
    /// <summary>
    /// Gerencia a execução de uma perna sobre um <see cref="FlightPipeline"/>: assinatura do monitor,
    /// acumuladores de tempo, entrega de eventos, espera do fim e fechamento das métricas da perna.
    /// </summary>
    internal sealed class LegExecution
    {
        private readonly FlightPipeline _pipeline;
        private readonly SimStateCursor _cursor;
        private readonly List<string> _logLines;
        private readonly bool _useLegPrefix;

        private ReplayResult _leg;
        private DateTime? _activeStartUtc;
        private DateTime? _activeEndUtc;
        private DateTime? _simAccUtc;
        private TaskCompletionSource<bool> _finishedTcs;

        public LegExecution(
            FlightPipeline pipeline,
            SimStateCursor cursor,
            ReplayResult initialLeg,
            List<string> logLines,
            bool useLegPrefix)
        {
            _pipeline = pipeline;
            _cursor = cursor;
            _leg = initialLeg;
            _logLines = logLines;
            _useLegPrefix = useLegPrefix;
            _finishedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            SubscribeMonitorEvents();
        }

        public bool IsFinished => _finishedTcs.Task.IsCompleted;

        public bool IsFlightActive => _activeStartUtc.HasValue && !_activeEndUtc.HasValue;

        private string LegTag => _useLegPrefix ? $"[P{_leg.LegIndex}] " : string.Empty;

        private void SubscribeMonitorEvents()
        {
            _pipeline.Monitor.OnAlert += (title, message, isCritical) =>
            {
                string prefix = isCritical ? "[CRÍTICO]" : "[ALERTA]";
                string line = $"{prefix} {title}: {message}";
                _leg.Alerts.Add(line);
                _logLines.Add($"{_pipeline.Clock.UtcNow:HH:mm:ss}Z {LegTag}{line}");
            };

            _pipeline.Monitor.OnStatusChanged += status =>
            {
                var nowUtc = _pipeline.Clock.UtcNow;
                _leg.StatusLog.Add((nowUtc, status));
                _logLines.Add($"{nowUtc:HH:mm:ss}Z {LegTag}[STATUS] {status}");

                if (!_activeStartUtc.HasValue && string.Equals(status, "VOO ATIVO", StringComparison.OrdinalIgnoreCase))
                {
                    _activeStartUtc = nowUtc;
                }
            };

            _pipeline.Monitor.OnFlightFinished += outcome =>
            {
                _leg.Finished = true;
                _leg.Outcome = outcome;
                _activeEndUtc ??= _pipeline.Clock.UtcNow;
                _logLines.Add($"{_pipeline.Clock.UtcNow:HH:mm:ss}Z {LegTag}[FIM] Success={outcome.Success}, Receita={outcome.Revenue:F2}, XP={outcome.XP}, Msg={outcome.Message}");
                _finishedTcs.TrySetResult(true);
            };

            _pipeline.Monitor.OnMonitoringCancelled += () =>
            {
                _leg.Cancelled = true;
                _activeEndUtc ??= _pipeline.Clock.UtcNow;
                _logLines.Add($"{_pipeline.Clock.UtcNow:HH:mm:ss}Z {LegTag}[CANCELADO] Monitoramento cancelado antes da decolagem.");
                _finishedTcs.TrySetResult(true);
            };

            _pipeline.Monitor.OnTotalLoss += aircraft =>
            {
                _leg.TotalLoss = true;
                _activeEndUtc ??= _pipeline.Clock.UtcNow;
                string line = $"[PERDA TOTAL] Aeronave {aircraft.Prefix}";
                _leg.Alerts.Add(line);
                _logLines.Add($"{_pipeline.Clock.UtcNow:HH:mm:ss}Z {LegTag}{line}");
                _finishedTcs.TrySetResult(true);
            };
        }

        public void SwitchLeg(ReplayResult nextLeg)
        {
            _leg = nextLeg;
            _activeStartUtc = null;
            _activeEndUtc = null;
            _simAccUtc = null;
            _finishedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public void ResetSimTimeAnchor()
        {
            if (_simAccUtc.HasValue)
            {
                _simAccUtc = _pipeline.Clock.UtcNow;
            }
        }

        public void DeliverEvent(TimelineEvent e, TimeSpan clockShift = default)
        {
            DateTime effectiveUtc = clockShift == TimeSpan.Zero ? e.Utc : e.Utc + clockShift;
            if (effectiveUtc > _pipeline.Clock.UtcNow)
            {
                _pipeline.Clock.AdvanceTo(effectiveUtc);
            }

            _cursor.Update(e);
            if (e.Input is { Kind: "tel" } && _cursor.LastTel.HasValue && IsFlightActive)
            {
                // Tempo de jogo como o FlightMonitor: intervalo entre pacotes de telemetria × SIMULATION RATE,
                // com o salto limitado em 10 s (pausa do simulador sem telemetria não conta); slew e
                // congelamentos não contam (motionPaused do monitor).
                DateTime simNowUtc = _pipeline.Clock.UtcNow;
                if (_simAccUtc.HasValue && !_cursor.IsMotionFrozen)
                {
                    _leg.SimFlightSeconds += SimTimeStep.ToSimSeconds((simNowUtc - _simAccUtc.Value).TotalSeconds, _cursor.LastTel.Value.SimulationRate);
                }
                _simAccUtc = simNowUtc;
            }

            var dispatchedEvent = clockShift > TimeSpan.Zero && e.Frame != null
                ? new TimelineEvent(effectiveUtc, null, new SensorFrame(e.Frame.Values, effectiveUtc, e.Frame.SimulationRate))
                : e;

            InputDispatcher.Dispatch(_pipeline, dispatchedEvent, _leg);
            _leg.EventsDelivered++;

            if (e.Input is { Kind: "mark" })
            {
                _logLines.Add($"{effectiveUtc:HH:mm:ss}Z {LegTag}[MARCA] {_leg.Marks[^1]}");
            }
        }

        public async Task<(int NextIndex, bool StoppedAtCutoff)> DeliverRangeAsync(
            FlightTimeline timeline,
            int startIndex,
            DateTime? stopAtUtc = null)
        {
            int idx = startIndex;
            bool stoppedAtCutoff = false;
            for (; idx < timeline.Events.Count && !IsFinished; idx++)
            {
                var e = timeline.Events[idx];
                if (stopAtUtc.HasValue && e.Utc >= stopAtUtc.Value)
                {
                    stoppedAtCutoff = true;
                    break;
                }

                DeliverEvent(e);
                await Task.Yield();
            }

            return (idx, stoppedAtCutoff);
        }

        public async Task WaitForFinishAsync()
        {
            for (int sec = 1; sec <= 6 && !_finishedTcs.Task.IsCompleted; sec++)
            {
                _pipeline.Clock.Advance(TimeSpan.FromSeconds(1));
                _cursor.InjectInto(_pipeline, includeFailure: false, includeFrame: false);
                await Task.Yield();
            }

            if (!_finishedTcs.Task.IsCompleted)
            {
                var completed = await Task.WhenAny(_finishedTcs.Task, Task.Delay(TimeSpan.FromSeconds(60)));
                if (completed != _finishedTcs.Task)
                {
                    _leg.Finished = false;
                    _logLines.Add($"{_pipeline.Clock.UtcNow:HH:mm:ss}Z {LegTag}[TIMEOUT] Voo não terminou em 60 s de relógio real.");
                }
            }
        }

        public void RecordVirtualFlightSeconds()
        {
            if (_activeStartUtc.HasValue)
            {
                var end = _activeEndUtc ?? _pipeline.Clock.UtcNow;
                _leg.VirtualFlightSeconds = Math.Max(0.0, (end - _activeStartUtc.Value).TotalSeconds);
            }
        }

        public void CloseLeg(string flightsLogDir, Dictionary<string, DateTime> beforeBlackboxes)
        {
            RecordVirtualFlightSeconds();
            if (_cursor.ComputeTotalOnboardFuelGallons() is double onboardFuel)
            {
                _leg.FinalOnboardFuelGallons = onboardFuel;
            }
            _leg.UnpaidFuelGallons = _pipeline.Monitor.UnpaidFuelGallons;
            _leg.FinalMonitorStatus = _pipeline.Monitor.CurrentStatus;
            _leg.BlackboxPath = FindUpdatedBlackbox(flightsLogDir, beforeBlackboxes);
        }

        public static Task<CareerSnapshot> TakeSnapshotAsync(
            FlightPipeline pipeline,
            PreparedFlightContext prep,
            CareerSnapshot? previous = null)
        {
            return CareerSnapshot.TakeAsync(
                pipeline.Factory,
                prep.Pilot.Id,
                prep.Aircraft.Id,
                prep.Mission.Id,
                previous?.TransactionIds,
                previous?.FlightIds,
                pipeline.PartCatalog,
                pipeline.ComponentCatalog,
                pipeline.LimitResolver);
        }

        public static Dictionary<string, DateTime> SnapshotBlackboxes(string flightsLogDir)
        {
            var dict = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(flightsLogDir)) return dict;

            foreach (var file in Directory.EnumerateFiles(flightsLogDir, "*.csv"))
            {
                dict[file] = File.GetLastWriteTimeUtc(file);
            }
            return dict;
        }

        public static string? FindUpdatedBlackbox(string flightsLogDir, Dictionary<string, DateTime> before)
        {
            if (!Directory.Exists(flightsLogDir)) return null;

            return Directory.EnumerateFiles(flightsLogDir, "*.csv")
                .Where(f => !before.TryGetValue(f, out var prev) || File.GetLastWriteTimeUtc(f) > prev)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
    }
}
