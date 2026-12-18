using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions;

public sealed record AircraftLoadLimits(
    int MaxPax,
    double MaxPayloadLbs,
    double MaxCargoLbs,
    bool IsCargoConfiguration,
    bool HasConvertibleCabin)
{
    public static AircraftLoadLimits From(int maxPax, double maxPayloadLbs, string? configuration, bool hasConvertibleCabin)
    {
        if (hasConvertibleCabin)
        {
            var effective = CabinConversion.GetEffectiveCapacity(maxPax, maxPayloadLbs, configuration, hasConvertibleCabin: true);
            bool isCargo = CabinConversion.IsCargoConfiguration(configuration);
            return new AircraftLoadLimits(
                MaxPax: effective.MaxPax,
                // Em carga, sem assentos o payload utilizável sobe até o teto do bagageiro expandido (CabinConversion).
                MaxPayloadLbs: isCargo ? effective.MaxCargoLbs : maxPayloadLbs,
                MaxCargoLbs: effective.MaxCargoLbs,
                IsCargoConfiguration: isCargo,
                HasConvertibleCabin: true);
        }

        return new AircraftLoadLimits(
            MaxPax: maxPax,
            MaxPayloadLbs: maxPayloadLbs,
            MaxCargoLbs: maxPayloadLbs,
            IsCargoConfiguration: false,
            HasConvertibleCabin: false);
    }
}

public enum ManifestIssueKind
{
    Seats,
    PaxInCargoCabin,
    Payload,
    CargoOverHold,
    DangerousGoods,
    ExclusiveCabin,
    Mtow
}

public sealed record ManifestIssue(
    ManifestIssueKind Kind,
    int LegNumber,
    string From,
    string To,
    string Message,
    bool IsBlocking = false);

