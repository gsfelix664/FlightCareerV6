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
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.TestPilot.Engine
{
    public sealed record PreparedFlightContext(
        PreparedFlight Summary,
        Pilot Pilot,
        PilotAircraft Aircraft,
        Mission Mission);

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

                var brokenParts = await ctx.AircraftParts
                    .Where(p => p.PilotAircraftId == aircraft.Id && p.IsBroken)
                    .ToListAsync();
                var groundingParts = PartAirworthiness.GroundingParts(brokenParts, partCatalog);
                foreach (var part in groundingParts)
                {
                    part.IsBroken = false;
                    part.BrokenAtUtc = null;
                    adjustments.Add($"Peça impeditiva destravada na cópia: {part.PartId} (motor {part.EngineIndex}, saúde mantida em {part.Health:F1}%)");
                }

                var (chosenMission, fitsTrack, fitReason) = await ResolveMissionAsync(
                    ctx,
                    factory,
                    pilot,
                    originAirport,
                    expectedDestIcao,
                    options.Mission,
                    options.Seed,
                    track,
                    adjustments);

                var trackedMission = await ctx.Missions.FirstAsync(m => m.Id == chosenMission.Id);
                if (!trackedMission.IsAccepted)
                {
                    ContractLifecycle.CaptureOriginalSnapshot(trackedMission);
                    trackedMission.IsAccepted = true;
                    trackedMission.PilotId = pilot.Id;
                    adjustments.Add($"Missão aceita na cópia: [{trackedMission.SubId ?? "-"}] {trackedMission.Title} ({trackedMission.OriginICAO} → {trackedMission.DestinationICAO})");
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
                missionFitReason);

            return new PreparedFlightContext(summary, loadedPilot, loadedAircraft, loadedMission);
        }

        private static async Task<Pilot> ResolvePilotAsync(AppDbContext ctx, string? pilotOption)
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

        private static async Task<Airport?> FindNearestAirportAsync(
            AppDbContext ctx,
            double lat,
            double lon,
            double maxDistanceNm)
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

        private static async Task<(Mission Mission, bool Fits, string Reason)> ResolveMissionAsync(
            AppDbContext ctx,
            WorkDbContextFactory factory,
            Pilot pilot,
            Airport originAirport,
            string expectedDestIcao,
            string? missionSubIdOption,
            int seed,
            IReadOnlyList<(DateTime Utc, SimTelemetry Tel)> track,
            List<string> adjustments)
        {
            var evaluated = EvaluateCandidates(
                ctx,
                await LoadMissionCandidatesAsync(ctx, pilot, originAirport.ICAO, missionSubIdOption),
                expectedDestIcao,
                track);

            bool hasFittingAtDest = evaluated.Any(c => c.MatchesDest && c.Fits);

            if (!hasFittingAtDest && string.IsNullOrWhiteSpace(missionSubIdOption))
            {
                for (int attempt = 1; attempt <= MaxBoardGenerationAttempts; attempt++)
                {
                    await using (var genCtx = await factory.CreateDbContextAsync())
                    {
                        var openAtOrigin = await genCtx.Missions
                            .Where(m => m.OriginICAO == originAirport.ICAO && !m.IsAccepted)
                            .ToListAsync();
                        if (openAtOrigin.Count > 0)
                        {
                            genCtx.Missions.RemoveRange(openAtOrigin);
                            await genCtx.SaveChangesAsync();
                        }

                        var genOrigin = await genCtx.Airports.AsNoTracking().FirstAsync(a => a.ICAO == originAirport.ICAO);
                        var generator = new MissionGenerator(genCtx, null, new SystemRandomSource(seed + attempt));
                        await generator.GenerateMissionsAsync(genOrigin, pilot.CareerClockUtc);
                    }

                    evaluated = EvaluateCandidates(
                        ctx,
                        await LoadMissionCandidatesAsync(ctx, pilot, originAirport.ICAO, missionSubIdOption),
                        expectedDestIcao,
                        track);

                    int fittingCount = evaluated.Count(c => c.MatchesDest && c.Fits);
                    adjustments.Add($"Tentativa {attempt}/{MaxBoardGenerationAttempts} de gerar quadro em {originAirport.ICAO} (seed {seed + attempt}): {fittingCount} compatível(is) com a trajetória");

                    if (fittingCount > 0)
                    {
                        hasFittingAtDest = true;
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

            return (chosen.Mission, chosen.Fits, chosen.Reason);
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
