using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions;

public enum BriefingLegKind
{
    Navigation,
    ContractStop,
    TouchAndGo,
    Local
}

public sealed record BriefingLegPlan(
    string From,
    string To,
    BriefingLegKind Kind,
    Mission? Mission,
    string StopMode,            // "full_stop" | "touch_and_go" (só relevante em ContractStop; senão "full_stop")
    bool IsFinalLegOfMission,   // true na última perna de cada missão (TouchAndGo/Local: true)
    double? ToLat,
    double? ToLon,              // coordenada da escala vinda do StopPoint (null se não houver)
    IReadOnlyList<Mission> Delivered,
    IReadOnlyList<Mission> Onboard
);

public static class BriefingLegPlanner
{
    private sealed record DraftLeg(
        string From,
        string To,
        BriefingLegKind Kind,
        Mission? Mission,
        string StopMode,
        bool IsFinalLegOfMission,
        double? ToLat,
        double? ToLon,
        IReadOnlyList<Mission> Delivered
    );

    public static IReadOnlyList<StopPoint> ReadStops(Mission m)
    {
        if (m == null || string.IsNullOrWhiteSpace(m.ContractData))
            return Array.Empty<StopPoint>();

        try
        {
            var data = JsonSerializer.Deserialize<MultiStopContractData>(m.ContractData);
            if (data?.Stops != null && data.Stops.Count > 0)
            {
                return data.Stops;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BriefingLegPlanner] Erro ao ler Stops ({m.Id}): {ex.Message}");
        }

        return Array.Empty<StopPoint>();
    }

    private static bool IsMultiStopContract(Mission m) => ReadStops(m).Count > 0;

    private static int ReadCompletedStops(Mission m) =>
        MissionProgressCodec.Deserialize(m.ProgressData)?.CompletedStops ?? 0;

    private static IReadOnlyList<StopPoint> ReadRemainingStops(Mission m)
    {
        var stops = ReadStops(m);
        if (stops.Count == 0)
        {
            return Array.Empty<StopPoint>();
        }

        return MultiLegContract.RemainingStops(stops, ReadCompletedStops(m));
    }

    private static string ReadStopMode(Mission m)
    {
        if (m == null || string.IsNullOrWhiteSpace(m.ContractData))
            return "full_stop";

        try
        {
            var data = JsonSerializer.Deserialize<MultiStopContractData>(m.ContractData);
            if (!string.IsNullOrWhiteSpace(data?.StopMode))
            {
                return data.StopMode;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BriefingLegPlanner] Erro ao ler StopMode ({m.Id}): {ex.Message}");
        }

        return "full_stop";
    }

    public static IReadOnlyList<BriefingLegPlan> Plan(IReadOnlyList<Mission> accepted, string originIcao) =>
        Plan(accepted, originIcao, airportByIcao: null);

    public static IReadOnlyList<BriefingLegPlan> Plan(
        IReadOnlyList<Mission> accepted,
        string originIcao,
        Func<string, GeoPoint?>? airportByIcao)
    {
        if (accepted == null || accepted.Count == 0)
            return Array.Empty<BriefingLegPlan>();

        originIcao ??= string.Empty;

        if (airportByIcao != null)
        {
            accepted = RouteOrderPlanner.Order(accepted, originIcao, airportByIcao);
        }

        // 1. Grupo local na origem: missão com OriginICAO == originIcao e sem escalas
        //    e (DestinationICAO == originIcao ou categoria contém "Local", ignorando maiúsculas).
        //    Vira uma perna (originIcao, originIcao): TouchAndGo se RequiredTouchAndGoes > 0, senão Local.
        var localMissionsAtOrigin = accepted
            .Where(m => string.Equals(m.OriginICAO, originIcao, StringComparison.OrdinalIgnoreCase)
                     && !IsMultiStopContract(m)
                     && (string.Equals(m.DestinationICAO, originIcao, StringComparison.OrdinalIgnoreCase)
                         || (!string.IsNullOrEmpty(m.MissionCategoryType) && m.MissionCategoryType.Contains("Local", StringComparison.OrdinalIgnoreCase))))
            .ToList();

        var drafts = new List<DraftLeg>();

        foreach (var lm in localMissionsAtOrigin)
        {
            var kind = lm.RequiredTouchAndGoes > 0 ? BriefingLegKind.TouchAndGo : BriefingLegKind.Local;
            drafts.Add(new DraftLeg(
                From: originIcao,
                To: originIcao,
                Kind: kind,
                Mission: lm,
                StopMode: "full_stop",
                IsFinalLegOfMission: true,
                ToLat: null,
                ToLon: null,
                Delivered: new[] { lm }
            ));
        }

        // 2. Demais missões: encadeamento e agrupamento
        var remainingCrossMissions = accepted
            .Where(m => !localMissionsAtOrigin.Contains(m))
            .ToList();

        string currentHop = originIcao;
        var visitedDepartures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(originIcao))
        {
            visitedDepartures.Add(originIcao);
        }

