using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Utils;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Ordena as missões do manifesto pela menor distância total entre unidades de rota,
    /// respeitando missões locais na origem, ordem manual (<see cref="Mission.RouteOrder"/>),
    /// ordem interna de escalas e absorção de contratos simples em escalas <c>full_stop</c>.
    /// </summary>
    public static class RouteOrderPlanner
    {
        public const int ExactLimit = 7;

        private const double Epsilon = 1e-9;

        private sealed record Hop(string Icao, GeoPoint? Coord);

        private sealed class RouteUnit
        {
            public required int InputIndex { get; init; }
            public required Mission? MultiStopMission { get; init; }
            public List<Mission> SimpleMissions { get; } = new();
            public required IReadOnlyList<Hop> Hops { get; init; }
            public HashSet<string>? FullStopIcaos { get; init; }
            /// <summary>Destino final do multi-escala (sempre pouso completo, qualquer que seja o modo das escalas).</summary>
            public string? FinalIcao { get; init; }

            public bool HasAllCoords => Hops.Count > 0 && Hops.All(h => h.Coord != null);
            public GeoPoint? FirstHopCoord => Hops.Count > 0 ? Hops[0].Coord : null;
            public GeoPoint? LastHopCoord => Hops.Count > 0 ? Hops[^1].Coord : null;

            public int? ManualOrder
            {
                get
                {
                    int? best = MultiStopMission?.RouteOrder;
                    foreach (var simple in SimpleMissions)
                    {
                        if (simple.RouteOrder.HasValue && (!best.HasValue || simple.RouteOrder.Value < best.Value))
                        {
                            best = simple.RouteOrder.Value;
                        }
                    }
                    return best;
                }
            }

            public void AppendMissionsTo(List<Mission> output)
            {
                if (MultiStopMission != null)
                {
                    output.Add(MultiStopMission);
                }
                output.AddRange(SimpleMissions);
            }
        }

        public static IReadOnlyList<Mission> Order(
            IReadOnlyList<Mission> missions,
            string originIcao,
            Func<string, GeoPoint?> airportByIcao)
        {
            if (missions == null || missions.Count == 0)
            {
                return Array.Empty<Mission>();
            }

            originIcao = (originIcao ?? string.Empty).Trim();
            airportByIcao ??= static _ => null;

            // 1. Missões locais/TGL na origem ficam no início, na ordem de entrada.
            var localMissions = new List<Mission>();
            var crossMissions = new List<Mission>();
            foreach (var m in missions)
            {
                if (m == null) continue;

                if (IsLocalAtOrigin(m, originIcao))
                {
                    localMissions.Add(m);
                }
                else
                {
                    crossMissions.Add(m);
                }
            }

            if (crossMissions.Count == 0)
            {
                return localMissions;
            }

            // 2. Construção das unidades de rota:
            //    (a) cada contrato multi-escala é uma unidade com hops fixos;
            //    (b) contratos simples cujo destino é escala full_stop restante ou o destino final entram nessa unidade;
            //    (c) demais contratos simples com mesmo destino formam uma unidade.
            var multiUnits = new List<RouteUnit>();
            var simpleEntries = new List<(int Index, Mission Mission)>();

            for (int i = 0; i < crossMissions.Count; i++)
            {
                var m = crossMissions[i];
                var stops = BriefingLegPlanner.ReadStops(m);
                if (stops.Count > 0)
                {
                    multiUnits.Add(CreateMultiStopUnit(i, m, stops, airportByIcao));
                }
                else
                {
                    simpleEntries.Add((i, m));
                }
            }

            var simpleUnitsByDest = new Dictionary<string, RouteUnit>(StringComparer.OrdinalIgnoreCase);
            var allUnits = new List<RouteUnit>(multiUnits);

            foreach (var (index, simple) in simpleEntries)
            {
                string destIcao = (simple.DestinationICAO ?? string.Empty).Trim();

                RouteUnit? absorber = null;
                if (!string.IsNullOrEmpty(destIcao))
                {
                    foreach (var mu in multiUnits)
                    {
                        if ((mu.FullStopIcaos != null && mu.FullStopIcaos.Contains(destIcao))
                            || string.Equals(mu.FinalIcao, destIcao, StringComparison.OrdinalIgnoreCase))
                        {
                            absorber = mu;
                            break;
                        }
                    }
                }

                if (absorber != null)
                {
                    absorber.SimpleMissions.Add(simple);
                    continue;
                }

                if (!simpleUnitsByDest.TryGetValue(destIcao, out var unit))
                {
                    unit = new RouteUnit
                    {
                        InputIndex = index,
                        MultiStopMission = null,
                        Hops = new[] { new Hop(destIcao, LookupCoord(airportByIcao, destIcao)) }
                    };
                    simpleUnitsByDest[destIcao] = unit;
                    allUnits.Add(unit);
                }

                unit.SimpleMissions.Add(simple);
            }

            // Preserva a ordem relativa de entrada entre todas as unidades.
            allUnits.Sort((a, b) => a.InputIndex.CompareTo(b.InputIndex));

            // 3. Unidades com RouteOrder não nulo vêm primeiro, em ordem crescente (empate: entrada).
            var manualUnits = allUnits
                .Where(u => u.ManualOrder.HasValue)
                .OrderBy(u => u.ManualOrder!.Value)
                .ThenBy(u => u.InputIndex)
                .ToList();

            GeoPoint? startCoord = LookupCoord(airportByIcao, originIcao);
            if (manualUnits.Count > 0)
            {
                startCoord = manualUnits[^1].LastHopCoord;
            }

            // 4. Demais unidades: sem coordenada (ou sem coordenada de partida) vão ao fim na ordem de entrada.
            var optimizable = new List<RouteUnit>();
            var unlocated = new List<RouteUnit>();

            foreach (var unit in allUnits)
            {
                if (unit.ManualOrder.HasValue)
                {
                    continue;
                }

                if (startCoord != null && unit.HasAllCoords)
                {
                    optimizable.Add(unit);
                }
                else
                {
                    unlocated.Add(unit);
                }
            }

            IReadOnlyList<RouteUnit> orderedOptimizable = optimizable.Count <= 1
                ? optimizable
                : (optimizable.Count <= ExactLimit
                    ? OptimizeExact(optimizable, startCoord!)
                    : OptimizeNearestNeighbor(optimizable, startCoord!));

            // 5. Saída: locais, depois manuais, otimizadas e sem coordenada.
            var result = new List<Mission>(localMissions.Count + crossMissions.Count);
            result.AddRange(localMissions);

            foreach (var unit in manualUnits)
            {
                unit.AppendMissionsTo(result);
            }

            foreach (var unit in orderedOptimizable)
            {
                unit.AppendMissionsTo(result);
            }

            foreach (var unit in unlocated)
            {
                unit.AppendMissionsTo(result);
            }

            return result;
        }

        private static bool IsLocalAtOrigin(Mission m, string originIcao)
        {
            if (!string.Equals(m.OriginICAO?.Trim(), originIcao, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (BriefingLegPlanner.ReadStops(m).Count > 0)
            {
                return false;
            }

            return string.Equals(m.DestinationICAO?.Trim(), originIcao, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrEmpty(m.MissionCategoryType)
                    && m.MissionCategoryType.Contains("Local", StringComparison.OrdinalIgnoreCase));
        }

        private static RouteUnit CreateMultiStopUnit(
            int inputIndex,
            Mission m,
            IReadOnlyList<StopPoint> stops,
            Func<string, GeoPoint?> airportByIcao)
        {
            int completed = MissionProgressCodec.Deserialize(m.ProgressData)?.CompletedStops ?? 0;
            var remainingStops = MultiLegContract.RemainingStops(stops, completed);
            string stopMode = MultiLegContract.ParseContract(m.ContractData)?.StopMode ?? "full_stop";
            if (string.IsNullOrWhiteSpace(stopMode))
            {
                stopMode = "full_stop";
            }

            HashSet<string>? fullStopIcaos = string.Equals(stopMode, "full_stop", StringComparison.OrdinalIgnoreCase)
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : null;

            var rawHops = new List<Hop>(remainingStops.Count + 1);
            foreach (var s in remainingStops)
            {
                string stopIcao = (s.Icao ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(stopIcao))
                {
                    fullStopIcaos?.Add(stopIcao);
                }

                bool hasExplicitCoord = !(s.Lat == 0.0 && s.Lon == 0.0);
                GeoPoint? coord = hasExplicitCoord
                    ? new GeoPoint(s.Lat, s.Lon)
                    : LookupCoord(airportByIcao, stopIcao);
                rawHops.Add(new Hop(stopIcao, coord));
            }

            string destIcao = (m.DestinationICAO ?? string.Empty).Trim();
            rawHops.Add(new Hop(destIcao, LookupCoord(airportByIcao, destIcao)));

            // Remove hops consecutivos repetidos mantendo a ordem das escalas restantes.
            var hops = new List<Hop>(rawHops.Count);
            string? prevIcao = null;
            foreach (var hop in rawHops)
            {
                if (prevIcao != null && string.Equals(hop.Icao, prevIcao, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                hops.Add(hop);
                prevIcao = hop.Icao;
            }

            if (hops.Count == 0)
            {
                hops.Add(new Hop(destIcao, LookupCoord(airportByIcao, destIcao)));
            }

            return new RouteUnit
            {
                InputIndex = inputIndex,
                MultiStopMission = m,
                Hops = hops,
                FullStopIcaos = fullStopIcaos,
                FinalIcao = string.IsNullOrEmpty(destIcao) ? null : destIcao
            };
        }

        private static GeoPoint? LookupCoord(Func<string, GeoPoint?> airportByIcao, string? icao)
        {
            if (string.IsNullOrWhiteSpace(icao))
            {
                return null;
            }

            return airportByIcao(icao.Trim());
        }

        private static IReadOnlyList<RouteUnit> OptimizeExact(IReadOnlyList<RouteUnit> units, GeoPoint startCoord)
        {
            int n = units.Count;
            var used = new bool[n];
            var current = new int[n];
            var best = new int[n];
            for (int i = 0; i < n; i++)
            {
                best[i] = i;
            }

            double bestCost = double.PositiveInfinity;

            void Search(int depth, GeoPoint prevCoord, double accCost)
            {
                if (depth == n)
                {
                    if (accCost < bestCost - Epsilon)
                    {
                        bestCost = accCost;
                        Array.Copy(current, best, n);
                    }
                    return;
                }

                // Loop em ordem crescente garante enumeração lexicográfica; empate mantém a primeira ordem.
                for (int i = 0; i < n; i++)
                {
                    if (used[i]) continue;

                    var first = units[i].FirstHopCoord!;
                    double step = LocationUtils.CalculateDistance(prevCoord.Lat, prevCoord.Lon, first.Lat, first.Lon);
                    double nextCost = accCost + step;
                    if (nextCost >= bestCost - Epsilon)
                    {
                        continue;
                    }

                    used[i] = true;
                    current[depth] = i;
                    Search(depth + 1, units[i].LastHopCoord!, nextCost);
                    used[i] = false;
                }
            }

            Search(0, startCoord, 0.0);

            var ordered = new List<RouteUnit>(n);
            for (int i = 0; i < n; i++)
            {
                ordered.Add(units[best[i]]);
            }
            return ordered;
        }

        private static IReadOnlyList<RouteUnit> OptimizeNearestNeighbor(IReadOnlyList<RouteUnit> units, GeoPoint startCoord)
        {
            int n = units.Count;
            var used = new bool[n];
            var ordered = new List<RouteUnit>(n);
            GeoPoint current = startCoord;

            for (int step = 0; step < n; step++)
            {
                int bestIndex = -1;
                double bestDist = double.PositiveInfinity;

                for (int i = 0; i < n; i++)
                {
                    if (used[i]) continue;

                    var first = units[i].FirstHopCoord!;
                    double dist = LocationUtils.CalculateDistance(current.Lat, current.Lon, first.Lat, first.Lon);
                    if (dist < bestDist - Epsilon)
                    {
                        bestDist = dist;
                        bestIndex = i;
                    }
                }

                used[bestIndex] = true;
                var chosen = units[bestIndex];
                ordered.Add(chosen);
                current = chosen.LastHopCoord!;
            }

            return ordered;
        }
    }
}
