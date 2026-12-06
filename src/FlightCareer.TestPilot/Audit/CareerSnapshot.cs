using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.TestPilot.Audit
{
    public sealed record PartSnapshot(
        string PartId,
        int EngineIndex,
        double Health,
        double HoursSinceReplacement,
        int CyclesSinceReplacement,
        bool IsBroken);

    /// <summary>
    /// Foto pontual do estado da carreira na cópia do banco de trabalho (contexto curto, sem rastreamento).
    /// </summary>
    public sealed class CareerSnapshot
    {
        public double Balance { get; init; }
        public int ExperiencePoints { get; init; }
        public double TotalHours { get; init; }
        public string PilotAirportIcao { get; init; } = string.Empty;

        public double AirframeHours { get; init; }
        public int LandingsCount { get; init; }
        public double FuelAmount { get; init; }
        public string AircraftLocationIcao { get; init; } = string.Empty;
        public bool IsInterdicted { get; init; }

        public IReadOnlyDictionary<Guid, PartSnapshot> Parts { get; init; } = new Dictionary<Guid, PartSnapshot>();
        public IReadOnlySet<Guid> TransactionIds { get; init; } = new HashSet<Guid>();
        public IReadOnlySet<Guid> FlightIds { get; init; } = new HashSet<Guid>();
        public IReadOnlyList<FinancialTransaction> Transactions { get; init; } = Array.Empty<FinancialTransaction>();
        public IReadOnlyList<Flight> Flights { get; init; } = Array.Empty<Flight>();

        public bool MissionExists { get; init; }
        public bool MissionIsAccepted { get; init; }
        public Guid? MissionPilotId { get; init; }

        public static async Task<CareerSnapshot> TakeAsync(
            IDbContextFactory<AppDbContext> factory,
            Guid pilotId,
            Guid aircraftId,
            Guid missionId,
            IReadOnlySet<Guid>? previousTransactionIds = null,
            IReadOnlySet<Guid>? previousFlightIds = null)
        {
            ArgumentNullException.ThrowIfNull(factory);

            await using var ctx = await factory.CreateDbContextAsync();

            var pilot = await ctx.Pilots
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == pilotId)
                ?? throw new InvalidOperationException($"Piloto {pilotId} não encontrado no snapshot.");

            var aircraft = await ctx.PilotAircrafts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == aircraftId)
                ?? throw new InvalidOperationException($"Aeronave {aircraftId} não encontrada no snapshot.");

            var parts = await ctx.AircraftParts
                .AsNoTracking()
                .Where(p => p.PilotAircraftId == aircraftId)
                .ToDictionaryAsync(
                    p => p.Id,
                    p => new PartSnapshot(
                        p.PartId,
                        p.EngineIndex,
                        p.Health,
                        p.HoursSinceReplacement,
                        p.CyclesSinceReplacement,
                        p.IsBroken));

            var mission = await ctx.Missions
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == missionId);

            var txIds = (await ctx.FinancialTransactions
                .AsNoTracking()
                .Where(t => t.PilotId == pilotId)
                .Select(t => t.Id)
                .ToListAsync())
                .ToHashSet();

            var flightIds = (await ctx.Flights
                .AsNoTracking()
                .Where(fl => fl.PilotId == pilotId)
                .Select(fl => fl.Id)
                .ToListAsync())
                .ToHashSet();

            IReadOnlyList<FinancialTransaction> newTransactions = Array.Empty<FinancialTransaction>();
            if (previousTransactionIds != null)
            {
                var newTxIds = txIds.Except(previousTransactionIds).ToList();
                if (newTxIds.Count > 0)
                {
                    newTransactions = await ctx.FinancialTransactions
                        .AsNoTracking()
                        .Where(t => newTxIds.Contains(t.Id))
                        .OrderBy(t => t.Date)
                        .ToListAsync();
                }
            }

            IReadOnlyList<Flight> newFlights = Array.Empty<Flight>();
            if (previousFlightIds != null)
            {
                var newFlIds = flightIds.Except(previousFlightIds).ToList();
                if (newFlIds.Count > 0)
                {
                    newFlights = await ctx.Flights
                        .AsNoTracking()
                        .Where(fl => newFlIds.Contains(fl.Id))
                        .OrderBy(fl => fl.Date)
                        .ToListAsync();
                }
            }

            return new CareerSnapshot
            {
                Balance = pilot.Balance,
                ExperiencePoints = pilot.ExperiencePoints,
                TotalHours = pilot.TotalHours,
                PilotAirportIcao = pilot.CurrentAirportICAO ?? string.Empty,
                AirframeHours = aircraft.CurrentAirframeHours,
                LandingsCount = aircraft.LandingsCount,
                FuelAmount = aircraft.FuelAmount,
                AircraftLocationIcao = aircraft.CurrentLocationICAO ?? string.Empty,
                IsInterdicted = aircraft.IsInterdicted,
                Parts = parts,
                TransactionIds = txIds,
                FlightIds = flightIds,
                Transactions = newTransactions,
                Flights = newFlights,
                MissionExists = mission != null,
                MissionIsAccepted = mission?.IsAccepted ?? false,
                MissionPilotId = mission?.PilotId
            };
        }
    }
}
