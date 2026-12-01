using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Parts
{
    public enum PartKnownBand
    {
        Unknown,
        Green,
        Yellow,
        Red,
        Broken
    }

    public enum PartDisplayState
    {
        Green,      // conhecida >= 80 %: nova ou quase nova
        Worn,       // conhecida 80–40 %: em uso, desgaste normal, ainda boa
        Yellow,
        Red,
        Broken,
        Uncertain
    }

    public enum PartDiagramTone
    {
        Green,
        Lime,
        Amber,
        Red,
        Gray
    }

    public enum HangarPartFilter
    {
        All = 0,
        AttentionCritical = 1,
        Uninspected = 2
    }

    public sealed record PartVisualBlocks(
        int FilledBlocks,
        bool IsBroken,
        bool IsUnknown,
        bool IsStale);

    public sealed record PartDisplayInfo(
        PartDisplayState State,
        PartKnownBand LastKnownBand,
        double? HoursSinceSeen);

    public sealed record PartHangarRow(
        AircraftPart Part,
        PartDefinition Def,
        string DisplayName,
        double? KnownHealth,
        string HealthText,
        string SeenText,
        PartKnownBand Band,
        string? LifeNote,
        PartDisplayInfo Display);

    public static class PartHangarView
    {
        public static string DisplayName(AircraftPart part, PartDefinition def, int engineCount)
        {
            if (part == null || def == null) return string.Empty;
            return def.PerEngine && engineCount > 1 && part.EngineIndex > 0
                ? $"{def.Name} (motor {part.EngineIndex})"
                : def.Name;
        }

        /// <summary>Acima deste valor conhecido a peça aparece como nova (check verde); abaixo, até o amarelo, como gasta mas boa.</summary>
        public const double GoodAbovePct = 80.0;

        public static PartDisplayInfo DisplayState(
            AircraftPart part,
            double airframeHours,
            double growthPerHour,
            PartBandSettings? bands = null)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            bands ??= new PartBandSettings();

            if (part.IsBroken)
            {
                return new PartDisplayInfo(PartDisplayState.Broken, PartKnownBand.Broken,
                    part.KnownAtAirframeHours.HasValue ? Math.Max(0.0, airframeHours - part.KnownAtAirframeHours.Value) : null);
            }

            if (!part.KnownHealth.HasValue || !part.KnownAtAirframeHours.HasValue)
            {
                return new PartDisplayInfo(PartDisplayState.Uncertain, PartKnownBand.Unknown, null);
            }

            double known = part.KnownHealth.Value;
            double hoursSince = Math.Max(0.0, airframeHours - part.KnownAtAirframeHours.Value);

            PartKnownBand knownBand;
            if (known < bands.RedBelowPct)
            {
                knownBand = PartKnownBand.Red;
            }
            else if (known < bands.YellowBelowPct)
            {
                knownBand = PartKnownBand.Yellow;
            }
            else
            {
                knownBand = PartKnownBand.Green;
            }

            // Vermelho nunca vira incerto
            if (knownBand == PartKnownBand.Red)
            {
                return new PartDisplayInfo(PartDisplayState.Red, knownBand, hoursSince);
            }

            double lowerBound = knownBand == PartKnownBand.Green ? bands.YellowBelowPct : bands.RedBelowPct;
            double worstPossible = known - growthPerHour * hoursSince;

            if (worstPossible < lowerBound)
            {
                return new PartDisplayInfo(PartDisplayState.Uncertain, knownBand, hoursSince);
            }

            // A marca de 80 % só muda o ícone; não gera "?" (só 40 % e 20 % mudam o jogo).
            PartDisplayState state = knownBand == PartKnownBand.Yellow
                ? PartDisplayState.Yellow
                : known >= GoodAbovePct ? PartDisplayState.Green : PartDisplayState.Worn;
            return new PartDisplayInfo(state, knownBand, hoursSince);
        }

        public static (PartDisplayState Worst, IReadOnlyDictionary<PartDisplayState, int> Counts)
            Summarize(IEnumerable<PartDisplayInfo> items)
        {
            var counts = new Dictionary<PartDisplayState, int>
            {
                [PartDisplayState.Green] = 0,
                [PartDisplayState.Worn] = 0,
                [PartDisplayState.Yellow] = 0,
                [PartDisplayState.Red] = 0,
                [PartDisplayState.Broken] = 0,
                [PartDisplayState.Uncertain] = 0
            };

            var worst = PartDisplayState.Green;
            bool hasItems = false;

            if (items != null)
            {
                foreach (var item in items)
                {
                    if (item == null) continue;
                    hasItems = true;
                    counts[item.State]++;

                    if (Priority(item.State) < Priority(worst))
                    {
                        worst = item.State;
                    }
                }
            }

            if (!hasItems)
            {
                worst = PartDisplayState.Uncertain;
            }

            return (worst, counts);

            static int Priority(PartDisplayState s) => s switch
            {
                PartDisplayState.Broken => 0,
                PartDisplayState.Red => 1,
                PartDisplayState.Yellow => 2,
                PartDisplayState.Uncertain => 3,
                PartDisplayState.Worn => 4,
                PartDisplayState.Green => 5,
                _ => 6
            };
        }

        public static (string Text, bool IsOverdue) GroupLifeInfo(ComponentKind kind, PilotAircraft? aircraft, EngineClass engineClass)
        {
            if (aircraft == null) return (string.Empty, false);

            switch (kind)
            {
                case ComponentKind.Engine:
                {
                    double remaining = Math.Round(aircraft.EngineTboRemainingHours, 1);
                    double totalReal = MaintenancePricing.RealHours(MaintenancePricing.TboHoursFor(engineClass));
                    if (remaining <= 0)
                    {
                        double overdue = Math.Abs(remaining);
                        return ($"TBO vencido há {overdue:F0} h de voo", true);
                    }
                    return ($"TBO {totalReal:N0} h (vida real) · faltam {remaining:F0} h de voo", false);
                }
                case ComponentKind.Oil:
                {
                    double remaining = Math.Round(aircraft.HoursUntilNext50hInspection, 1);
                    double totalReal = MaintenancePricing.RealHours(MaintenancePricing.OilChangeIntervalHours);
                    if (remaining <= 0)
                    {
                        double overdue = Math.Abs(remaining);
                        return ($"Troca de óleo vencida há {overdue:F0} h de voo", true);
                    }
                    return ($"Troca de óleo a cada {totalReal:F0} h (vida real) · faltam {remaining:F0} h de voo", false);
                }
                case ComponentKind.Ignition:
                {
                    if (engineClass != EngineClass.Piston) return (string.Empty, false);
                    double remaining = Math.Round(aircraft.HoursUntilNext500hInspection, 1);
                    double totalReal = MaintenancePricing.RealHours(MaintenancePricing.IgnitionRevisionIntervalHours);
                    if (remaining <= 0)
                    {
                        double overdue = Math.Abs(remaining);
                        return ($"Revisão de ignição vencida há {overdue:F0} h de voo", true);
                    }
                    return ($"Revisão de ignição a cada {totalReal:F0} h (vida real) · faltam {remaining:F0} h de voo", false);
                }
                default:
                    return (string.Empty, false);
            }
        }

        public static string GroupLifeText(ComponentKind kind, PilotAircraft? aircraft, EngineClass engineClass)
        {
            return GroupLifeInfo(kind, aircraft, engineClass).Text;
        }

        public static PartHangarRow Build(
            AircraftPart part,
            PartDefinition def,
            int engineCount,
            double airframeHours,
            DateTime careerNow,
            PartBandSettings? bands = null,
            double growthPerHour = 0.4)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            if (def == null) throw new ArgumentNullException(nameof(def));

            bands ??= new PartBandSettings();

            string displayName = DisplayName(part, def, engineCount);
            double? knownHealth = part.KnownHealth;
            bool isInspected = part.KnownHealth.HasValue && part.KnownAtAirframeHours.HasValue;

            string healthText;
            if (part.IsBroken)
            {
                healthText = knownHealth.HasValue ? "Quebrada" : "—";
            }
            else if (isInspected)
            {
                healthText = HealthWords.For(knownHealth!.Value, feminine: true, bands.RedBelowPct, bands.YellowBelowPct);
            }
            else
            {
                healthText = "—";
            }

            string seenText;
            if (!part.KnownAtAirframeHours.HasValue || (!part.IsBroken && !isInspected))
            {
                seenText = "nunca inspecionada";
            }
            else
            {
                double diff = Math.Max(0.0, airframeHours - part.KnownAtAirframeHours.Value);
                seenText = diff < 0.05
                    ? "visto agora"
                    : $"visto há {diff:F0} h";
            }

            PartKnownBand band;
            if (part.IsBroken)
            {
                band = PartKnownBand.Broken;
            }
            else if (!isInspected)
            {
                band = PartKnownBand.Unknown;
            }
            else if (knownHealth!.Value < bands.RedBelowPct)
            {
                band = PartKnownBand.Red;
            }
            else if (knownHealth.Value < bands.YellowBelowPct)
            {
                band = PartKnownBand.Yellow;
            }
            else
            {
                band = PartKnownBand.Green;
            }

            string? lifeNote = PartInspectionFlags.LifeNote(part, def, careerNow);
            var display = DisplayState(part, airframeHours, growthPerHour, bands);

            return new PartHangarRow(
                part,
                def,
                displayName,
                knownHealth,
                healthText,
                seenText,
                band,
                lifeNote,
                display);
        }

        private static int BandPriority(PartKnownBand band) => band switch
        {
            PartKnownBand.Broken => 0,
            PartKnownBand.Red => 1,
            PartKnownBand.Yellow => 2,
            PartKnownBand.Unknown => 3,
            PartKnownBand.Green => 4,
            _ => 5
        };

        /// <summary>
        /// Ordem: Broken, Red, Yellow, Unknown, Green; dentro da faixa, menor KnownHealth primeiro; depois nome.
        /// </summary>
        public static IReadOnlyList<PartHangarRow> BuildList(
            IEnumerable<AircraftPart> parts,
            PartCatalog catalog,
            int engineCount,
            double airframeHours,
            DateTime careerNow,
            PartBandSettings? bands = null,
            double growthPerHour = 0.4)
        {
            if (parts == null || catalog == null) return Array.Empty<PartHangarRow>();
            bands ??= new PartBandSettings();

            var rows = new List<PartHangarRow>();
            foreach (var part in parts)
            {
                var def = catalog.Get(part.PartId);
                if (def == null) continue;
                rows.Add(Build(part, def, engineCount, airframeHours, careerNow, bands, growthPerHour));
            }

            return rows
                .OrderBy(r => BandPriority(r.Band))
                .ThenBy(r => r.KnownHealth ?? double.MaxValue)
                .ThenBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public const double StaleDisplayHours = 5.0;

        public static PartVisualBlocks VisualBlocks(PartDisplayInfo display, double? knownHealth)
        {
            if (display == null) throw new ArgumentNullException(nameof(display));

            switch (display.State)
            {
                case PartDisplayState.Broken:
                    return new PartVisualBlocks(0, IsBroken: true, IsUnknown: false, IsStale: false);
                case PartDisplayState.Green:
                    return new PartVisualBlocks(4, IsBroken: false, IsUnknown: false, IsStale: false);
                case PartDisplayState.Worn:
                    return new PartVisualBlocks(3, IsBroken: false, IsUnknown: false, IsStale: false);
                case PartDisplayState.Yellow:
                    return new PartVisualBlocks(2, IsBroken: false, IsUnknown: false, IsStale: false);
                case PartDisplayState.Red:
                    return new PartVisualBlocks(1, IsBroken: false, IsUnknown: false, IsStale: false);
                case PartDisplayState.Uncertain:
                    if (display.LastKnownBand == PartKnownBand.Unknown)
                    {
                        return new PartVisualBlocks(0, IsBroken: false, IsUnknown: true, IsStale: false);
                    }

                    int filled = display.LastKnownBand switch
                    {
                        PartKnownBand.Red => 1,
                        PartKnownBand.Yellow => 2,
                        PartKnownBand.Green => knownHealth.HasValue && knownHealth.Value < GoodAbovePct ? 3 : 4,
                        PartKnownBand.Broken => 0,
                        _ => 0
                    };
                    return new PartVisualBlocks(filled, IsBroken: false, IsUnknown: false, IsStale: true);
                default:
                    return new PartVisualBlocks(0, IsBroken: false, IsUnknown: true, IsStale: false);
            }
        }

        public static string? StaleAgeText(PartDisplayInfo display)
        {
            if (display == null) throw new ArgumentNullException(nameof(display));

            if (display.HoursSinceSeen.HasValue
                && (display.State == PartDisplayState.Uncertain || display.HoursSinceSeen.Value >= StaleDisplayHours))
            {
                return $"~{display.HoursSinceSeen.Value:F0}h atrás";
            }

            return null;
        }

        public static string LatestCheckText(IEnumerable<PartDisplayInfo> items)
        {
            double? min = null;
            if (items != null)
            {
                foreach (var item in items)
                {
                    if (item?.HoursSinceSeen is double hours)
                    {
                        if (!min.HasValue || hours < min.Value)
                        {
                            min = hours;
                        }
                    }
                }
            }

            if (!min.HasValue)
            {
                return "Nenhuma inspeção registrada";
            }

            return min.Value < 0.5
                ? "Última checagem: agora"
                : $"Última checagem: há {min.Value:F0} h";
        }

        public static bool MatchesFilter(PartDisplayInfo display, HangarPartFilter filter)
        {
            if (display == null) throw new ArgumentNullException(nameof(display));

            return filter switch
            {
                HangarPartFilter.All => true,
                HangarPartFilter.AttentionCritical => display.State is PartDisplayState.Broken or PartDisplayState.Red or PartDisplayState.Yellow,
                HangarPartFilter.Uninspected => display.State == PartDisplayState.Uncertain,
                _ => true
            };
        }

        /// <summary>Cor semântica para o nó no diagrama MRO (Uncertain aparece cinza).</summary>
        public static PartDiagramTone DiagramTone(PartDisplayState state) => state switch
        {
            PartDisplayState.Broken => PartDiagramTone.Red,
            PartDisplayState.Red => PartDiagramTone.Red,
            PartDisplayState.Yellow => PartDiagramTone.Amber,
            PartDisplayState.Uncertain => PartDiagramTone.Gray,
            PartDisplayState.Worn => PartDiagramTone.Lime,
            PartDisplayState.Green => PartDiagramTone.Green,
            _ => PartDiagramTone.Gray
        };
    }
}
