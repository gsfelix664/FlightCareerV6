using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions;

public sealed record RemainingCapacity(int FreeSeats, double FreePayloadLbs, bool CabinLocked);

public static class ManifestFit
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static (int Pax, double PayloadLbs) FirstNavigationLoad(IReadOnlyList<Mission> items, string originIcao)
    {
        if (items.Count == 0)
            return (0, 0.0);

        var legs = BriefingLegPlanner.Plan(items, originIcao ?? string.Empty);
        var firstNav = legs.FirstOrDefault(l =>
            l.Kind == BriefingLegKind.Navigation || l.Kind == BriefingLegKind.ContractStop);

        if (firstNav == null || firstNav.Onboard.Count == 0)
            return (0, 0.0);

        int pax = 0;
        double payload = 0.0;
        foreach (var m in firstNav.Onboard)
        {
            if (m == null) continue;
            pax += m.PassengerCount;
            payload += m.PayloadLbs;
        }

        return (pax, payload);
    }

    /// <summary>
    /// Capacidade livre na 1ª perna de navegação do manifesto atual (a bordo).
    /// Sem contratos, retorna os limites cheios da aeronave.
    /// </summary>
    public static RemainingCapacity Remaining(
        IReadOnlyList<Mission>? onboard,
        string? originIcao,
        AircraftLoadLimits? limits,
        MissionCatalog? catalog = null)
    {
        if (limits == null)
            return new RemainingCapacity(0, 0.0, CabinLocked: false);

        int maxSeats = limits.IsCargoConfiguration ? 0 : Math.Max(0, limits.MaxPax);
        double maxPayload = Math.Max(0.0, limits.MaxPayloadLbs);

        var items = onboard?.Where(m => m != null).ToList() ?? new List<Mission>();
        if (items.Count == 0)
            return new RemainingCapacity(maxSeats, maxPayload, CabinLocked: false);

        bool cabinLocked = items.Any(m =>
            ManifestRules.IsExclusiveCabin(m, catalog) || ManifestRules.IsExclusiveBlocking(m, catalog));

        var (usedPax, usedPayload) = FirstNavigationLoad(items, originIcao ?? string.Empty);

        return new RemainingCapacity(
            FreeSeats: Math.Max(0, maxSeats - usedPax),
            FreePayloadLbs: Math.Max(0.0, maxPayload - usedPayload),
            CabinLocked: cabinLocked);
    }

    /// <summary>
    /// Retorna true se adicionar <paramref name="candidate"/> ao manifesto não gera nenhum
    /// <see cref="ManifestIssue"/> (nem aviso, nem bloqueio) em nenhuma perna.
    /// </summary>
    public static bool Fits(
        IReadOnlyList<Mission>? onboard,
        Mission? candidate,
        string? originIcao,
        AircraftLoadLimits? limits,
        MissionCatalog? catalog = null,
        CargoKindCatalog? cargoCatalog = null)
    {
        if (candidate == null || limits == null)
            return false;

        var items = onboard?.Where(m => m != null).ToList() ?? new List<Mission>();
        if (items.Any(m => ReferenceEquals(m, candidate) || (candidate.Id != Guid.Empty && m.Id == candidate.Id)))
            return true;

        var combined = new List<Mission>(items.Count + 1);
        combined.AddRange(items);
        combined.Add(candidate);

        string safeOrigin = !string.IsNullOrWhiteSpace(originIcao)
            ? originIcao
            : (candidate.OriginICAO ?? string.Empty);

        var legs = BriefingLegPlanner.Plan(combined, safeOrigin);
        return ManifestRules.CheckLegs(legs, limits, catalog, cargoCatalog).Count == 0;
    }

    public static string FormatRemaining(
        IReadOnlyList<Mission>? onboard,
        string? originIcao,
        AircraftLoadLimits? limits,
        MissionCatalog? catalog = null)
    {
        if (limits == null)
            return string.Empty;

        var items = onboard?.Where(m => m != null).ToList() ?? new List<Mission>();
        var remaining = Remaining(items, originIcao, limits, catalog);
        if (remaining.CabinLocked)
            return "Cabine exclusiva a bordo";

        var (usedPax, usedPayload) = FirstNavigationLoad(items, originIcao ?? string.Empty);
        string seatWord = remaining.FreeSeats == 1 ? "assento" : "assentos";

        if (items.Count == 0 || (usedPax == 0 && usedPayload == 0))
        {
            return string.Create(PtBr, $"Livre: {remaining.FreeSeats} {seatWord} · {remaining.FreePayloadLbs:N0} lb");
        }

        return string.Create(
            PtBr,
            $"A bordo: {usedPax} pax · {usedPayload:N0} lb — livre: {remaining.FreeSeats} {seatWord} · {remaining.FreePayloadLbs:N0} lb");
    }
}
