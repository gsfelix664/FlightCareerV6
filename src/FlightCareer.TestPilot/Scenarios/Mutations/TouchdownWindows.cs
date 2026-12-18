using System;
using System.Collections.Generic;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.UI.Services;

namespace FlightCareer.TestPilot.Scenarios.Mutations
{
    public sealed record TouchdownWindow(int Index, DateTime TouchdownUtc, DateTime StartUtc, DateTime EndUtc)
    {
        public bool Contains(DateTime utc) => utc >= StartUtc && utc <= EndUtc;
    }

    /// <summary>
    /// Localiza toques e intervalos em voo na linha do tempo para aplicar mutações e eventos de caos.
    /// </summary>
    public static class TouchdownWindows
    {
        private const double MinAirborneSeconds = 10.0;
        private const double PreWindowSeconds = 3.0;
        private const double PostWindowSeconds = 1.0;

        /// <summary>
        /// Um item por pouso. Os quiques (contato até <see cref="PartFlightTracker.BounceSequenceWindowSeconds"/> depois
        /// do contato anterior, a mesma regra do app) não viram item novo: estendem o fim da janela do pouso (B-46).
        /// </summary>
        public static IReadOnlyList<TouchdownWindow> Find(FlightTimeline timeline)
        {
            ArgumentNullException.ThrowIfNull(timeline);

            var result = new List<TouchdownWindow>();
            DateTime? airborneSinceUtc = null;
            DateTime lastContactUtc = DateTime.MinValue;
            bool? fastWasOnGround = null;

            foreach (var e in timeline.Events)
            {
                if (e.Input is { Kind: "fast" })
                {
                    // O quique pode caber entre dois pacotes de 1 s e só aparecer na leitura rápida.
                    bool fastOnGround = e.Input.As<SimFastFlightState>().OnGround > 0.5;
                    if (fastOnGround && fastWasOnGround == false) ExtendForBounce(e.Utc);
                    fastWasOnGround = fastOnGround;
                    continue;
                }
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (!HasValidPosition(tel))
                {
                    // Tela de carregamento (posição 0/0 ou 0/±90): não é voo nem toque.
                    airborneSinceUtc = null;
                    fastWasOnGround = null;
                    continue;
                }

                if (!tel.IsOnGround)
                {
                    airborneSinceUtc ??= e.Utc;
                }
                else if (airborneSinceUtc.HasValue)
                {
                    double airborneSec = (e.Utc - airborneSinceUtc.Value).TotalSeconds;
                    if (airborneSec >= MinAirborneSeconds)
                    {
                        result.Add(new TouchdownWindow(
                            Index: result.Count + 1,
                            TouchdownUtc: e.Utc,
                            StartUtc: e.Utc.AddSeconds(-PreWindowSeconds),
                            EndUtc: e.Utc.AddSeconds(PostWindowSeconds)));
                        lastContactUtc = e.Utc;
                    }
                    else
                    {
                        ExtendForBounce(e.Utc);
                    }
                    airborneSinceUtc = null;
                }
            }

            return result;

            void ExtendForBounce(DateTime contactUtc)
            {
                if (result.Count == 0) return;
                if ((contactUtc - lastContactUtc).TotalSeconds > PartFlightTracker.BounceSequenceWindowSeconds) return;
                lastContactUtc = contactUtc;
                result[^1] = result[^1] with { EndUtc = contactUtc.AddSeconds(PostWindowSeconds) };
            }
        }

        /// <summary>Mesmo critério do <c>ReplayRunner.IsValidPosition</c>.</summary>
        private static bool HasValidPosition(in SimTelemetry tel)
        {
            if (!double.IsFinite(tel.Latitude) || !double.IsFinite(tel.Longitude)) return false;
            bool invalid = Math.Abs(tel.Latitude) < 0.001 &&
                           (Math.Abs(tel.Longitude) < 0.001 || Math.Abs(Math.Abs(tel.Longitude) - 90.0) < 0.01);
            return !invalid;
        }

        public static (DateTime TakeoffUtc, DateTime EndAirborneUtc)? FindFirstAirborneInterval(FlightTimeline timeline)
        {
            ArgumentNullException.ThrowIfNull(timeline);

            DateTime? airborneSinceUtc = null;
            DateTime? firstAnyAirUtc = null;
            DateTime? lastAnyAirUtc = null;

            foreach (var e in timeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (!HasValidPosition(tel))
                {
                    // Tela de carregamento (posição 0/0 ou 0/±90): não é voo nem toque.
                    airborneSinceUtc = null;
                    continue;
                }

                if (!tel.IsOnGround)
                {
                    airborneSinceUtc ??= e.Utc;
                    firstAnyAirUtc ??= e.Utc;
                    lastAnyAirUtc = e.Utc;
                }
                else if (airborneSinceUtc.HasValue)
                {
                    if ((e.Utc - airborneSinceUtc.Value).TotalSeconds >= MinAirborneSeconds)
                    {
                        return (airborneSinceUtc.Value, e.Utc);
                    }
                    airborneSinceUtc = null;
                }
            }

            if (firstAnyAirUtc.HasValue && lastAnyAirUtc.HasValue && lastAnyAirUtc.Value > firstAnyAirUtc.Value)
            {
                return (firstAnyAirUtc.Value, lastAnyAirUtc.Value);
            }

            return null;
        }

        public static double SampleCruiseOffsetSeconds(
            FlightTimeline timeline,
            IRandomSource rng,
            double minDurationAfterSeconds = 5.0)
        {
            ArgumentNullException.ThrowIfNull(timeline);
            ArgumentNullException.ThrowIfNull(rng);

            var interval = FindFirstAirborneInterval(timeline);
            if (!interval.HasValue)
            {
                if (timeline.Events.Count == 0) return 0.0;
                double totalSec = Math.Max(0.0, (timeline.Events[^1].Utc - timeline.StartUtc).TotalSeconds);
                return Math.Round(totalSec * 0.5, 1);
            }

            double t0 = Math.Max(0.0, (interval.Value.TakeoffUtc - timeline.StartUtc).TotalSeconds);
            double t1 = Math.Max(t0, (interval.Value.EndAirborneUtc - timeline.StartUtc).TotalSeconds);
            double dur = t1 - t0;

            double lo = t0 + dur * 0.35;
            double hi = Math.Min(t0 + dur * 0.65, t1 - minDurationAfterSeconds - 5.0);

            double sampled = hi > lo
                ? lo + (hi - lo) * rng.NextDouble()
                : Math.Max(t0, Math.Min(t0 + dur * 0.5, t1 - minDurationAfterSeconds));

            return Math.Round(Math.Max(0.0, sampled), 1);
        }
    }
}