public static class ManifestRules
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static string LegPrefix(int legNumber, string from, string to) =>
        legNumber > 0 ? $"Perna {legNumber} ({from} ➔ {to}): " : string.Empty;

    public static bool IsExclusiveCabin(Mission m, MissionCatalog? catalog = null)
    {
        if (m == null || string.IsNullOrWhiteSpace(m.SubId))
            return false;

        return (catalog ?? MissionCatalog.Shared).Get(m.SubId)?.ExclusiveCabin == true;
    }

    public static bool IsExclusiveBlocking(Mission m, MissionCatalog? catalog = null)
    {
        if (m == null || string.IsNullOrWhiteSpace(m.SubId))
            return false;

        return (catalog ?? MissionCatalog.Shared).Get(m.SubId)?.ExclusiveBlocking == true;
    }

    /// <summary>
    /// Translado: o contrato entrega a própria aeronave (posicionamento, oficina ou permissão especial),
    /// por isso dois translados não cabem no mesmo voo.
    /// </summary>
    public static bool IsFerry(Mission m, MissionCatalog? catalog = null)
    {
        if (m == null || string.IsNullOrWhiteSpace(m.SubId))
            return false;

        var def = (catalog ?? MissionCatalog.Shared).Get(m.SubId);
        return def != null
            && string.Equals(def.PayFamily, "translado", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(def.Generator, "check_flight", StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<ManifestIssue> CheckLoad(
        IReadOnlyList<Mission> onboard,
        AircraftLoadLimits limits,
        int legNumber = 0,
        string from = "",
        string to = "",
        MissionCatalog? catalog = null,
        CargoKindCatalog? cargoCatalog = null)
    {
        if (onboard == null || onboard.Count == 0 || limits == null)
            return Array.Empty<ManifestIssue>();

        var items = onboard.Where(m => m != null).ToList();
        if (items.Count == 0)
            return Array.Empty<ManifestIssue>();

        string safeFrom = from ?? string.Empty;
        string safeTo = to ?? string.Empty;
        string prefix = LegPrefix(legNumber, safeFrom, safeTo);

        int pax = items.Sum(m => m.PassengerCount);
        double payload = items.Sum(m => m.PayloadLbs);
        double pureCargo = items.Where(m => m.PassengerCount == 0).Sum(m => m.PayloadLbs);

        var issues = new List<ManifestIssue>();

        // 1. Assentos / cabine em configuração de carga
        if (limits.IsCargoConfiguration && pax > 0)
        {
            string msg = $"{prefix}{string.Create(PtBr, $"{pax} PAX com a cabine em configuração de carga.")}";
            issues.Add(new ManifestIssue(ManifestIssueKind.PaxInCargoCabin, legNumber, safeFrom, safeTo, msg));
        }
        else if (limits.MaxPax > 0 && pax > limits.MaxPax)
        {
            string msg = $"{prefix}{string.Create(PtBr, $"{pax} PAX para {limits.MaxPax} assentos.")}";
            issues.Add(new ManifestIssue(ManifestIssueKind.Seats, legNumber, safeFrom, safeTo, msg));
        }

        // 2. Payload total
        if (limits.MaxPayloadLbs > 0 && payload > limits.MaxPayloadLbs)
        {
            string msg = $"{prefix}{string.Create(PtBr, $"{payload:N0} lbs para {limits.MaxPayloadLbs:N0} lbs de payload.")}";
            issues.Add(new ManifestIssue(ManifestIssueKind.Payload, legNumber, safeFrom, safeTo, msg));
        }

        // 3. Bagageiro da cabine conversível em modo passageiro
        if (limits.HasConvertibleCabin && !limits.IsCargoConfiguration && limits.MaxCargoLbs > 0 && pureCargo > limits.MaxCargoLbs)
        {
            string msg = $"{prefix}{string.Create(PtBr, $"{pureCargo:N0} lbs de carga para {limits.MaxCargoLbs:N0} lbs do bagageiro (cabine de passageiros).")}";
            issues.Add(new ManifestIssue(ManifestIssueKind.CargoOverHold, legNumber, safeFrom, safeTo, msg));
        }

        // 4. Carga perigosa incompatível com passageiros
        string? dgMsg = DangerousGoodsRules.CheckManifest(items, cargoCatalog);
        if (!string.IsNullOrEmpty(dgMsg))
        {
            issues.Add(new ManifestIssue(ManifestIssueKind.DangerousGoods, legNumber, safeFrom, safeTo, $"{prefix}{dgMsg}"));
        }

        // 5. Cabine exclusiva
        if (items.Count >= 2)
        {
            var firstBlocking = items.FirstOrDefault(m => IsExclusiveBlocking(m, catalog));
            if (firstBlocking != null)
            {
                string titulo = string.IsNullOrWhiteSpace(firstBlocking.Title) ? "Contrato" : firstBlocking.Title.Trim();
                string msg = IsFerry(firstBlocking, catalog)
                    ? $"{prefix}'{titulo}' entrega a própria aeronave e não pode dividir o voo com outros contratos."
                    : $"{prefix}'{titulo}' é voo de instrução/cheque e não pode levar passageiros nem carga de outros contratos.";
                issues.Add(new ManifestIssue(ManifestIssueKind.ExclusiveCabin, legNumber, safeFrom, safeTo, msg, IsBlocking: true));
            }
            else if (items.Count(m => IsFerry(m, catalog)) >= 2)
            {
                string msg = $"{prefix}dois translados não cabem no mesmo voo: cada um entrega a própria aeronave no destino.";
                issues.Add(new ManifestIssue(ManifestIssueKind.ExclusiveCabin, legNumber, safeFrom, safeTo, msg, IsBlocking: true));
            }
            else
            {
                var firstExclusive = items.FirstOrDefault(m => IsExclusiveCabin(m, catalog));
                if (firstExclusive != null)
                {
                    string titulo = string.IsNullOrWhiteSpace(firstExclusive.Title) ? "Contrato" : firstExclusive.Title.Trim();
                    string msg = $"{prefix}'{titulo}' exige cabine exclusiva e não pode dividir o voo com outros contratos.";
                    issues.Add(new ManifestIssue(ManifestIssueKind.ExclusiveCabin, legNumber, safeFrom, safeTo, msg));
                }
            }
        }

        return issues;
    }

    public static IReadOnlyList<ManifestIssue> CheckLegs(
        IReadOnlyList<BriefingLegPlan> legs,
        AircraftLoadLimits limits,
        MissionCatalog? catalog = null,
        CargoKindCatalog? cargoCatalog = null)
    {
        if (legs == null || legs.Count == 0 || limits == null)
            return Array.Empty<ManifestIssue>();

        var all = new List<ManifestIssue>();
        for (int i = 0; i < legs.Count; i++)
        {
            var leg = legs[i];
            if (leg == null) continue;

            var legIssues = CheckLoad(
                leg.Onboard,
                limits,
                legNumber: i + 1,
                from: leg.From ?? string.Empty,
                to: leg.To ?? string.Empty,
                catalog: catalog,
                cargoCatalog: cargoCatalog);

            all.AddRange(legIssues);
        }

        return all;
    }

    public static ManifestIssue MtowIssue(int legNumber, string from, string to, double takeoffWeightLbs, double mtowLbs)
    {
        string safeFrom = from ?? string.Empty;
        string safeTo = to ?? string.Empty;
        string prefix = LegPrefix(legNumber, safeFrom, safeTo);
        string msg = $"{prefix}{string.Create(PtBr, $"decolagem com {takeoffWeightLbs:N0} lbs para MTOW de {mtowLbs:N0} lbs.")}";
        return new ManifestIssue(ManifestIssueKind.Mtow, legNumber, safeFrom, safeTo, msg);
    }

    public static IReadOnlyList<ManifestIssue> Blocking(IReadOnlyList<ManifestIssue>? issues)
    {
        if (issues == null || issues.Count == 0)
            return Array.Empty<ManifestIssue>();

        return issues.Where(i => i != null && i.IsBlocking).ToList();
    }

    public static string FormatWarning(IReadOnlyList<ManifestIssue> issues, int maxListed = 4)
    {
        if (issues == null || issues.Count == 0)
            return string.Empty;

        var ordered = issues.Where(i => i.IsBlocking)
            .Concat(issues.Where(i => !i.IsBlocking))
            .ToList();

        int limit = maxListed > 0 ? maxListed : ordered.Count;
        var lines = new List<string>(Math.Min(limit, ordered.Count) + 1);

        foreach (var issue in ordered.Take(limit))
        {
            lines.Add($"• {issue.Message}");
        }

        int remaining = ordered.Count - limit;
        if (remaining > 0)
        {
            lines.Add($"• e mais {remaining} aviso(s).");
        }

        return string.Join("\n", lines);
    }
}