        int safetyGuard = 0;

        while (remainingCrossMissions.Any() && safetyGuard++ < 50)
        {
            // 1. Encontrar missão que decola do aeroporto atual
            var nextMission = remainingCrossMissions.FirstOrDefault(m =>
                string.Equals(m.OriginICAO, currentHop, StringComparison.OrdinalIgnoreCase) &&
                (!string.Equals(m.DestinationICAO, currentHop, StringComparison.OrdinalIgnoreCase) || IsMultiStopContract(m)));

            if (nextMission == null && !string.Equals(currentHop, originIcao, StringComparison.OrdinalIgnoreCase))
            {
                // 2. Se currentHop != originIcao, verificar se há contrato simples para o mesmo destino
                var sameDestMission = remainingCrossMissions.FirstOrDefault(m =>
                    !IsMultiStopContract(m) &&
                    string.Equals(m.DestinationICAO, currentHop, StringComparison.OrdinalIgnoreCase));
                if (sameDestMission != null)
                {
                    var groupedSameDest = remainingCrossMissions
                        .Where(m => !IsMultiStopContract(m)
                                 && string.Equals(m.OriginICAO, sameDestMission.OriginICAO, StringComparison.OrdinalIgnoreCase)
                                 && string.Equals(m.DestinationICAO, sameDestMission.DestinationICAO, StringComparison.OrdinalIgnoreCase))
                        .ToList();

                    string legFrom = !string.IsNullOrWhiteSpace(sameDestMission.OriginICAO)
                        ? sameDestMission.OriginICAO
                        : originIcao;

                    drafts.Add(new DraftLeg(
                        From: legFrom,
                        To: currentHop,
                        Kind: BriefingLegKind.Navigation,
                        Mission: sameDestMission,
                        StopMode: "full_stop",
                        IsFinalLegOfMission: true,
                        ToLat: null,
                        ToLon: null,
                        Delivered: groupedSameDest
                    ));

                    foreach (var gm in groupedSameDest)
                    {
                        remainingCrossMissions.Remove(gm);
                    }
                    continue;
                }

                // 3. Se não, procurar missão carregada na base
                nextMission = remainingCrossMissions.FirstOrDefault(m =>
                    string.Equals(m.OriginICAO, originIcao, StringComparison.OrdinalIgnoreCase));
            }

            // 4. Fallback se ainda for nulo
            if (nextMission == null)
            {
                nextMission = remainingCrossMissions.First();
            }

            if (!string.IsNullOrWhiteSpace(currentHop))
            {
                visitedDepartures.Add(currentHop);
            }

            if (!IsMultiStopContract(nextMission))
            {
                var grouped = new List<Mission> { nextMission };
                foreach (var candidate in remainingCrossMissions)
                {
                    if (ReferenceEquals(candidate, nextMission) || IsMultiStopContract(candidate))
                        continue;

                    if (!string.Equals(candidate.DestinationICAO, nextMission.DestinationICAO, StringComparison.OrdinalIgnoreCase))
                        continue;

                    bool sameOrigin = string.Equals(candidate.OriginICAO, nextMission.OriginICAO, StringComparison.OrdinalIgnoreCase);
                    bool alreadyBoarded = !string.IsNullOrWhiteSpace(candidate.OriginICAO)
                                       && visitedDepartures.Contains(candidate.OriginICAO);

                    if (sameOrigin || alreadyBoarded)
                    {
                        grouped.Add(candidate);
                    }
                }

                drafts.Add(new DraftLeg(
                    From: currentHop,
                    To: nextMission.DestinationICAO,
                    Kind: BriefingLegKind.Navigation,
                    Mission: nextMission,
                    StopMode: "full_stop",
                    IsFinalLegOfMission: true,
                    ToLat: null,
                    ToLon: null,
                    Delivered: grouped
                ));

                foreach (var gm in grouped)
                {
                    remainingCrossMissions.Remove(gm);
                }
                currentHop = nextMission.DestinationICAO;
            }
            else
            {
                string stopMode = ReadStopMode(nextMission);
                var remainingStops = ReadRemainingStops(nextMission);

                // hops = ICAOs das escalas restantes em ordem e por fim DestinationICAO;
                // descarte um hop igual ao anterior (inclusive a primeira escala igual ao hop atual e a última escala igual ao destino).
                var candidates = new List<(string Icao, double? Lat, double? Lon)>();
                foreach (var s in remainingStops)
                {
                    candidates.Add((s.Icao, s.Lat, s.Lon));
                }
                candidates.Add((nextMission.DestinationICAO, null, null));

                string prevIcao = currentHop;
                var filtered = new List<(string Icao, double? Lat, double? Lon)>();
                foreach (var c in candidates)
                {
                    if (string.Equals(c.Icao, prevIcao, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    filtered.Add(c);
                    prevIcao = c.Icao;
                }

                if (filtered.Count == 0)
                {
                    filtered.Add((nextMission.DestinationICAO, null, null));
                }

                string legFrom = currentHop;
                for (int i = 0; i < filtered.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(legFrom))
                    {
                        visitedDepartures.Add(legFrom);
                    }

                    var target = filtered[i];
                    bool isLast = (i == filtered.Count - 1);
                    if (isLast)
                    {
                        // O destino final é sempre pouso completo: contratos simples já a bordo com o mesmo destino
                        // descem nesta perna (antes viravam uma perna extra com o mesmo destino).
                        var deliveredFinal = new List<Mission> { nextMission };
                        foreach (var candidate in remainingCrossMissions)
                        {
                            if (ReferenceEquals(candidate, nextMission) || IsMultiStopContract(candidate))
                                continue;

                            if (!string.Equals(candidate.DestinationICAO, target.Icao, StringComparison.OrdinalIgnoreCase))
                                continue;

                            bool sameOrigin = string.Equals(candidate.OriginICAO, nextMission.OriginICAO, StringComparison.OrdinalIgnoreCase);
                            bool alreadyBoarded = !string.IsNullOrWhiteSpace(candidate.OriginICAO)
                                               && visitedDepartures.Contains(candidate.OriginICAO);

                            if (sameOrigin || alreadyBoarded)
                            {
                                deliveredFinal.Add(candidate);
                            }
                        }

                        foreach (var dm in deliveredFinal)
                        {
                            if (!ReferenceEquals(dm, nextMission))
                            {
                                remainingCrossMissions.Remove(dm);
                            }
                        }

                        drafts.Add(new DraftLeg(
                            From: legFrom,
                            To: target.Icao,
                            Kind: BriefingLegKind.Navigation,
                            Mission: nextMission,
                            StopMode: "full_stop",
                            IsFinalLegOfMission: true,
                            ToLat: null,
                            ToLon: null,
                            Delivered: deliveredFinal
                        ));
                    }
                    else
                    {
                        var stopDelivered = Array.Empty<Mission>();
                        if (string.Equals(stopMode, "full_stop", StringComparison.OrdinalIgnoreCase))
                        {
                            var deliveredHere = new List<Mission>();
                            foreach (var candidate in remainingCrossMissions)
                            {
                                if (ReferenceEquals(candidate, nextMission) || IsMultiStopContract(candidate))
                                    continue;

                                if (!string.Equals(candidate.DestinationICAO, target.Icao, StringComparison.OrdinalIgnoreCase))
                                    continue;

                                bool sameOrigin = string.Equals(candidate.OriginICAO, nextMission.OriginICAO, StringComparison.OrdinalIgnoreCase);
                                bool alreadyBoarded = !string.IsNullOrWhiteSpace(candidate.OriginICAO)
                                                   && visitedDepartures.Contains(candidate.OriginICAO);

                                if (sameOrigin || alreadyBoarded)
                                {
                                    deliveredHere.Add(candidate);
                                }
                            }

                            if (deliveredHere.Count > 0)
                            {
                                foreach (var dm in deliveredHere)
                                {
                                    remainingCrossMissions.Remove(dm);
                                }
                                stopDelivered = deliveredHere.ToArray();
                            }
                        }

                        drafts.Add(new DraftLeg(
                            From: legFrom,
                            To: target.Icao,
                            Kind: BriefingLegKind.ContractStop,
                            Mission: nextMission,
                            StopMode: stopMode,
                            IsFinalLegOfMission: false,
                            ToLat: target.Lat,
                            ToLon: target.Lon,
                            Delivered: stopDelivered
                        ));
                    }
                    legFrom = target.Icao;
                }

                remainingCrossMissions.Remove(nextMission);
                currentHop = nextMission.DestinationICAO;
            }
        }

        // 3. Cálculo de Onboard e materialização
        var onboardByLeg = new List<Mission>[drafts.Count];
        for (int k = 0; k < drafts.Count; k++)
        {
            onboardByLeg[k] = new List<Mission>();
        }

        var deliveryIndex = new Dictionary<Mission, int>(ReferenceEqualityComparer.Instance);
        var firstOwnedLegIndex = new Dictionary<Mission, int>(ReferenceEqualityComparer.Instance);
        int firstNonLocalIndex = -1;

        for (int k = 0; k < drafts.Count; k++)
        {
            var draft = drafts[k];
            if (draft.Kind != BriefingLegKind.TouchAndGo && draft.Kind != BriefingLegKind.Local && firstNonLocalIndex < 0)
            {
                firstNonLocalIndex = k;
            }

            if (draft.Mission != null)
            {
                firstOwnedLegIndex.TryAdd(draft.Mission, k);
            }

            foreach (var delivered in draft.Delivered)
            {
                deliveryIndex[delivered] = k;
            }
        }

        foreach (var m in accepted)
        {
            if (!deliveryIndex.TryGetValue(m, out int d))
                continue;

            if (drafts[d].Kind == BriefingLegKind.TouchAndGo || drafts[d].Kind == BriefingLegKind.Local)
            {
                onboardByLeg[d].Add(m);
                continue;
            }

            int ownFirst = firstOwnedLegIndex.TryGetValue(m, out int f) ? Math.Min(f, d) : d;
            int boardIndex;

            if (IsMultiStopContract(m) && ReadCompletedStops(m) > 0)
            {
                boardIndex = firstNonLocalIndex >= 0 ? Math.Min(firstNonLocalIndex, ownFirst) : ownFirst;
            }
            else
            {
                int foundOriginLeg = -1;
                for (int k = 0; k <= ownFirst; k++)
                {
                    if (drafts[k].Kind == BriefingLegKind.TouchAndGo || drafts[k].Kind == BriefingLegKind.Local)
                        continue;

                    if (string.Equals(drafts[k].From, m.OriginICAO, StringComparison.OrdinalIgnoreCase))
                    {
                        foundOriginLeg = k;
                        break;
                    }
                }

                if (foundOriginLeg >= 0)
                {
                    boardIndex = foundOriginLeg;
                }
                else if (string.Equals(m.OriginICAO, originIcao, StringComparison.OrdinalIgnoreCase) && firstNonLocalIndex >= 0)
                {
                    boardIndex = Math.Min(firstNonLocalIndex, ownFirst);
                }
                else
                {
                    boardIndex = ownFirst;
                }
            }

            for (int k = boardIndex; k <= d; k++)
            {
                if (drafts[k].Kind == BriefingLegKind.TouchAndGo || drafts[k].Kind == BriefingLegKind.Local)
                    continue;

                onboardByLeg[k].Add(m);
            }
        }

        var legs = new List<BriefingLegPlan>(drafts.Count);
        for (int k = 0; k < drafts.Count; k++)
        {
            var draft = drafts[k];
            legs.Add(new BriefingLegPlan(
                From: draft.From,
                To: draft.To,
                Kind: draft.Kind,
                Mission: draft.Mission,
                StopMode: draft.StopMode,
                IsFinalLegOfMission: draft.IsFinalLegOfMission,
                ToLat: draft.ToLat,
                ToLon: draft.ToLon,
                Delivered: draft.Delivered,
                Onboard: onboardByLeg[k]
            ));
        }

        return legs;
    }
}
