using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.Infrastructure.Services
{
    /// <summary>
    /// Repara contratos fechados (<c>vfr_triangle</c> e <c>round_trip</c>) devolvidos ao quadro
    /// que tiveram <see cref="Mission.OriginICAO"/> e <see cref="Mission.DistanceNM"/> reescritos
    /// pelo movimento da aeronave antes da proteção em <c>FlightMonitor</c>.
    /// </summary>
    public class MissionOriginRepair
    {
        private readonly IDbContextFactory<AppDbContext>? _contextFactory;
        private readonly AppDbContext? _context;

        public MissionOriginRepair(IDbContextFactory<AppDbContext> contextFactory)
        {
            _contextFactory = contextFactory;
        }

        public MissionOriginRepair(AppDbContext context)
        {
            _context = context;
        }

        /// <summary>
        /// Corrige missões não aceitas sem progresso dos geradores <c>vfr_triangle</c> e <c>round_trip</c>
        /// cujo <see cref="Mission.OriginICAO"/> difere de <see cref="Mission.DestinationICAO"/>.
        /// Idempotente: retorna a quantidade de contratos reparados.
        /// </summary>
        public async Task<int> RepairAsync(CancellationToken ct = default)
        {
            if (_contextFactory != null)
            {
                await using var db = await _contextFactory.CreateDbContextAsync(ct);
                return await RepairInternalAsync(db, ct);
            }

            if (_context != null)
            {
                return await RepairInternalAsync(_context, ct);
            }

            throw new InvalidOperationException("Nenhum DbContext ou IDbContextFactory fornecido para o MissionOriginRepair.");
        }

        private static async Task<int> RepairInternalAsync(AppDbContext db, CancellationToken ct)
        {
            var rawCandidates = await db.Missions
                .Where(m => !m.IsAccepted
                    && (m.ProgressData == null || m.ProgressData == "")
                    && m.ContractData != null
                    && m.ContractData != "")
                .ToListAsync(ct);

            var candidates = new List<(Mission Mission, MultiStopContractData Contract)>();
            foreach (var mission in rawCandidates)
            {
                if (!string.IsNullOrWhiteSpace(mission.ProgressData)) continue;
                if (string.IsNullOrWhiteSpace(mission.DestinationICAO)) continue;
                if (string.Equals(mission.OriginICAO?.Trim(), mission.DestinationICAO.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string? generator = MissionCatalog.Shared.Get(mission.SubId)?.Generator;
                if (!IsClosedLoopRepairTarget(generator)) continue;

                var contract = MultiLegContract.ParseContract(mission.ContractData);
                if (contract == null || contract.Stops == null || contract.Stops.Count == 0) continue;

                candidates.Add((mission, contract));
            }

            if (candidates.Count == 0)
            {
                return 0;
            }

            var destIcaos = candidates
                .Select(c => c.Mission.DestinationICAO.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var airports = await db.Airports
                .AsNoTracking()
                .Where(a => destIcaos.Contains(a.ICAO))
                .ToListAsync(ct);

            var airportByIcao = new Dictionary<string, Airport>(StringComparer.OrdinalIgnoreCase);
            foreach (var airport in airports)
            {
                airportByIcao.TryAdd(airport.ICAO, airport);
            }

            int repaired = 0;
            foreach (var (mission, contract) in candidates)
            {
                if (!airportByIcao.TryGetValue(mission.DestinationICAO.Trim(), out var destAirport))
                {
                    Debug.WriteLine($"[Missoes] Aeródromo destino não encontrado para reparo de origem ({mission.Id}): {mission.DestinationICAO}");
                    continue;
                }

                mission.OriginICAO = destAirport.ICAO;
                double routeDistance = MultiLegContract.RouteDistanceNm(
                    destAirport.Latitude,
                    destAirport.Longitude,
                    contract.Stops,
                    destAirport.Latitude,
                    destAirport.Longitude);
                mission.DistanceNM = Math.Round(routeDistance, 0);
                repaired++;
            }

            if (repaired > 0)
            {
                await db.SaveChangesAsync(ct);
            }

            return repaired;
        }

        private static bool IsClosedLoopRepairTarget(string? generator) =>
            string.Equals(generator, "vfr_triangle", StringComparison.OrdinalIgnoreCase)
            || string.Equals(generator, "round_trip", StringComparison.OrdinalIgnoreCase);
    }
}
