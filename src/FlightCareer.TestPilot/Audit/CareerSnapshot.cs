using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Parts;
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
        bool IsBroken,
        double? KnownHealth = null);

    public sealed record ComponentSnapshot(
        Guid Id,
        ComponentKind Kind,
        double Health,
        double HoursSinceOverhaul,
        int CyclesSinceOverhaul);

    public sealed record AircraftConditionSnapshot(
        double Engine,
        double Tires,
        double Airframe,
        double Avionics,
        double Magnetos,
        double Oil);

    public sealed record MaintenanceCostSnapshot(
        double PartsTotal,
        int PartItems,
        double ComponentsTotal,
        IReadOnlyList<string> Invalid);

    /// <summary>
    /// Foto pontual do estado da carreira na cópia do banco de trabalho (contexto curto, sem rastreamento).
    /// </summary>
    public sealed class CareerSnapshot
    {
        public double Balance { get; init; }
        public int ExperiencePoints { get; init; }
        public double TotalHours { get; init; }
        public string PilotAirportIcao { get; init; } = string.Empty;
        public DateTime CareerClockUtc { get; init; }

        public double AirframeHours { get; init; }
        public int LandingsCount { get; init; }
        public double FuelAmount { get; init; }
        public string AircraftLocationIcao { get; init; } = string.Empty;
        public bool IsInterdicted { get; init; }
        public AircraftConditionSnapshot Conditions { get; init; } = new(100.0, 100.0, 100.0, 100.0, 100.0, 100.0);

        public IReadOnlyDictionary<Guid, PartSnapshot> Parts { get; init; } = new Dictionary<Guid, PartSnapshot>();
        public IReadOnlyList<ComponentSnapshot> Components { get; init; } = Array.Empty<ComponentSnapshot>();
        public IReadOnlySet<Guid> TransactionIds { get; init; } = new HashSet<Guid>();
        public IReadOnlySet<Guid> FlightIds { get; init; } = new HashSet<Guid>();
        public IReadOnlyList<FinancialTransaction> Transactions { get; init; } = Array.Empty<FinancialTransaction>();
        public IReadOnlyList<Flight> Flights { get; init; } = Array.Empty<Flight>();

        public bool MissionExists { get; init; }
        public bool MissionIsAccepted { get; init; }
        public Guid? MissionPilotId { get; init; }
        public int MissionCompletedStops { get; init; }
        public int MissionPaymentsInDb { get; init; }
        public IReadOnlyDictionary<string, int> PaymentCountsForNewMissionTx { get; init; } =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public MaintenanceCostSnapshot? MaintenanceCost { get; init; }

        public static async Task<CareerSnapshot> TakeAsync(
            IDbContextFactory<AppDbContext> factory,
            Guid pilotId,
            Guid aircraftId,
            Guid missionId,
            IReadOnlySet<Guid>? previousTransactionIds = null,
            IReadOnlySet<Guid>? previousFlightIds = null,
            PartCatalog? partCatalog = null,
            ComponentCatalog? componentCatalog = null,
            AircraftLimitResolver? limitResolver = null)
        {
            ArgumentNullException.ThrowIfNull(factory);

            await using var ctx = await factory.CreateDbContextAsync();

            var pilot = await ctx.Pilots
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == pilotId)
                ?? throw new InvalidOperationException($"Piloto {pilotId} não encontrado no snapshot.");

            var aircraft = await ctx.PilotAircrafts
                .AsNoTracking()
                .Include(a => a.AircraftType)
                .FirstOrDefaultAsync(a => a.Id == aircraftId)
                ?? throw new InvalidOperationException($"Aeronave {aircraftId} não encontrada no snapshot.");

            var partEntities = await ctx.AircraftParts
                .AsNoTracking()
                .Where(p => p.PilotAircraftId == aircraftId)
                .ToListAsync();

            var parts = partEntities.ToDictionary(
                p => p.Id,
                p => new PartSnapshot(
                    p.PartId,
                    p.EngineIndex,
                    p.Health,
                    p.HoursSinceReplacement,
                    p.CyclesSinceReplacement,
                    p.IsBroken,
                    p.KnownHealth));

            var componentEntities = await ctx.AircraftComponents
                .AsNoTracking()
                .Where(c => c.PilotAircraftId == aircraftId)
                .ToListAsync();

            var components = componentEntities
                .Select(c => new ComponentSnapshot(
                    c.Id,
                    c.Kind,
                    c.Health,
                    c.HoursSinceOverhaul,
                    c.CyclesSinceOverhaul))
                .ToList();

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

            string missionIdStr = missionId.ToString();
            int missionPaymentsInDb = await ctx.FinancialTransactions
                .AsNoTracking()
                .CountAsync(t => t.Type == TransactionType.Income
                                 && t.Category == "Missão"
                                 && t.RelatedMissionId == missionIdStr);

            var paymentCountsForNewMissionTx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var newMissionIds = newTransactions
                .Where(t => t.Type == TransactionType.Income
                            && string.Equals(t.Category, "Missão", StringComparison.Ordinal)
                            && !string.IsNullOrWhiteSpace(t.RelatedMissionId))
                .Select(t => t.RelatedMissionId!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (newMissionIds.Count > 0)
            {
                var groupedCounts = await ctx.FinancialTransactions
                    .AsNoTracking()
                    .Where(t => t.Type == TransactionType.Income
                                && t.Category == "Missão"
                                && t.RelatedMissionId != null
                                && newMissionIds.Contains(t.RelatedMissionId))
                    .GroupBy(t => t.RelatedMissionId!)
                    .Select(g => new { MissionId = g.Key, Count = g.Count() })
                    .ToListAsync();

                foreach (var entry in groupedCounts)
                {
                    paymentCountsForNewMissionTx[entry.MissionId] = entry.Count;
                }
            }

            MaintenanceCostSnapshot? maintenanceCost = (partCatalog != null && componentCatalog != null)
                ? ComputeMaintenanceCost(aircraft, partEntities, componentEntities, pilot.CareerClockUtc, partCatalog, componentCatalog, limitResolver)
                : null;

            return new CareerSnapshot
            {
                Balance = pilot.Balance,
                ExperiencePoints = pilot.ExperiencePoints,
                TotalHours = pilot.TotalHours,
                PilotAirportIcao = pilot.CurrentAirportICAO ?? string.Empty,
                CareerClockUtc = pilot.CareerClockUtc,
                AirframeHours = aircraft.CurrentAirframeHours,
                LandingsCount = aircraft.LandingsCount,
                FuelAmount = aircraft.FuelAmount,
                AircraftLocationIcao = aircraft.CurrentLocationICAO ?? string.Empty,
                IsInterdicted = aircraft.IsInterdicted,
                Conditions = new AircraftConditionSnapshot(
                    aircraft.EngineCondition,
                    aircraft.TiresCondition,
                    aircraft.AirframeCondition,
                    aircraft.AvionicsCondition,
                    aircraft.MagnetosCondition,
                    aircraft.OilCondition),
                Parts = parts,
                Components = components,
                TransactionIds = txIds,
                FlightIds = flightIds,
                Transactions = newTransactions,
                Flights = newFlights,
                MissionExists = mission != null,
                MissionIsAccepted = mission?.IsAccepted ?? false,
                MissionPilotId = mission?.PilotId,
                MissionCompletedStops = MissionProgressCodec.Deserialize(mission?.ProgressData)?.CompletedStops ?? 0,
                MissionPaymentsInDb = missionPaymentsInDb,
                PaymentCountsForNewMissionTx = paymentCountsForNewMissionTx,
                MaintenanceCost = maintenanceCost
            };
        }

        private static MaintenanceCostSnapshot ComputeMaintenanceCost(
            PilotAircraft aircraft,
            IReadOnlyList<AircraftPart> partEntities,
            IReadOnlyList<AircraftComponent> componentEntities,
            DateTime careerNow,
            PartCatalog partCatalog,
            ComponentCatalog componentCatalog,
            AircraftLimitResolver? limitResolver)
        {
            var invalid = new List<string>();
            double partsTotal = 0.0;
            int partItems = 0;
            double componentsTotal = 0.0;

            try
            {
                string classKey = ResolveClassKey(aircraft, componentCatalog, limitResolver);
                var plan = PartReplacementPlanner.Plan(
                    partEntities,
                    partCatalog,
                    classKey,
                    careerNow,
                    bands: componentCatalog.PartBands);

                partsTotal = plan.TotalCost;
                partItems = plan.Items.Count;

                foreach (var item in plan.Items)
                {
                    if (!IsFiniteNonNegative(item.PartPrice) || !IsFiniteNonNegative(item.LaborCost))
                    {
                        invalid.Add($"peça {item.Part.PartId}#{item.Part.EngineIndex}: preço={FormatValue(item.PartPrice)} mão de obra={FormatValue(item.LaborCost)}");
                    }
                }

                if (!IsFiniteNonNegative(plan.TotalCost) || !IsFiniteNonNegative(plan.DowntimeHours))
                {
                    invalid.Add($"plano: total={FormatValue(plan.TotalCost)} parada={FormatValue(plan.DowntimeHours)}");
                }

                double purchasePrice = aircraft.AircraftType?.PurchasePrice ?? 0.0;
                foreach (var comp in componentEntities)
                {
                    var def = componentCatalog.Get(comp.Kind);
                    double cost = ComponentMaintenance.RepairCost(def, comp, purchasePrice);
                    if (!IsFiniteNonNegative(cost))
                    {
                        invalid.Add($"componente {comp.Kind}: custo={FormatValue(cost)}");
                    }
                    else
                    {
                        componentsTotal += cost;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[CareerSnapshot] Falha ao calcular custo de manutenção: {ex}");
                invalid.Add($"exceção: {ex.GetType().Name}: {ex.Message}");
            }

            return new MaintenanceCostSnapshot(partsTotal, partItems, componentsTotal, invalid);
        }

        private static string ResolveClassKey(
            PilotAircraft aircraft,
            ComponentCatalog componentCatalog,
            AircraftLimitResolver? limitResolver)
        {
            var model = aircraft.AircraftType?.Model ?? string.Empty;
            var engineClass = componentCatalog.ResolveEngineClass(aircraft.AircraftType);
            var profile = limitResolver?.FindById(model) ?? limitResolver?.FindProfile(model, model);
            var features = profile?.Features ?? Array.Empty<string>();
            int engineCount = profile?.EngineCount ?? 1;
            double price = aircraft.AircraftType?.PurchasePrice ?? 0.0;
            return AircraftEconomyClass.Resolve(model, engineClass.ToString(), engineCount, features, price);
        }

        private static bool IsFiniteNonNegative(double value) => double.IsFinite(value) && value >= 0.0;

        private static string FormatValue(double value) => value.ToString("G", CultureInfo.InvariantCulture);
    }
}
