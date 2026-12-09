using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.TestPilot.Scenarios.State;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.TestPilot.Engine
{
    public sealed record PreparedFlightContext(
        PreparedFlight Summary,
        Pilot Pilot,
        PilotAircraft Aircraft,
        Mission Mission,
        IReadOnlyList<string>? StateLog = null);

    public static class FlightPreparation
    {
        private const double AirportSearchRadiusNm = 3.0;
        private const double AirportBoxDegrees = 0.1;
        private const int MaxBoardGenerationAttempts = 8;

        public static async Task<PreparedFlightContext> PrepareAsync(
            WorkDbContextFactory factory,
            PartCatalog partCatalog,
            IClock clock,
            ReplayOptions options,
            DateTime startUtc,
            SimTelemetry startTel,
            SimWeightState? startWeight,
            SimTelemetry? finalGroundTel,
            IReadOnlyList<(DateTime Utc, SimTelemetry Tel)> track)
        {
            var ptBr = CultureInfo.GetCultureInfo("pt-BR");
            var adjustments = new List<string>();

            Guid pilotId;
            Guid aircraftId;
            Guid missionId;
            string originIcao;
            string expectedDestIcao;
            double startFuelGallons;
            string aircraftPrefix;
            string missionSubId;
            string missionTitle;
            bool missionFitsTrack;
            string missionFitReason;
            IReadOnlyList<string> stateLog = Array.Empty<string>();

            await using (var ctx = await factory.CreateDbContextAsync())
            {
                var pilot = await ResolvePilotAsync(ctx, options.Pilot);
                var aircraft = await ResolveAircraftAsync(ctx, pilot, startTel, options.Aircraft);

                var originAirport = await FindNearestAirportAsync(ctx, startTel.Latitude, startTel.Longitude, AirportSearchRadiusNm)
                    ?? throw new InvalidOperationException(
                        $"Nenhum aeroporto encontrado a até {AirportSearchRadiusNm:F1} NM da posição inicial ({startTel.Latitude:F5}, {startTel.Longitude:F5}).");
                originIcao = originAirport.ICAO;

                Airport? expectedDestAirport = null;
                if (finalGroundTel.HasValue)
                {
                    expectedDestAirport = await FindNearestAirportAsync(ctx, finalGroundTel.Value.Latitude, finalGroundTel.Value.Longitude, AirportSearchRadiusNm);
                }
                expectedDestIcao = expectedDestAirport?.ICAO ?? originIcao;

                double ex1 = startWeight.HasValue ? startWeight.Value.FuelTotalGallonsEx1 : 0.0;
                startFuelGallons = Math.Round(SimLoadMath.TotalFuelGallons(ex1, startTel.FuelTotalGallons, startTel.UnusableFuelGallons), 1);

                if (!string.Equals(pilot.CurrentAirportICAO, originIcao, StringComparison.OrdinalIgnoreCase))
                {
                    adjustments.Add($"Posição do piloto: {NullOrEmpty(pilot.CurrentAirportICAO)} → {originIcao}");
                    pilot.CurrentAirportICAO = originIcao;
                }

                if (pilot.ActiveAircraftId != aircraft.Id)
                {
                    adjustments.Add($"Aeronave ativa do piloto ajustada para {aircraft.Prefix}");
                    pilot.ActiveAircraftId = aircraft.Id;
                }

                if (!string.Equals(aircraft.CurrentLocationICAO, originIcao, StringComparison.OrdinalIgnoreCase))
                {
                    adjustments.Add($"Posição da aeronave: {NullOrEmpty(aircraft.CurrentLocationICAO)} → {originIcao}");
                    aircraft.CurrentLocationICAO = originIcao;
                }

                if (Math.Abs(aircraft.FuelAmount - startFuelGallons) > 0.05)
                {
                    adjustments.Add(string.Create(ptBr, $"Combustível do hangar: {aircraft.FuelAmount:F1} → {startFuelGallons:F1} gal"));
                }
                aircraft.FuelAmount = startFuelGallons;

                if (aircraft.IsInterdicted)
                {
                    string reason = string.IsNullOrWhiteSpace(aircraft.InterdictionReason) ? "sem motivo" : aircraft.InterdictionReason;
                    aircraft.IsInterdicted = false;
                    aircraft.InterdictionReason = string.Empty;
                    adjustments.Add($"Interdição removida na cópia ({reason})");
                }

                var openGroundingDefects = await ctx.AircraftDefects
                    .Where(d => d.PilotAircraftId == aircraft.Id && !d.IsResolved && d.IsGrounding)
                    .ToListAsync();
                foreach (var defect in openGroundingDefects)
                {
                    defect.IsResolved = true;
                    defect.ResolvedAtUtc = clock.UtcNow;
                    adjustments.Add($"Pane impeditiva resolvida na cópia: {defect.Code} ({defect.Title})");
                }

                bool isChain = options.Legs == 2;

                var brokenParts = await ctx.AircraftParts
                    .Where(p => p.PilotAircraftId == aircraft.Id && p.IsBroken)
                    .ToListAsync();
                var groundingParts = PartAirworthiness.GroundingParts(brokenParts, partCatalog);
                foreach (var part in groundingParts)
                {
                    part.IsBroken = false;
                    part.BrokenAtUtc = null;
                    if (isChain && part.Health < 50.0)
                    {
                        double oldHealth = part.Health;
                        part.Health = 100.0;
                        if (part.KnownHealth.HasValue)
                        {
                            part.KnownHealth = 100.0;
                        }
                        adjustments.Add(string.Create(ptBr, $"Peça impeditiva restaurada na cópia (cadeia): {part.PartId} (motor {part.EngineIndex}, saúde {oldHealth:F1}% → 100,0%)"));
                    }
                    else
                    {
                        adjustments.Add($"Peça impeditiva destravada na cópia: {part.PartId} (motor {part.EngineIndex}, saúde mantida em {part.Health:F1}%)");
                    }
                }
                var (chosenMission, fitsTrackInitial, fitReasonInitial, redirectToDest) = await ResolveMissionAsync(
                    ctx,
                    factory,
                    pilot,
                    originAirport,
                    expectedDestIcao,
                    options.Mission,
                    options.MissionPick,
                    options.Seed,
                    isChain,
                    track,
                    adjustments);

                bool fitsTrack = fitsTrackInitial;
                string fitReason = fitReasonInitial;

                var trackedMission = await ctx.Missions.FirstAsync(m => m.Id == chosenMission.Id);
                if (redirectToDest &&
                    expectedDestAirport != null &&
                    !string.Equals(trackedMission.DestinationICAO, expectedDestIcao, StringComparison.OrdinalIgnoreCase))
                {
                    trackedMission.DestinationICAO = expectedDestIcao;
                    trackedMission.DistanceNM = Math.Max(
                        1.0,
                        Math.Round(LocationUtils.CalculateDistance(
                            originAirport.Latitude,
                            originAirport.Longitude,
                            expectedDestAirport.Latitude,
                            expectedDestAirport.Longitude), 1));
                    trackedMission.ProgressData = null;
                    trackedMission.OverflyWaypoints = null;
                    trackedMission.RequiredTouchAndGoes = 0;
                    adjustments.Add($"missão redirecionada na cópia para {expectedDestIcao} (cadeia)");
                    (fitsTrack, fitReason) = MissionTrackFit.Evaluate(ctx, trackedMission, track);
                }

                if (!trackedMission.IsAccepted)
                {
                    ContractLifecycle.CaptureOriginalSnapshot(trackedMission);
                    trackedMission.IsAccepted = true;
                    trackedMission.PilotId = pilot.Id;
                    adjustments.Add($"Missão aceita na cópia: [{trackedMission.SubId ?? "-"}] {trackedMission.Title} ({trackedMission.OriginICAO} → {trackedMission.DestinationICAO})");
                }

                var parsedState = StateSpec.Parse(options.State);
                if (parsedState.Count > 0)
                {
                    var stateRng = new SystemRandomSource(options.Seed ^ 0x53544154);
                    stateLog = await StateMutator.ApplyAsync(ctx, pilot, aircraft, parsedState, stateRng, partCatalog);
                    adjustments.AddRange(stateLog);
                }

                await ctx.SaveChangesAsync();

                pilotId = pilot.Id;
                aircraftId = aircraft.Id;
                aircraftPrefix = aircraft.Prefix;
                missionId = trackedMission.Id;
                missionSubId = trackedMission.SubId ?? string.Empty;
                missionTitle = trackedMission.Title;
                missionFitsTrack = fitsTrack;
                missionFitReason = fitReason;
            }

            await using var readCtx = await factory.CreateDbContextAsync();
            var loadedPilot = await readCtx.Pilots.AsNoTracking().FirstAsync(p => p.Id == pilotId);
            var loadedAircraft = await readCtx.PilotAircrafts
                .AsNoTracking()
                .Include(a => a.AircraftType)
                .FirstAsync(a => a.Id == aircraftId);
            var loadedMission = await readCtx.Missions.AsNoTracking().FirstAsync(m => m.Id == missionId);

            var summary = new PreparedFlight(
                pilotId,
                aircraftId,
                aircraftPrefix,
                missionId,
                missionSubId,
                missionTitle,
                originIcao,
                expectedDestIcao,
                startUtc,
                startFuelGallons,
                adjustments,
                missionFitsTrack,
                missionFitReason,
                loadedMission.DestinationICAO ?? string.Empty);

            return new PreparedFlightContext(summary, loadedPilot, loadedAircraft, loadedMission, stateLog);
        }

        public static async Task<Pilot> ResolvePilotAsync(AppDbContext ctx, string? pilotOption)
        {
            var pilots = await ctx.Pilots.ToListAsync();
            if (pilots.Count == 0)
            {
                throw new InvalidOperationException("Nenhum piloto encontrado no banco.");
            }

            if (string.IsNullOrWhiteSpace(pilotOption))
            {
                if (pilots.Count == 1) return pilots[0];
                string list = string.Join(", ", pilots.Select(p => $"{p.Name} ({p.Id})"));
                throw new InvalidOperationException($"Vários pilotos encontrados no banco. Informe --pilot. Disponíveis: {list}");
            }

            string query = pilotOption.Trim();
            Pilot? match = null;
            if (Guid.TryParse(query, out var id))
            {
                match = pilots.FirstOrDefault(p => p.Id == id);
            }
            match ??= pilots.FirstOrDefault(p => string.Equals(p.Name, query, StringComparison.OrdinalIgnoreCase));

            if (match == null)
            {
                string list = string.Join(", ", pilots.Select(p => $"{p.Name} ({p.Id})"));
                throw new InvalidOperationException($"Piloto '{query}' não encontrado. Disponíveis: {list}");
            }

            return match;
        }

        private static async Task<PilotAircraft> ResolveAircraftAsync(
            AppDbContext ctx,
            Pilot pilot,
            SimTelemetry startTel,
            string? aircraftOption)
        {
            var hangar = await ctx.PilotAircrafts
                .Include(a => a.AircraftType)
                .Where(a => a.PilotId == pilot.Id)
                .ToListAsync();

            if (hangar.Count == 0)
            {
                throw new InvalidOperationException($"O piloto '{pilot.Name}' não possui aeronaves no hangar.");
            }

            if (!string.IsNullOrWhiteSpace(aircraftOption))
            {
                string prefix = aircraftOption.Trim();
                var byPrefix = hangar.FirstOrDefault(a => string.Equals(a.Prefix, prefix, StringComparison.OrdinalIgnoreCase));
                if (byPrefix == null)
                {
                    string list = string.Join(", ", hangar.Select(a => $"{a.Prefix} ({a.AircraftType?.Model ?? "?"})"));
                    throw new InvalidOperationException($"Aeronave '{prefix}' não encontrada no hangar de '{pilot.Name}'. Disponíveis: {list}");
                }
                return byPrefix;
            }

            string title = startTel.Title ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(title))
            {
                var byModel = hangar
                    .Where(a => !string.IsNullOrWhiteSpace(a.AircraftType?.Model) &&
                                title.StartsWith(a.AircraftType!.Model, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(a => a.AircraftType!.Model.Length)
                    .FirstOrDefault();
                if (byModel != null) return byModel;
            }

            if (pilot.ActiveAircraftId.HasValue)
            {
                var active = hangar.FirstOrDefault(a => a.Id == pilot.ActiveAircraftId.Value);
                if (active != null) return active;
            }

            throw new InvalidOperationException(
                $"Não foi possível identificar a aeronave para o título '{title}'. Informe --aircraft.");
        }

        internal static async Task<string?> FindNearestAirportIcaoAsync(
            AppDbContext ctx,
            double lat,
            double lon,
            double maxDistanceNm = AirportSearchRadiusNm)
        {
            var airport = await FindNearestAirportAsync(ctx, lat, lon, maxDistanceNm);
            return airport?.ICAO;
        }

        internal static async Task<Airport?> FindNearestAirportAsync(
            AppDbContext ctx,
            double lat,
            double lon,
            double maxDistanceNm = AirportSearchRadiusNm)
        {
            var candidates = await ctx.Airports
                .AsNoTracking()
                .Where(a => a.Latitude >= lat - AirportBoxDegrees && a.Latitude <= lat + AirportBoxDegrees &&
                            a.Longitude >= lon - AirportBoxDegrees && a.Longitude <= lon + AirportBoxDegrees)
                .ToListAsync();

            return candidates
                .Select(a => (Airport: a, DistNm: LocationUtils.CalculateDistance(lat, lon, a.Latitude, a.Longitude)))
                .Where(x => x.DistNm <= maxDistanceNm)
                .OrderBy(x => x.DistNm)
                .Select(x => x.Airport)
                .FirstOrDefault();
        }

        private sealed record EvaluatedMission(Mission Mission, bool MatchesDest, bool Fits, string Reason);

        private static bool IsInstructionMission(Mission m, MissionDefinition? def)
        {
            if (def?.Board == MissionBoardKind.Instrucao) return true;
            if (string.Equals(m.MissionCategoryType, "Instrucao", StringComparison.OrdinalIgnoreCase)) return true;
            if (m.SubId?.StartsWith("instrucao", StringComparison.OrdinalIgnoreCase) == true) return true;
            return def?.Generator is "local_instruction" or "tgl_circuit" or "checkride" or "stol_training";
        }

        private static bool IsChainPointToPointEligible(Mission m)
        {
            if (string.Equals(m.OriginICAO, m.DestinationICAO, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var def = MissionCatalog.Shared.Get(m.SubId);
            if (MultiLegContract.IsMultiLeg(def?.Generator))
            {
                return false;
            }

            return !IsInstructionMission(m, def);
        }

        private static bool IsCleanPointToPoint(Mission m)
        {
            return IsChainPointToPointEligible(m) &&
                   string.IsNullOrWhiteSpace(m.OverflyWaypoints) &&
                   m.RequiredTouchAndGoes == 0 &&
                   string.IsNullOrWhiteSpace(m.ContractData);
        }

        private static async Task<(Mission Mission, bool Fits, string Reason, bool RedirectToDest)> ResolveMissionAsync(
            AppDbContext ctx,
            WorkDbContextFactory factory,
            Pilot pilot,
            Airport originAirport,
            string expectedDestIcao,
            string? missionSubIdOption,
            string? missionPickOption,
            int seed,
            bool isChain,
            IReadOnlyList<(DateTime Utc, SimTelemetry Tel)> track,
            List<string> adjustments)
        {
            string pick = NormalizeMissionPick(missionPickOption);
            if (pick == "aleatoria")
            {
                return await ResolveRandomMissionAsync(
                    ctx,
                    factory,
                    pilot,
                    originAirport,
                    expectedDestIcao,
                    missionSubIdOption,
                    seed,
                    isChain,
                    track,
                    adjustments);
            }

            var evaluated = EvaluateCandidates(
                ctx,
                await LoadMissionCandidatesAsync(ctx, pilot, originAirport.ICAO, missionSubIdOption),
                expectedDestIcao,
                track);

            bool hasFittingAtDest = evaluated.Any(c =>
                c.MatchesDest && c.Fits && (!isChain || IsChainPointToPointEligible(c.Mission)));

            if (!hasFittingAtDest && string.IsNullOrWhiteSpace(missionSubIdOption))
            {
                for (int attempt = 1; attempt <= MaxBoardGenerationAttempts; attempt++)
                {
                    await RegenerateOriginBoardAsync(factory, pilot, originAirport.ICAO, seed + attempt);

                    evaluated = EvaluateCandidates(
                        ctx,
                        await LoadMissionCandidatesAsync(ctx, pilot, originAirport.ICAO, missionSubIdOption),
                        expectedDestIcao,
                        track);

                    int fittingCount = evaluated.Count(c =>
                        c.MatchesDest && c.Fits && (!isChain || IsChainPointToPointEligible(c.Mission)));
                    adjustments.Add($"Tentativa {attempt}/{MaxBoardGenerationAttempts} de gerar quadro em {originAirport.ICAO} (seed {seed + attempt}): {fittingCount} compatível(is) com a trajetória");

                    if (fittingCount > 0)
                    {
                        hasFittingAtDest = true;
                        break;
                    }

                    // Cadeia: um quadro com missão ponto a ponto já basta (ela é redirecionada a D); regerar
                    // de novo poderia trocá-lo por um só de instrução/multipernas, que não serve à cadeia.
                    if (isChain && evaluated.Any(c => IsChainPointToPointEligible(c.Mission)))
                    {
                        break;
                    }
                }
            }

            if (evaluated.Count == 0)
            {
                string filterMsg = string.IsNullOrWhiteSpace(missionSubIdOption) ? "" : $" com SubId '{missionSubIdOption}'";
                throw new InvalidOperationException(
                    $"Nenhuma missão disponível em {originAirport.ICAO}{filterMsg} compatível com a fase {pilot.CareerPhase}.");
            }

            if (isChain)
            {
                var directMatches = evaluated
                    .Where(c => c.MatchesDest && c.Fits && IsChainPointToPointEligible(c.Mission))
                    .OrderByDescending(c => c.Mission.IsAccepted && c.Mission.PilotId == pilot.Id)
                    .ThenByDescending(c => c.Mission.RewardMoney)
                    .ToList();

                if (directMatches.Count > 0)
                {
                    var chosenDirect = directMatches[0];
                    return (chosenDirect.Mission, chosenDirect.Fits, chosenDirect.Reason, false);
                }

                // Multipernas e instrução exigem escalas/manobras pelo gerador do catálogo: redirecionadas a D,
                // nunca seriam entregues (o contrato volta ao quadro). Só --mission explícito pode usá-las.
                var redirectPool = string.IsNullOrWhiteSpace(missionSubIdOption)
                    ? evaluated.Where(c => IsChainPointToPointEligible(c.Mission)).ToList()
                    : evaluated;
                if (redirectPool.Count == 0)
                {
                    throw new InvalidOperationException(
                        $"Cadeia: nenhuma missão ponto a ponto (sem multipernas nem instrução) no quadro de {originAirport.ICAO} depois de {MaxBoardGenerationAttempts} tentativas; use --mission.");
                }

                var redirectOrdered = redirectPool
                    .OrderByDescending(c => IsCleanPointToPoint(c.Mission) && c.Fits)
                    .ThenByDescending(c => IsChainPointToPointEligible(c.Mission) && c.Fits)
                    .ThenByDescending(c => IsChainPointToPointEligible(c.Mission))
                    .ThenByDescending(c =>
                    {
                        var def = MissionCatalog.Shared.Get(c.Mission.SubId);
                        return !MultiLegContract.IsMultiLeg(def?.Generator) &&
                               !string.Equals(c.Mission.OriginICAO, c.Mission.DestinationICAO, StringComparison.OrdinalIgnoreCase) &&
                               c.Fits;
                    })
                    .ThenByDescending(c =>
                        string.IsNullOrWhiteSpace(c.Mission.OverflyWaypoints) &&
                        c.Mission.RequiredTouchAndGoes == 0 &&
                        string.IsNullOrWhiteSpace(c.Mission.ContractData))
                    .ThenByDescending(c => c.Mission.IsAccepted && c.Mission.PilotId == pilot.Id)
                    .ThenByDescending(c => c.Mission.RewardMoney)
                    .ToList();

                var chosenRedirect = redirectOrdered[0];
                bool shouldRedirect = string.IsNullOrWhiteSpace(missionSubIdOption) ||
                                      string.Equals(chosenRedirect.Mission.DestinationICAO, expectedDestIcao, StringComparison.OrdinalIgnoreCase) == false;
                return (chosenRedirect.Mission, chosenRedirect.Fits, chosenRedirect.Reason, shouldRedirect);
            }

            var ordered = evaluated
                .OrderByDescending(c => c.MatchesDest)
                .ThenByDescending(c => c.Fits)
                .ThenByDescending(c =>
                    string.Equals(c.Mission.OriginICAO, c.Mission.DestinationICAO, StringComparison.OrdinalIgnoreCase) &&
                    (c.Mission.SubId?.StartsWith("instrucao", StringComparison.OrdinalIgnoreCase) ?? false))
                .ThenByDescending(c => c.Mission.IsAccepted && c.Mission.PilotId == pilot.Id)
                .ThenByDescending(c => c.Mission.RewardMoney)
                .ToList();

            var chosen = ordered[0];
            if (!chosen.MatchesDest)
            {
                adjustments.Add($"AVISO: missão escolhida tem destino {chosen.Mission.DestinationICAO}, diferente do pouso esperado {expectedDestIcao}");
            }
            if (!chosen.Fits)
            {
                adjustments.Add($"AVISO: missão escolhida não cabe na trajetória ({chosen.Reason})");
            }

            return (chosen.Mission, chosen.Fits, chosen.Reason, false);
        }

        public static string NormalizeMissionPick(string? missionPickOption)
        {
            if (string.IsNullOrWhiteSpace(missionPickOption))
            {
                return "melhor";
            }

            string normalized = missionPickOption.Trim().ToLowerInvariant();
            if (normalized is "melhor" or "aleatoria")
            {
                return normalized;
            }

            throw new ArgumentException($"Valor inválido para --mission-pick: '{missionPickOption}'. Use 'melhor' ou 'aleatoria'.");
        }

        private static async Task<(Mission Mission, bool Fits, string Reason, bool RedirectToDest)> ResolveRandomMissionAsync(
            AppDbContext ctx,
            WorkDbContextFactory factory,
            Pilot pilot,
            Airport originAirport,
            string expectedDestIcao,
            string? missionSubIdOption,
            int seed,
            bool isChain,
            IReadOnlyList<(DateTime Utc, SimTelemetry Tel)> track,
            List<string> adjustments)
        {
            var candidates = await LoadMissionCandidatesAsync(ctx, pilot, originAirport.ICAO, missionSubIdOption);

            if (candidates.Count == 0 && string.IsNullOrWhiteSpace(missionSubIdOption))
            {
                for (int attempt = 1; attempt <= MaxBoardGenerationAttempts; attempt++)
                {
                    await RegenerateOriginBoardAsync(factory, pilot, originAirport.ICAO, seed + attempt);
                    candidates = await LoadMissionCandidatesAsync(ctx, pilot, originAirport.ICAO, missionSubIdOption);
                    adjustments.Add($"Tentativa {attempt}/{MaxBoardGenerationAttempts} de gerar quadro em {originAirport.ICAO} (seed {seed + attempt}): {candidates.Count} candidata(s)");
                    if (candidates.Count > 0)
                    {
                        break;
                    }
                }
            }

            if (candidates.Count == 0)
            {
                string filterMsg = string.IsNullOrWhiteSpace(missionSubIdOption) ? "" : $" com SubId '{missionSubIdOption}'";
                throw new InvalidOperationException(
                    $"Nenhuma missão disponível em {originAirport.ICAO}{filterMsg} compatível com a fase {pilot.CareerPhase}.");
            }

            var pool = candidates;
            if (isChain && string.IsNullOrWhiteSpace(missionSubIdOption))
            {
                var cleanPool = candidates.Where(IsCleanPointToPoint).ToList();
                if (cleanPool.Count > 0)
                {
                    pool = cleanPool;
                }
                else
                {
                    var eligiblePool = candidates.Where(IsChainPointToPointEligible).ToList();
                    if (eligiblePool.Count == 0)
                    {
                        throw new InvalidOperationException(
                            $"Cadeia: nenhuma missão ponto a ponto (sem multipernas nem instrução) no quadro de {originAirport.ICAO}; use --mission.");
                    }
                    pool = eligiblePool;
                }
            }

            var ordered = pool
                .OrderBy(m => m.SubId ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(m => m.DestinationICAO ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(m => m.Title ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(m => m.RewardMoney)
                .ThenBy(m => m.PayloadLbs)
                .ThenBy(m => m.DistanceNM)
                .ThenBy(m => m.Id)
                .ToList();

            var rng = new SystemRandomSource(seed ^ 0x4D495353);
            int idx = Math.Min(ordered.Count - 1, (int)(rng.NextDouble() * ordered.Count));
            var chosen = ordered[idx];

            bool matchesDest = string.Equals(chosen.DestinationICAO, expectedDestIcao, StringComparison.OrdinalIgnoreCase);
            var (fits, reason) = MissionTrackFit.Evaluate(ctx, chosen, track);

            adjustments.Add($"missão sorteada: [{(string.IsNullOrWhiteSpace(chosen.SubId) ? "-" : chosen.SubId)}] {chosen.Title} ({chosen.OriginICAO} → {chosen.DestinationICAO})");
            if (isChain)
            {
                return (chosen, fits, reason, !matchesDest);
            }

            if (!matchesDest)
            {
                adjustments.Add($"AVISO: missão escolhida tem destino {chosen.DestinationICAO}, diferente do pouso esperado {expectedDestIcao}");
            }
            if (!fits)
            {
                adjustments.Add($"AVISO: missão escolhida não cabe na trajetória ({reason})");
            }

            return (chosen, fits, reason, false);
        }

        private static async Task RegenerateOriginBoardAsync(
            WorkDbContextFactory factory,
            Pilot pilot,
            string originIcao,
            int generationSeed)
        {
            await using var genCtx = await factory.CreateDbContextAsync();
            var openAtOrigin = await genCtx.Missions
                .Where(m => m.OriginICAO == originIcao && !m.IsAccepted)
                .ToListAsync();
            if (openAtOrigin.Count > 0)
            {
                genCtx.Missions.RemoveRange(openAtOrigin);
                await genCtx.SaveChangesAsync();
            }

            var genOrigin = await genCtx.Airports.AsNoTracking().FirstAsync(a => a.ICAO == originIcao);
            var generator = new MissionGenerator(genCtx, null, new SystemRandomSource(generationSeed));
            await generator.GenerateMissionsAsync(genOrigin, pilot.CareerClockUtc);
        }

        private static List<EvaluatedMission> EvaluateCandidates(
            AppDbContext ctx,
            List<Mission> candidates,
            string expectedDestIcao,
            IReadOnlyList<(DateTime Utc, SimTelemetry Tel)> track)
        {
            var list = new List<EvaluatedMission>(candidates.Count);
            foreach (var m in candidates)
            {
                bool matchesDest = string.Equals(m.DestinationICAO, expectedDestIcao, StringComparison.OrdinalIgnoreCase);
                var (fits, reason) = MissionTrackFit.Evaluate(ctx, m, track);
                list.Add(new EvaluatedMission(m, matchesDest, fits, reason));
            }
            return list;
        }

        private static async Task<List<Mission>> LoadMissionCandidatesAsync(
            AppDbContext ctx,
            Pilot pilot,
            string originIcao,
            string? missionSubIdOption)
        {
            var query = ctx.Missions
                .AsNoTracking()
                .Where(m => m.OriginICAO == originIcao &&
                            (!m.IsAccepted || m.PilotId == pilot.Id) &&
                            m.RequiredPhase <= pilot.CareerPhase);

            if (!string.IsNullOrWhiteSpace(missionSubIdOption))
            {
                string subId = missionSubIdOption.Trim();
                query = query.Where(m => m.SubId != null && m.SubId.ToLower() == subId.ToLower());
            }

            return await query.ToListAsync();
        }

        private static string NullOrEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? "(vazio)" : value;
    }
}
