using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Sensors;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Services;

namespace FlightCareer.Infrastructure.Replay
{
    public sealed record TimelineEvent(DateTime Utc, SimInputEntry? Input, SensorFrame? Frame);

    /// <summary>
    /// Linha do tempo unificada de pacotes de entrada (<c>-input.jsonl.gz</c>) e quadros de sensores (CSV do REC),
    /// ordenada por horário UTC com detecção automática de início válido no solo e último pouso.
    /// </summary>
    public sealed class FlightTimeline
    {
        public IReadOnlyList<TimelineEvent> Events { get; }
        public DateTime StartUtc { get; }

        private FlightTimeline(IReadOnlyList<TimelineEvent> events)
        {
            Events = events;
            StartUtc = events.Count == 0 ? DateTime.MinValue : events[0].Utc;
        }

        public static FlightTimeline Build(SimInputLog log, IEnumerable<SensorFrame> frames)
        {
            ArgumentNullException.ThrowIfNull(log);
            return Build(log.Entries, frames);
        }

        public static FlightTimeline Build(IEnumerable<SimInputEntry> inputs, IEnumerable<SensorFrame> frames)
        {
            ArgumentNullException.ThrowIfNull(inputs);
            ArgumentNullException.ThrowIfNull(frames);

            var items = new List<(DateTime Utc, int Priority, int Index, TimelineEvent Event)>();
            int seq = 0;

            foreach (var input in inputs)
            {
                var utc = ToUtc(input.Utc);
                items.Add((utc, 0, seq++, new TimelineEvent(utc, input, null)));
            }

            foreach (var frame in frames)
            {
                var utc = ToUtc(frame.ReceivedUtc);
                items.Add((utc, 1, seq++, new TimelineEvent(utc, null, frame)));
            }

            var ordered = items
                .OrderBy(x => x.Utc)
                .ThenBy(x => x.Priority)
                .ThenBy(x => x.Index)
                .Select(x => x.Event)
                .ToArray();

            return new FlightTimeline(ordered);
        }

        public DateTime FindAutoStartUtc()
        {
            bool seenGround = false;
            DateTime? firstGroundUtc = null;
            double? prevGroundFuel = null;
            DateTime? lastRefuelUtc = null;

            foreach (var e in Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (!IsValidPosition(tel)) continue;

                if (tel.IsOnGround)
                {
                    firstGroundUtc ??= e.Utc;
                    if (double.IsFinite(tel.FuelTotalGallons))
                    {
                        if (prevGroundFuel.HasValue && (tel.FuelTotalGallons - prevGroundFuel.Value) > 0.3)
                        {
                            lastRefuelUtc = e.Utc;
                        }
                        prevGroundFuel = tel.FuelTotalGallons;
                    }
                    seenGround = true;
                }
                else
                {
                    if (seenGround) break; // primeira decolagem (IsOnGround true -> false entre tel válidos)
                }
            }

            if (!firstGroundUtc.HasValue)
            {
                throw new InvalidOperationException("Nenhum pacote de telemetria válido no solo foi encontrado na gravação.");
            }

            return lastRefuelUtc.HasValue ? lastRefuelUtc.Value.AddSeconds(2) : firstGroundUtc.Value;
        }

        public SimTelemetry? LastTelAtOrBefore(DateTime utc)
        {
            var target = ToUtc(utc);
            for (int i = Events.Count - 1; i >= 0; i--)
            {
                var e = Events[i];
                if (e.Utc <= target && e.Input is { Kind: "tel" })
                {
                    return e.Input.As<SimTelemetry>();
                }
            }
            return null;
        }

        public SimTelemetry? FinalGroundTel()
        {
            for (int i = Events.Count - 1; i >= 0; i--)
            {
                var e = Events[i];
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (IsValidPosition(tel) && tel.IsOnGround)
                {
                    return tel;
                }
            }
            return null;
        }

        /// <summary>
        /// Fim da perna que começa em <paramref name="startUtc"/>, ou <c>null</c> se a perna não termina em corte do motor no solo.
        /// </summary>
        public DateTime? FindLegEndUtc(DateTime startUtc)
        {
            var start = ToUtc(startUtc);
            bool seenAirborne = false;
            int engineCutIndex = -1;
            SimTelemetry? lastValidTelAfterCut = null;

            for (int i = 0; i < Events.Count; i++)
            {
                var e = Events[i];
                if (e.Utc < start) continue;
                if (e.Input is not { Kind: "tel" }) continue;

                var tel = e.Input.As<SimTelemetry>();

                if (engineCutIndex < 0)
                {
                    if (!IsValidPosition(tel)) continue;

                    if (!seenAirborne)
                    {
                        if (!tel.IsOnGround)
                        {
                            seenAirborne = true;
                        }
                    }
                    else if (tel.IsOnGround
                             && !tel.IsEngineRunning
                             && double.IsFinite(tel.GroundSpeed)
                             && Math.Abs(tel.GroundSpeed) < 5.0)
                    {
                        engineCutIndex = i;
                        lastValidTelAfterCut = tel;
                    }

                    continue;
                }

                bool jumped = IsValidPosition(tel)
                    && lastValidTelAfterCut.HasValue
                    && LocationUtils.CalculateDistance(
                        lastValidTelAfterCut.Value.Latitude,
                        lastValidTelAfterCut.Value.Longitude,
                        tel.Latitude,
                        tel.Longitude) > 1.0;

                if (!IsValidPosition(tel) || tel.IsEngineRunning || !tel.IsOnGround || jumped)
                {
                    for (int k = i - 1; k >= engineCutIndex; k--)
                    {
                        if (Events[k].Utc < e.Utc)
                        {
                            return Events[k].Utc;
                        }
                    }

                    return Events[i - 1].Utc;
                }

                lastValidTelAfterCut = tel;
            }

            if (engineCutIndex < 0)
            {
                return null;
            }

            return Events[^1].Utc;
        }

        /// <summary>
        /// Nova linha do tempo com os eventos de <c>Utc</c> em [<paramref name="fromUtc"/>, <paramref name="toUtc"/>], na mesma ordem.
        /// </summary>
        public FlightTimeline Slice(DateTime fromUtc, DateTime toUtc)
        {
            var from = ToUtc(fromUtc);
            var to = ToUtc(toUtc);

            if (to < from || Events.Count == 0)
            {
                return new FlightTimeline(Array.Empty<TimelineEvent>());
            }

            var sliced = new List<TimelineEvent>();
            foreach (var e in Events)
            {
                if (e.Utc >= from && e.Utc <= to)
                {
                    sliced.Add(e);
                }
            }

            return new FlightTimeline(sliced);
        }

        private static bool IsValidPosition(in SimTelemetry tel)
        {
            if (!double.IsFinite(tel.Latitude) || !double.IsFinite(tel.Longitude)) return false;
            bool invalid = Math.Abs(tel.Latitude) < 0.001 &&
                           (Math.Abs(tel.Longitude) < 0.001 || Math.Abs(Math.Abs(tel.Longitude) - 90.0) < 0.01);
            return !invalid;
        }

        private static DateTime ToUtc(DateTime dt) => dt.Kind switch
        {
            DateTimeKind.Utc => dt,
            DateTimeKind.Local => dt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
        };
    }
}
