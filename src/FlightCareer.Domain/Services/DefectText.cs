using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;

namespace FlightCareer.Domain.Services
{
    public static class DefectText
    {
        public const string DefaultInspectionTitle = "Inspeção pendente após uma ocorrência";
        public const string HighEnergyBrakingInspectionTitle = "Inspeção de freios, rodas e pneus";

        private static readonly Regex LeadingBracketPrefixRegex = new(@"^\[[^\]]+\]\s*", RegexOptions.Compiled);
        private static readonly Regex MultiUpperWordRegex = new(@"\b[A-Z]{2,}(?:\s+[A-Z]{2,})+\b", RegexOptions.Compiled);
        private static readonly Regex IndexedSimVarRegex = new(@"\b[A-Z]{2,}:\d+\b", RegexOptions.Compiled);
        private static readonly Regex WearAndTearRegex = new(@"\s*\(?\bwear\s+and\s+tear\b\)?", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex MultiSpaceRegex = new(@"\s{2,}", RegexOptions.Compiled);

        public static string CleanTitle(string? title, string? code)
        {
            if (InspectionTexts.TryGet(code, out var known))
            {
                return known.Title;
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                if (!string.IsNullOrWhiteSpace(code) && DefectCatalog.IsInspection(code))
                {
                    return DefaultInspectionTitle;
                }
                return title ?? string.Empty;
            }

            string trimmed = title.Trim();
            const string prefix = "Inspeção:";
            while (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string rest = trimmed.Substring(prefix.Length).TrimStart();
                if (rest.StartsWith("Inspeção", StringComparison.OrdinalIgnoreCase))
                {
                    trimmed = rest;
                }
                else
                {
                    break;
                }
            }

            if (trimmed.Contains("_INSPECTION", StringComparison.Ordinal))
            {
                foreach (var entry in InspectionTexts.All)
                {
                    if (trimmed.Contains(entry.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        return entry.Value.Title;
                    }
                }
                return DefaultInspectionTitle;
            }

            return trimmed;
        }

        public static bool IsInspectionOnly(AircraftDefect? defect, IEnumerable<AircraftPart>? installedParts = null)
        {
            if (defect == null || string.IsNullOrWhiteSpace(defect.Code)) return false;
            if (!DefectCatalog.IsInspection(defect.Code)) return false;
            if (installedParts == null) return true;
            return DefectPartLink.LinkedBrokenParts(defect, installedParts).Count == 0;
        }

        public static bool AllInspectionOnly(IEnumerable<AircraftDefect>? defects, IEnumerable<AircraftPart>? installedParts = null)
        {
            if (defects == null) return false;
            var list = defects.ToList();
            if (list.Count == 0) return false;
            var parts = installedParts?.ToList();
            return list.All(d => IsInspectionOnly(d, parts));
        }

        public static string ActionButtonLabel(AircraftDefect? defect, IEnumerable<AircraftPart>? installedParts = null) =>
            IsInspectionOnly(defect, installedParts) ? "Inspecionar" : "Reparar";

        private static void ClassifyDefects(
            IEnumerable<AircraftDefect>? defects,
            IEnumerable<AircraftPart>? installedParts,
            out bool hasFaults,
            out bool hasInspections)
        {
            hasFaults = false;
            hasInspections = false;
            if (defects == null) return;

            var parts = installedParts?.ToList();
            foreach (var d in defects)
            {
                if (IsInspectionOnly(d, parts)) hasInspections = true;
                else hasFaults = true;
            }
        }

        public static string ServiceAllLabel(bool hasFaults, bool hasInspections, bool hasExtraParts, bool isPartsDriven = true)
        {
            bool hasDefects = hasFaults || hasInspections;
            if (hasDefects && hasExtraParts) return "Resolver tudo";
            if (hasDefects)
            {
                if (hasInspections && !hasFaults) return "Fazer todas as inspeções";
                if (hasFaults && !hasInspections) return "Reparar todas as panes";
                return "Reparar panes e inspecionar";
            }
            if (hasExtraParts) return isPartsDriven ? "Trocar peças desgastadas" : "Reparar componentes";
            return "Nada a reparar";
        }

        public static string ServiceAllLabel(
            IEnumerable<AircraftDefect>? defects,
            IEnumerable<AircraftPart>? installedParts,
            bool hasExtraParts,
            bool isPartsDriven = true)
        {
            ClassifyDefects(defects, installedParts, out bool hasFaults, out bool hasInspections);
            return ServiceAllLabel(hasFaults, hasInspections, hasExtraParts, isPartsDriven);
        }

        public static string DefectsPanelTitle(bool hasFaults, bool hasInspections)
        {
            if (hasInspections && !hasFaults) return "INSPEÇÕES PENDENTES";
            if (hasFaults && hasInspections) return "PANES E INSPEÇÕES";
            return "PANES EM ABERTO";
        }

        public static string DefectsPanelTitle(IEnumerable<AircraftDefect>? defects, IEnumerable<AircraftPart>? installedParts = null)
        {
            ClassifyDefects(defects, installedParts, out bool hasFaults, out bool hasInspections);
            return DefectsPanelTitle(hasFaults, hasInspections);
        }
        private static readonly Dictionary<string, string> Bases = new(StringComparer.OrdinalIgnoreCase)
        {
            [DefectCatalog.EngineFailure] = "O motor parou de funcionar",
            [DefectCatalog.EngineFire] = "O motor pegou fogo",
            [DefectCatalog.EngineDamage] = "O motor sofreu dano interno",
            [DefectCatalog.MagnetoLeft] = "O magneto esquerdo parou de funcionar",
            [DefectCatalog.MagnetoRight] = "O magneto direito parou de funcionar",
            [DefectCatalog.FlapLock] = "Os flaps travaram",
            [DefectCatalog.FlapDamage] = "Os flaps foram danificados por excesso de velocidade",
            [DefectCatalog.FlapCircuit] = "O disjuntor do motor do flap saltou",
            [DefectCatalog.Alternator] = "O alternador parou de carregar a bateria",
            [DefectCatalog.Vacuum] = "A bomba de vácuo parou de funcionar",
            [DefectCatalog.Pitot] = "O tubo de pitot entupiu",
            [DefectCatalog.StaticPort] = "A tomada estática entupiu",
            [DefectCatalog.GearDamage] = "O trem de pouso foi danificado por excesso de velocidade",
            [DefectCatalog.GearCollapse] = "O trem de pouso cedeu",
            [DefectCatalog.TireBlowout] = "Um pneu estourou",
            [DefectCatalog.TireFlat] = "Um pneu murchou",
            [DefectCatalog.BrakesWorn] = "Os freios chegaram ao limite de desgaste",
            [DefectCatalog.BrakeFailure] = "Os freios pararam de funcionar",
            [DefectCatalog.Pressurization] = "A pressurização parou de funcionar",
            [DefectCatalog.OilLeak] = "O motor começou a vazar óleo",
            [DefectCatalog.Electrical] = "Houve um curto no sistema elétrico",
            [DefectCatalog.Hydraulic] = "O sistema hidráulico começou a vazar",
            [DefectCatalog.Structural] = "A estrutura ficou trincada",
            [DefectCatalog.Battery] = "A bateria parou de funcionar",
            [DefectCatalog.FlightControl] = "Um comando de voo foi danificado",
            [DefectCatalog.FuelSystem] = "O sistema de combustível parou de funcionar",
            [DefectCatalog.Autopilot] = "O piloto automático parou de funcionar",
        };

        public static string Friendly(AircraftDefect d)
        {
            if (d == null) return string.Empty;

            if (InspectionTexts.TryGet(d.Code, out var insp))
            {
                string momentoInsp;
                if (insp.AtTouchdown)
                {
                    bool mentionsTouchdown =
                        insp.Event.Contains("toque", StringComparison.OrdinalIgnoreCase) ||
                        insp.Event.Contains("tocou", StringComparison.OrdinalIgnoreCase) ||
                        insp.Event.Contains("pista", StringComparison.OrdinalIgnoreCase);
                    momentoInsp = mentionsTouchdown ? string.Empty : " no pouso";
                }
                else
                {
                    momentoInsp = GetMomento(d.FlightPhase);
                }

                return $"{insp.Event}{momentoInsp}.";
            }

            string momento = GetMomento(d.FlightPhase);

            string baseText;
            if (!string.IsNullOrEmpty(d.Code) && Bases.TryGetValue(d.Code, out var found))
            {
                baseText = found;
            }
            else if (!string.IsNullOrEmpty(d.Code) && DefectCatalog.IsInspection(d.Code))
            {
                baseText = DefaultInspectionTitle;
            }
            else
            {
                baseText = "Defeito registrado";
            }

            return $"{baseText}{momento}.";
        }

        private static string GetMomento(string? flightPhase) => TranslatePhase(flightPhase) switch
        {
            "Em voo" => " em voo",
            "No pouso" => " no pouso",
            "No acidente" => " no acidente",
            "Em solo" => " em solo",
            _ => string.Empty
        };

        private static string? TranslatePhase(string? flightPhase)
        {
            if (string.IsNullOrWhiteSpace(flightPhase)) return null;

            var phase = flightPhase.Trim();
            if (phase.StartsWith("VOANDO", StringComparison.OrdinalIgnoreCase))
                return "Em voo";
            if (phase.StartsWith("POUSO", StringComparison.OrdinalIgnoreCase))
                return "No pouso";
            if (phase.StartsWith("ACIDENTE", StringComparison.OrdinalIgnoreCase))
                return "No acidente";
            if (phase.StartsWith("PREPARAÇÃO", StringComparison.OrdinalIgnoreCase) ||
                phase.StartsWith("PREPARACAO", StringComparison.OrdinalIgnoreCase) ||
                phase.StartsWith("INICIANDO", StringComparison.OrdinalIgnoreCase) ||
                phase.StartsWith("TÁXI", StringComparison.OrdinalIgnoreCase) ||
                phase.StartsWith("TAXI", StringComparison.OrdinalIgnoreCase) ||
                phase.StartsWith("SOLO", StringComparison.OrdinalIgnoreCase) ||
                phase.StartsWith("FINALIZANDO", StringComparison.OrdinalIgnoreCase) ||
                phase.StartsWith("CANCELANDO", StringComparison.OrdinalIgnoreCase) ||
                phase.StartsWith("VOO CANCELADO", StringComparison.OrdinalIgnoreCase))
                return "Em solo";

            return null;
        }

        public static string Technical(AircraftDefect d)
        {
            if (d == null) return string.Empty;

            var lines = new List<string>
            {
                $"Origem: {(d.Origin == DefectOrigin.Native ? "Simulador" : "Add-on")}"
            };

            bool isKnownInspection = InspectionTexts.TryGet(d.Code, out var insp);

            string? phase = TranslatePhase(d.FlightPhase);
            if (isKnownInspection && insp != null && insp.AtTouchdown && phase == "Em voo")
            {
                phase = "No pouso";
            }
            if (phase != null)
            {
                lines.Add($"Fase: {phase}");
            }

            string? cause = CleanCause(d.Cause);
            if (cause != null)
            {
                lines.Add($"Causa: {cause}");
            }

            if (!isKnownInspection)
            {
                string? description = CleanDescription(d.Description);
                if (description != null)
                {
                    lines.Add(description);
                }
            }

            return string.Join("\n", lines);
        }

        private static string? CleanCause(string? cause)
        {
            if (string.IsNullOrWhiteSpace(cause)) return null;

            string trimmed = cause.Trim();
            if (trimmed.StartsWith("[Inspeção]", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("[Inspecao]", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string cleaned = LeadingBracketPrefixRegex.Replace(trimmed, string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleaned)) return null;

            if (cleaned.Contains('_')) return null;
            if (cleaned.Contains("INSPECTION", StringComparison.OrdinalIgnoreCase)) return null;
            if (cleaned.Contains("WEAR AND TEAR", StringComparison.OrdinalIgnoreCase)) return null;
            if (MultiUpperWordRegex.IsMatch(cleaned)) return null;
            if (IndexedSimVarRegex.IsMatch(cleaned)) return null;
            if (!cleaned.Any(char.IsLower)) return null;

            return cleaned;
        }

        private static string? CleanDescription(string? description)
        {
            if (string.IsNullOrWhiteSpace(description)) return null;

            string cleaned = WearAndTearRegex.Replace(description.Trim(), string.Empty);
            cleaned = MultiSpaceRegex.Replace(cleaned, " ").Trim();
            return string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
        }
    }
}
