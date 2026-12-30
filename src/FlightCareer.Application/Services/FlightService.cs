using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Repositories;
using FlightCareer.Domain.Services;
using FlightCareer.Domain.Utils;
using FlightCareer.Domain.Xp;
using FlightCareer.Application.DTOs;
using FlightCareer.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace FlightCareer.Application.Services
{
    public class FlightService
    {
        public const double OffFieldXpFactor = 0.5;

        private readonly IAppDbContext _context;
        private readonly IPilotRepository _pilotRepository;
        private readonly IMissionGenerator _missionGenerator;

        // B-47: datas do logbook, das transações e do retorno de contratos vêm do relógio do voo
        // (o do sistema no app; o virtual no piloto de teste), nunca direto de DateTime.Now.
        private readonly IClock _clock;

        // B-13: voos já finalizados (piloto, aeronave, início). Uma 2ª chamada da finalização do mesmo voo
        // não pode pagar o contrato, gravar outro voo nem somar horas de novo. O serviço é singleton.
        private readonly object _finishLock = new();
        private readonly HashSet<(Guid PilotId, Guid AircraftId, DateTime StartTime)> _finishedFlights = new();

        public FlightService(IAppDbContext context, IPilotRepository pilotRepository, IMissionGenerator missionGenerator, IClock? clock = null)
        {
            _clock = clock ?? SystemClock.Instance;
            _context = context;
            _pilotRepository = pilotRepository;
            _missionGenerator = missionGenerator;
        }

        public virtual async Task<FlightOutcome> ProcessFlightFinishAsync(
            Guid pilotId,
            Guid aircraftId,
            string originIcao,
            string destinationIcao,
            DateTime startTime,
            double initialFuel,
            double finalFuel,
            double distanceNM,
            List<Mission> activeMissions,
            FlightQualityService qualityService,
            double engineCondition = 100.0,
            double tiresCondition = 100.0,
            double airframeCondition = 100.0,
            double avionicsCondition = 100.0,
            int landingsCount = 0,
            bool isOffFieldLanding = false,
            double nearestDistance = 0.0,
            double flightDurationMinutes = 0.0,
            double? magnetosCondition = null,
            double? oilCondition = null,
            double? realFuelUsed = null,
            bool isFlightInvalidated = false,
            string? invalidationReason = null,
            bool autoStartUsed = false,
            XpFlightInputs? xpInputs = null,
            IReadOnlySet<string>? visitedWaypoints = null,
            int touchAndGoCount = 0,
            int surveyLegsCompleted = 0,
            bool skydiveDropCompleted = false,
            bool skydiveThermalShock = false,
            double skydiveMaxCoolingRate = 0.0,
            MissionTrackerResults? trackers = null,
            bool terrainDamageApplied = false,
            double? finalFuelGal = null)
        {
            int durationMinutes = flightDurationMinutes > 0
                ? Math.Max(1, (int)Math.Round(flightDurationMinutes))
                : Math.Max(1, (int)(_clock.Now - startTime).TotalMinutes);

            double fuelDifference = Math.Max(0, initialFuel - finalFuel);
            double resolvedFuelUsed = (realFuelUsed.HasValue && realFuelUsed.Value >= 0)
                ? realFuelUsed.Value
                : fuelDifference;

            // Conferência: diferença > 10% entre consumo real e (inicial - final)
            if (realFuelUsed.HasValue && resolvedFuelUsed > 0.05)
            {
                double discrepancy = Math.Abs(resolvedFuelUsed - fuelDifference);
                if (discrepancy / resolvedFuelUsed > 0.10)
                {
                    System.Diagnostics.Debug.WriteLine($"[Combustível Blackbox] Divergência > 10% entre consumo real ({resolvedFuelUsed:F2} gal) e inicial-final ({fuelDifference:F2} gal).");
                }
            }

            var outcome = new FlightOutcome
            {
                Origin = originIcao,
                Destination = destinationIcao,
                DistanceNM = distanceNM,
                FlightTimeMinutes = durationMinutes,
                FuelUsed = Math.Round(resolvedFuelUsed, 2)
            };

            if (distanceNM < 0.01) 
            {
                outcome.Success = false;
                outcome.Message = "Voo muito curto para registro.";
                return outcome;
            }

            var finishKey = (pilotId, aircraftId, startTime);
            lock (_finishLock)
            {
                if (!_finishedFlights.Add(finishKey))
                {
                    Debug.WriteLine($"[FlightService] B-13: 2ª finalização do voo iniciado em {startTime:O} ignorada.");
                    outcome.Success = false;
                    outcome.Message = "Este voo já foi finalizado; a nova finalização foi ignorada.";
                    return outcome;
                }
            }
            // Só libera a chave se nada foi gravado: falha antes do SaveChanges pode ser repetida.
            bool committed = false;

            try
            {
                // Serviço singleton com contexto de longa duração: sem isto, o piloto e a aeronave viriam do
                // cache do voo anterior e sobrescreveriam reparos, inspeções, abastecimentos e gastos feitos depois.
                _context.ChangeTracker.Clear();
                var pilot = await _context.Pilots
                    .Include(p => p.Hangar).ThenInclude(a => a.AircraftType)
                    .FirstOrDefaultAsync(p => p.Id == pilotId);
                
                if (pilot == null) throw new Exception("Piloto não encontrado.");

                var aircraft = pilot.Hangar.FirstOrDefault(a => a.Id == aircraftId);
                if (aircraft == null) throw new Exception("Aeronave não encontrada.");

                double preFlightHullValue = InsuredHull.CurrentValue(aircraft);

                var destAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == destinationIcao);
                int airportTier = destAirport?.Tier ?? 1;

                // 1. Atualizar Aeronave e Persistência de Danos / Condições
                aircraft.FuelAmount = finalFuel;
                aircraft.CurrentLocationICAO = destinationIcao;
                // B-25: tempo exato (o mesmo das peças); FlightTimeMinutes, inteiro, fica só para exibição
                double hours = (flightDurationMinutes > 0 ? Math.Max(1.0, flightDurationMinutes) : durationMinutes) / 60.0;
                aircraft.CurrentAirframeHours += hours;

                aircraft.EngineCondition = engineCondition;
                aircraft.TiresCondition = tiresCondition;
                aircraft.AirframeCondition = airframeCondition;
                aircraft.AvionicsCondition = avionicsCondition;
                aircraft.LandingsCount = landingsCount;

                if (magnetosCondition.HasValue)
                {
                    aircraft.MagnetosCondition = magnetosCondition.Value;
                }
                if (oilCondition.HasValue)
                {
                    aircraft.OilCondition = oilCondition.Value;
                }

                // Consumo de TBO e Inspeções Regulatórias
                aircraft.EngineTboRemainingHours = Math.Max(0, aircraft.EngineTboRemainingHours - hours);
                aircraft.HoursUntilNext50hInspection = Math.Max(0, aircraft.HoursUntilNext50hInspection - hours);
                aircraft.HoursUntilNext100hInspection = Math.Max(0, aircraft.HoursUntilNext100hInspection - hours);
                aircraft.HoursUntilNext500hInspection = Math.Max(0, aircraft.HoursUntilNext500hInspection - hours);

                if (aircraft.HoursUntilNext100hInspection <= 0)
                {
                    aircraft.IsInterdicted = true;
                    aircraft.InterdictionReason = "Inspeção Anual Vencida";
                }
                
                // 2. Atualizar Piloto
                pilot.CurrentAirportICAO = destinationIcao;
                
                double qualityScore = qualityService.GetQualityScore();
                double qualityMultiplier = qualityScore / 100.0;
                bool isHardLanding = qualityService.TouchdownFPM > 500;
                bool isCrash = qualityService.TouchdownFPM >= 900;

                if (isCrash)
                {
                    // CASO DE CRASH NO POUSO (Impacto violento >= 900 FPM com colapso de trem/célula)
                    aircraft.LossHullValue ??= preFlightHullValue;
                    aircraft.LossPriorAccidents ??= await CountRecentLossesAsync(pilot.Id);
                    aircraft.EngineCondition = 0;
                    aircraft.TiresCondition = 0;
                    aircraft.AirframeCondition = 0;
                    aircraft.AvionicsCondition = 0;
                    aircraft.MagnetosCondition = 0;
                    aircraft.OilCondition = 0;
                    aircraft.IsInterdicted = true;
                    aircraft.InterdictionReason = "Aeronave destruída em acidente com colapso estrutural";

                    _context.Flights.Add(new Flight
                    {
                        Id = Guid.NewGuid(),
                        PilotId = pilot.Id,
                        OriginICAO = originIcao,
                        DestinationICAO = destinationIcao,
                        DurationHours = hours,
                        DistanceNM = distanceNM,
                        Date = _clock.Now,
                        Revenue = 0,
                        XP = 0,
                        IsTotalLoss = true,
                        AircraftModel = aircraft.AircraftType?.Model ?? string.Empty
                    });

                    var activeListings = await _context.MarketListings
                        .Where(l => l.PlayerAircraftId == aircraftId && !l.IsSold)
                        .ToListAsync();
                    if (activeListings.Count > 0)
                    {
                        _context.MarketListings.RemoveRange(activeListings);
                    }

                    foreach (var mission in activeMissions)
                    {
                        if (mission.DestinationICAO.ToUpper() == destinationIcao.ToUpper())
                        {
                            var dbMission = await _context.Missions.FindAsync(mission.Id);
                            if (dbMission != null) _context.Missions.Remove(dbMission);
                        }
                    }

                    // Avança relógio de carreira (duração voada + solo)
                    pilot.CareerClockUtc = CareerClock.AdvanceFlight(pilot.CareerClockUtc, hours);
                    await _context.SaveChangesAsync();
                    committed = true;

                    outcome.Success = false;
                    outcome.Message = $"CRASH NO POUSO ({qualityService.TouchdownFPM:F0} FPM)! Aeronave destruída e carga perdida.";
                    return outcome;
                }

                // CASO DE POUSO FORÇADO FORA DE PISTA (EMERGÊNCIA)
                if (isOffFieldLanding && !terrainDamageApplied)
                {
                    // Dano Adicional de Terreno Despreparado
                    aircraft.TiresCondition = Math.Max(0, aircraft.TiresCondition - 35.0);
                    aircraft.AirframeCondition = Math.Max(0, aircraft.AirframeCondition - 20.0);
                }

                double totalRevenue = 0;
                // XP por Esforço × Habilidade + Bônus (XP-NOVO)
                int totalXP = 0;
                XpBreakdown? xpBreakdown = null;

                if (isOffFieldLanding)
                {
                    if (xpInputs != null)
                    {
                        xpBreakdown = XpCalculator.Compute(xpInputs);
                        totalXP = isFlightInvalidated ? 0 : (int)Math.Round(xpBreakdown.Total * OffFieldXpFactor);
                        outcome.XpBreakdownLines = xpBreakdown.Lines;
                    }
                    else
                    {
                        double baseScore = (flightDurationMinutes > 0 ? flightDurationMinutes * 2.0 : outcome.FlightTimeMinutes * 2.0) + (distanceNM * 0.5) + 50.0;
                        double mQuality = Math.Clamp(qualityMultiplier - 0.40, 0.5, 1.15);
                        double mRealism = autoStartUsed ? 0.90 : 1.00;
                        totalXP = isFlightInvalidated ? 0 : (int)Math.Round(baseScore * 1.0 * mRealism * mQuality * OffFieldXpFactor);
                    }
                }
                else if (xpInputs != null)
                {
                    xpBreakdown = XpCalculator.Compute(xpInputs);
                    totalXP = isFlightInvalidated ? 0 : xpBreakdown.Total;
                    outcome.XpBreakdownLines = xpBreakdown.Lines;
                }
                else
                {
                    string? firstFamily = null;
                    if (activeMissions.Count > 0)
                    {
                        var firstMission = activeMissions[0];
                        firstFamily = MissionPayTable.Shared.Resolve(firstMission.SubId)?.Id;
                    }
                    double mType = 1.0;
                    if (activeMissions.Count == 0) mType = 0.80;
                    else if (!string.IsNullOrEmpty(firstFamily))
                    {
                        XpRules.Default.TypeMultipliers.TryGetValue(firstFamily, out mType);
                        if (mType <= 0) mType = 1.0;
                    }

                    double baseScore = (flightDurationMinutes > 0 ? flightDurationMinutes * 2.0 : outcome.FlightTimeMinutes * 2.0) + (distanceNM * 0.5) + 50.0;
                    double mQuality = Math.Clamp(qualityMultiplier, 0.5, 1.15);
                    double mRealism = autoStartUsed ? 0.90 : 1.00;
                    totalXP = isFlightInvalidated ? 0 : (int)Math.Round(baseScore * mType * mRealism * mQuality);
                }

                int missionsDone = 0;
                int missionsRemaining = 0;
                int passengersCompleted = 0;
                var uncompletedMissionReasons = new List<string>();
                var missionWarnings = new List<string>();
                var partialLegMessages = new List<string>();
                DateTime flightEndClockUtc = CareerClock.AdvanceFlight(pilot.CareerClockUtc, hours);

                foreach (var mission in activeMissions)
                {
                    if (isOffFieldLanding)
                    {
                        var dbMission = await _context.Missions.FindAsync(mission.Id);
                        var missionDef = MissionCatalog.Shared.Get(mission.SubId);
                        string missionGen = missionDef?.Generator ?? string.Empty;
                        bool isMultiStop = MultiLegContract.IsMultiLeg(missionGen);

                        bool atDestination = string.Equals(mission.DestinationICAO, destinationIcao, StringComparison.OrdinalIgnoreCase);
                        if (!isFlightInvalidated && atDestination && ContractLifecycle.CanCompleteOffFieldByGround(mission))
                        {
                            double payFactor = AirportFeeCatalog.Default.Recovery.OffFieldDeliveryPayFactor;
                            double missionReward = Math.Round(mission.RewardMoney * payFactor, 2);
                            totalRevenue += missionReward;
                            missionsDone++;
                            passengersCompleted += mission.PassengerCount;

                            if (dbMission != null) _context.Missions.Remove(dbMission);

                            _context.FinancialTransactions.Add(new FinancialTransaction
                            {
                                Id = Guid.NewGuid(),
                                PilotId = pilot.Id,
                                Date = _clock.Now,
                                Type = TransactionType.Income,
                                Category = "Missão",
                                Amount = missionReward,
                                Description = $"Entrega por terra em {destinationIcao} ({mission.Title}) - Pouso fora de pista ({payFactor:P0})",
                                RelatedMissionId = mission.Id.ToString()
                            });
                        }
                        else
                        {
                            if (dbMission != null)
                            {
                                ContractLifecycle.CaptureOriginalSnapshot(dbMission, missionGen);
                                SyncOriginalSnapshot(mission, dbMission);
                            }
                            else
                            {
                                ContractLifecycle.CaptureOriginalSnapshot(mission, missionGen);
                            }

                            // Pouso fora de pista preserva o progresso anterior (nunca conta escala nem pontos deste voo).
                            string? existingProgressJson = dbMission?.ProgressData ?? mission.ProgressData;
                            var previous = MissionProgressCodec.Deserialize(existingProgressJson);
                            var parsedContract = isMultiStop
                                ? MultiLegContract.ParseContract(dbMission?.ContractData ?? mission.ContractData)
                                : null;

                            mission.OriginICAO = destinationIcao;
                            if (dbMission != null)
                            {
                                dbMission.OriginICAO = destinationIcao;
                            }

                            await RecalculateRemainingDistanceAsync(mission, dbMission, destinationIcao, isMultiStop, parsedContract, previous);
                            missionsRemaining++;
                        }

                        continue;
                    }

                    var completion = MissionCompletion.Evaluate(
                        mission, destinationIcao, visitedWaypoints, touchAndGoCount,
                        surveyLegsCompleted, skydiveDropCompleted, skydiveThermalShock, skydiveMaxCoolingRate,
                        trackers: trackers);

                    if (!isFlightInvalidated && completion.IsCompleted)
                    {
                        // PAGAMENTO INTEGRAL (Independente da qualidade, exceto se crashar)
                        double missionReward = mission.RewardMoney;
                        totalRevenue += missionReward;
                        missionsDone++;
                        var completedDef = Domain.Missions.MissionCatalog.Shared.Get(mission.SubId);
                        string completedGen = completedDef?.Generator ?? string.Empty;
                        // Paraquedistas não contam como passageiros no pouso (taxa de embarque) depois do salto
                        if (completedGen != "skydive")
                        {
                            passengersCompleted += mission.PassengerCount;
                        }

                        if (!string.IsNullOrEmpty(completion.Warning))
                        {
                            missionWarnings.Add(completion.Warning);
                        }
                        
                        var dbMission = await _context.Missions.FindAsync(mission.Id);
                        if (dbMission != null) _context.Missions.Remove(dbMission);

                        _context.FinancialTransactions.Add(new FinancialTransaction
                        {
                            Id = Guid.NewGuid(),
                            PilotId = pilot.Id,
                            Date = _clock.Now,
                            Type = TransactionType.Income,
                            Category = "Missão",
                            Amount = missionReward,
                            Description = $"Entrega em {destinationIcao} ({mission.Title}) - Rating: {qualityService.GetRating()}",
                            RelatedMissionId = mission.Id.ToString()
                        });
                    }
                    else
                    {
                        // Só volta ao mercado o contrato que pousou no destino sem cumprir a exigência (pontos de sobrevoo, TGL ou escalas).
                        // Pouso intermediário ou voo invalidado: o contrato continua aceito e acompanha o avião.
                        bool landedAtDestination = string.Equals(mission.DestinationICAO, destinationIcao, StringComparison.OrdinalIgnoreCase);
                        bool returnToMarket = landedAtDestination && !isFlightInvalidated && !completion.IsCompleted;
                        var dbMission = await _context.Missions.FindAsync(mission.Id);
                        string? existingProgressJson = dbMission?.ProgressData ?? mission.ProgressData;

                        var missionDef = MissionCatalog.Shared.Get(mission.SubId);
                        string missionGen = missionDef?.Generator ?? string.Empty;
                        bool isMultiStop = MultiLegContract.IsMultiLeg(missionGen);
                        string originBeforeUpdate = mission.OriginICAO;
                        double distanceBeforeUpdate = dbMission?.DistanceNM ?? mission.DistanceNM;
                        MissionProgress? merged = null;
                        MultiStopContractData? parsedContract = null;

                        if (returnToMarket)
                        {
                            var source = dbMission ?? mission;
                            string originalOrigin = ContractLifecycle.ResolveOriginalOrigin(source, missionGen);
                            double? fallbackDist = await ResolveFallbackDistanceAsync(source, originalOrigin, missionGen);
                            int maxExpHours = missionDef?.MaxExpHours ?? 24;
                            ContractLifecycle.ReturnToBoard(source, _clock.Now, maxExpHours, fallbackDist);
                            if (dbMission != null && !ReferenceEquals(dbMission, mission))
                            {
                                SyncReturnedMissionState(mission, dbMission);
                            }
                        }
                        else
                        {
                            if (dbMission != null)
                            {
                                ContractLifecycle.CaptureOriginalSnapshot(dbMission, missionGen);
                                SyncOriginalSnapshot(mission, dbMission);
                            }
                            else
                            {
                                ContractLifecycle.CaptureOriginalSnapshot(mission, missionGen);
                            }

                            if (!isFlightInvalidated)
                            {
                                var missionWaypoints = OverflyWaypointCodec.Parse(mission.OverflyWaypoints);
                                if (isMultiStop || missionWaypoints.Count > 0 || !string.IsNullOrWhiteSpace(existingProgressJson))
                                {
                                    var previous = MissionProgressCodec.Deserialize(existingProgressJson);
                                    var multiStopTracker = isMultiStop ? trackers?.MultiStopFor(mission.Id) : null;
                                    int completedStops = multiStopTracker?.CompletedStopsCount ?? 0;
                                    bool refuelViolation = multiStopTracker?.RefuelViolationDetected ?? false;
                                    bool orderViolation = multiStopTracker?.OrderViolationDetected ?? false;
                                    string? failureReason = (refuelViolation || orderViolation)
                                        ? multiStopTracker?.ViolationReason
                                        : null;
                                    var currentVisited = trackers?.VisitedFor(mission.Id) ?? visitedWaypoints;
                                    double? segmentFuel = finalFuelGal ?? finalFuel;
                                    bool advancedStop = isMultiStop && completedStops > (previous?.CompletedStops ?? 0);
                                    DateTime? stopArrivalUtc = advancedStop ? flightEndClockUtc : null;
                                    merged = MissionProgressCodec.Merge(
                                        previous,
                                        completedStops,
                                        missionWaypoints.Select(w => w.Ident),
                                        currentVisited,
                                        segmentFuel,
                                        refuelViolation,
                                        orderViolation,
                                        failureReason,
                                        originalOriginIcao: isMultiStop && previous == null ? originBeforeUpdate : null,
                                        originalDistanceNm: isMultiStop && previous == null ? distanceBeforeUpdate : null,
                                        lastStopArrivalUtc: stopArrivalUtc);
                                    string serialized = MissionProgressCodec.Serialize(merged);
                                    mission.ProgressData = serialized;
                                    if (dbMission != null)
                                    {
                                        dbMission.ProgressData = serialized;
                                    }

                                    if (isMultiStop)
                                    {
                                        parsedContract = MultiLegContract.ParseContract(dbMission?.ContractData ?? mission.ContractData);
                                        if (parsedContract != null)
                                        {
                                            int totalStops = parsedContract.Stops?.Count ?? 0;
                                            bool advanced = merged.CompletedStops > (previous?.CompletedStops ?? 0);
                                            string partialMsg = ContractLegText.PartialLeg(
                                                mission.Title,
                                                merged.CompletedStops,
                                                totalStops,
                                                destinationIcao,
                                                parsedContract.RequireNoRefuel,
                                                advanced: advanced);
                                            if (advanced && parsedContract.MinGroundMinutes > 0)
                                            {
                                                partialMsg += $"\nEspera mínima no solo: {parsedContract.MinGroundMinutes} min (botão Aguardar no briefing).";
                                            }
                                            partialLegMessages.Add(partialMsg);
                                        }
                                    }
                                }
                            }
                            else if (isFlightInvalidated && isMultiStop)
                            {
                                var previous = MissionProgressCodec.Deserialize(existingProgressJson);
                                if (previous == null)
                                {
                                    merged = MissionProgressCodec.Merge(
                                        previous: null,
                                        completedStops: 0,
                                        allowedWaypoints: null,
                                        visitedWaypoints: null,
                                        lastSegmentFuelGal: null,
                                        originalOriginIcao: originBeforeUpdate,
                                        originalDistanceNm: distanceBeforeUpdate);
                                    string serialized = MissionProgressCodec.Serialize(merged);
                                    mission.ProgressData = serialized;
                                    if (dbMission != null)
                                    {
                                        dbMission.ProgressData = serialized;
                                    }
                                }
                                else
                                {
                                    merged = previous;
                                }

                                parsedContract = MultiLegContract.ParseContract(dbMission?.ContractData ?? mission.ContractData);
                            }

                            mission.OriginICAO = destinationIcao;
                            if (dbMission != null)
                            {
                                dbMission.OriginICAO = destinationIcao;
                            }

                            await RecalculateRemainingDistanceAsync(mission, dbMission, destinationIcao, isMultiStop, parsedContract, merged);
                        }
                        missionsRemaining++;

                        if (returnToMarket && !string.IsNullOrEmpty(completion.Reason))
                        {
                            uncompletedMissionReasons.Add($"{mission.Title}: {completion.Reason}");
                        }
                    }
                }

                // 3. Custos Operacionais: Taxa de Pouso (MTOW & Classificação)
                // Decisão 2026-11-21 (AGENTS.md › 6): combustível é pago na compra no Hangar. O consumo só é descontado dos tanques.
                double costMultiplier = DifficultyEconomy.For(pilot.Difficulty).CostMultiplier;

                // Cálculo das taxas aeroportuárias (Pouso, Embarque, Handling, Navegação/Terminal) via catálogo
                double mtowLbs = AircraftWeightSpecs.GetMtow(aircraft.AircraftType?.Model, aircraft.AircraftType);
                int feeTier = destAirport?.Tier ?? 4;

                var feeContext = new FeeContext(
                    feeTier,
                    destinationIcao,
                    mtowLbs,
                    passengersCompleted,
                    missionsDone > 0,
                    parkedGameHours: 0.0
                );

                var fees = GroundServiceCalculator.Calculate(feeContext);
                double totalFees = 0;
                double landingOnlyFee = 0;

                foreach (var fee in fees)
                {
                    if (fee.Total <= 0) continue;

                    double feeTotal = Math.Round(fee.Total * costMultiplier, 2);
                    totalFees += feeTotal;
                    if (fee.Code == "LANDING")
                    {
                        landingOnlyFee += feeTotal;
                    }

                    string category = fee.Code switch
                    {
                        "LANDING" => "Taxa de Pouso",
                        "PAX_FEE" => "Taxa de Embarque",
                        "HANDLING" => "Handling",
                        "NAV_TERMINAL" => "Navegação/Terminal",
                        "PARKING" => "Estacionamento",
                        _ => fee.Description
                    };

                    pilot.Balance -= feeTotal;
                    _context.FinancialTransactions.Add(new FinancialTransaction
                    {
                        Id = Guid.NewGuid(),
                        PilotId = pilot.Id,
                        Date = _clock.Now,
                        Type = TransactionType.Expense,
                        Category = category,
                        Amount = feeTotal,
                        Description = fee.Description
                    });
                }

                // outcome.LandingFee mantém o nome para compatibilidade com DTO, HUD e persistência,
                // mas passa a representar a soma consolidada de todas as taxas aeroportuárias do voo.
                outcome.LandingFee = totalFees;

                double recoveryFee = 0;
                if (isOffFieldLanding)
                {
                    var recoveryLine = GroundServiceCalculator.CalculateRecoveryFee(nearestDistance, destinationIcao, costMultiplier);
                    if (recoveryLine.Total > 0)
                    {
                        recoveryFee = recoveryLine.Total;
                        pilot.Balance -= recoveryFee;
                        _context.FinancialTransactions.Add(new FinancialTransaction
                        {
                            Id = Guid.NewGuid(),
                            PilotId = pilot.Id,
                            Date = _clock.Now,
                            Type = TransactionType.Expense,
                            Category = "Transporte da aeronave",
                            Amount = recoveryFee,
                            Description = recoveryLine.Description
                        });
                    }
                }
                outcome.RecoveryFee = recoveryFee;
                outcome.IsOffFieldLanding = isOffFieldLanding;

                pilot.Balance += totalRevenue;
                pilot.ExperiencePoints += totalXP;
                pilot.TotalHours += hours;
                pilot.CareerClockUtc = flightEndClockUtc;

                // 4. Registrar Voo no Logbook
                var flight = new Flight
                {
                    Id = Guid.NewGuid(),
                    PilotId = pilot.Id,
                    OriginICAO = originIcao,
                    DestinationICAO = destinationIcao,
                    DurationHours = hours,
                    DistanceNM = distanceNM,
                    Date = _clock.Now,
                    Revenue = totalRevenue,
                    XP = totalXP,
                    AircraftModel = aircraft.AircraftType?.Model ?? ""
                };
                _context.Flights.Add(flight);

                await _context.SaveChangesAsync();
                committed = true;

                if (isOffFieldLanding)
                {
                    outcome.Success = false;
                    outcome.Revenue = totalRevenue;
                    outcome.FuelCost = 0;
                    outcome.LandingFee = totalFees;
                    outcome.RecoveryFee = recoveryFee;
                    outcome.IsOffFieldLanding = true;
                    outcome.XP = totalXP;
                    outcome.CompletedMissions = missionsDone;
                    outcome.RemainingMissions = missionsRemaining;
                    var parts = new List<string> { $"POUSO FORA DE PISTA a {nearestDistance:F1} NM de {destinationIcao}." };
                    if (missionsDone > 0)
                    {
                        parts.Add($"{missionsDone} contrato(s) entregue(s) por terra ({totalRevenue:C2}).");
                    }
                    if (missionsRemaining > 0)
                    {
                        parts.Add($"{missionsRemaining} contrato(s) mantido(s) em {destinationIcao}.");
                    }
                    if (recoveryFee > 0)
                    {
                        parts.Add($"Transporte da aeronave: {recoveryFee:C2}.");
                    }
                    if (totalFees > 0)
                    {
                        parts.Add($"Taxas: {totalFees:C2}.");
                    }
                    parts.Add(isFlightInvalidated
                        ? $"{invalidationReason ?? "Voo invalidado."} (XP: 0)."
                        : $"XP parcial: +{totalXP}.");
                    outcome.Message = string.Join(" ", parts);
                    return outcome;
                }

                if (isFlightInvalidated)
                {
                    outcome.Success = false;
                    outcome.Revenue = 0;
                    outcome.FuelCost = 0;
                    outcome.LandingFee = totalFees;
                    outcome.XP = 0;
                    outcome.CompletedMissions = 0;
                    outcome.RemainingMissions = activeMissions.Count;
                    outcome.Message = invalidationReason ?? "Voo invalidado: combustível alterado em voo.";
                    return outcome;
                }

                outcome.Success = true;
                outcome.Revenue = totalRevenue;
                outcome.FuelCost = 0;
                outcome.LandingFee = totalFees;
                outcome.XP = totalXP;
                outcome.CompletedMissions = missionsDone;
                outcome.RemainingMissions = missionsRemaining;
                outcome.Message = $"Rating: {qualityService.GetRating()} ({qualityScore:F0}%) | Lucro Líquido: {outcome.NetProfit:C2} | XP: +{totalXP}";
                if (xpBreakdown != null && xpBreakdown.Lines.Count > 0)
                {
                    outcome.Message += $" ({string.Join(" · ", xpBreakdown.Lines)})";
                }
                else
                {
                    if (totalFees > landingOnlyFee)
                    {
                        outcome.Message += $" | Taxas: {totalFees:C2}";
                    }
                    if (autoStartUsed)
                    {
                        outcome.Message += " | Partida automática usada (−10% XP)";
                    }
                }
                outcome.IncompleteReasons = uncompletedMissionReasons;
                outcome.PartialLegMessages = partialLegMessages;
                if (uncompletedMissionReasons.Count > 0)
                {
                    outcome.Message += $" | Contrato(s) não concluído(s): {string.Join(" • ", uncompletedMissionReasons)}";
                }
                if (missionWarnings.Count > 0)
                {
                    outcome.Message += $" | {string.Join(" • ", missionWarnings)}";
                }
                return outcome;
            }
            catch (Exception ex)
            {
                if (!committed)
                {
                    lock (_finishLock) { _finishedFlights.Remove(finishKey); }
                }
                outcome.Success = false;
                outcome.Message = ex.Message;
                return outcome;
            }
        }
        public static double CalculateLandingFee(Airport? airport, double mtowLbs)
        {
            if (airport == null || airport.Tier == 4)
            {
                // Pistas remotas, aeródromos rurais e fazendas cobram taxa ZERO
                return 0.0;
            }

            var context = new FeeContext(airport.Tier, airport.ICAO ?? string.Empty, mtowLbs, 0, false);
            var fees = GroundServiceCalculator.Calculate(context);
            var landing = fees.FirstOrDefault(f => f.Code == "LANDING");
            return landing?.Total ?? 0.0;
        }

        /// <summary>
        /// Processa o cancelamento de um voo monitorado após ter ficado ativo:
        /// avança o relógio de carreira pela duração simulada voada mais 0,5 h de solo/turnaround.
        /// </summary>
        public async Task ProcessFlightCancellationAsync(Guid pilotId, double flightDurationHours)
        {
            try
            {
                _context.ChangeTracker.Clear();
                var pilot = await _context.Pilots.FirstOrDefaultAsync(p => p.Id == pilotId);
                if (pilot != null)
                {
                    pilot.CareerClockUtc = CareerClock.AdvanceFlight(pilot.CareerClockUtc, flightDurationHours);
                    await _context.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FlightService] Erro ao avançar relógio de carreira no cancelamento: {ex.Message}");
            }
        }

        /// <summary>
        /// Processa a perda total da aeronave em acidente: registra voo no logbook (Revenue/XP 0),
        /// soma horas ao piloto, avança relógio de carreira e devolve as missões ativas ao mercado
        /// com a origem redefinida para o aeroporto de partida do voo e distância recalculada.
        /// </summary>
        public async Task ProcessTotalLossAsync(
            Guid pilotId,
            Guid aircraftId,
            string originIcao,
            string crashSiteIcao,
            double flightDurationMinutes,
            double distanceNM,
            List<Mission> activeMissions)
        {
            _context.ChangeTracker.Clear();
            var pilot = await _context.Pilots
                .Include(p => p.Hangar).ThenInclude(a => a.AircraftType)
                .FirstOrDefaultAsync(p => p.Id == pilotId);

            if (pilot == null) return;

            var aircraft = pilot.Hangar.FirstOrDefault(a => a.Id == aircraftId);
            string destination = string.IsNullOrWhiteSpace(crashSiteIcao) ? "ACIDENTE" : crashSiteIcao;
            double hours = flightDurationMinutes / 60.0;

            var flight = new Flight
            {
                Id = Guid.NewGuid(),
                PilotId = pilot.Id,
                OriginICAO = originIcao,
                DestinationICAO = destination,
                DurationHours = hours,
                DistanceNM = distanceNM,
                Date = _clock.Now,
                Revenue = 0,
                XP = 0,
                IsTotalLoss = true,
                AircraftModel = aircraft?.AircraftType?.Model ?? ""
            };
            _context.Flights.Add(flight);

            // Antes de salvar o voo do acidente: a franquia usa só os acidentes anteriores a este
            if (aircraft != null)
                aircraft.LossPriorAccidents ??= await CountRecentLossesAsync(pilot.Id);

            var crashListings = await _context.MarketListings
                .Where(l => l.PlayerAircraftId == aircraftId && !l.IsSold)
                .ToListAsync();
            if (crashListings.Count > 0)
            {
                _context.MarketListings.RemoveRange(crashListings);
            }

            pilot.TotalHours += hours;
            pilot.CareerClockUtc = CareerClock.AdvanceFlight(pilot.CareerClockUtc, hours);

            if (activeMissions != null)
            {
                foreach (var mission in activeMissions)
                {
                    var dbMission = await _context.Missions.FindAsync(mission.Id);
                    var missionDef = MissionCatalog.Shared.Get(mission.SubId);
                    string missionGen = missionDef?.Generator ?? string.Empty;
                    var source = dbMission ?? mission;
                    if (string.IsNullOrWhiteSpace(source.OriginICAO))
                    {
                        source.OriginICAO = originIcao;
                    }

                    string originalOrigin = ContractLifecycle.ResolveOriginalOrigin(source, missionGen);
                    double? fallbackDist = await ResolveFallbackDistanceAsync(source, originalOrigin, missionGen);
                    int maxExpHours = missionDef?.MaxExpHours ?? 24;
                    ContractLifecycle.ReturnToBoard(source, _clock.Now, maxExpHours, fallbackDist);
                    if (dbMission != null && !ReferenceEquals(dbMission, mission))
                    {
                        SyncReturnedMissionState(mission, dbMission);
                    }
                }
            }

            await _context.SaveChangesAsync();
        }

        private async Task<int> CountRecentLossesAsync(Guid pilotId)
        {
            var flights = await _context.Flights.AsNoTracking().Where(f => f.PilotId == pilotId).ToListAsync();
            return AccidentHistory.RecentLosses(flights, InsuranceRules.Default.AccidentWindowFlightHours);
        }

        private static void SyncOriginalSnapshot(Mission target, Mission source)
        {
            target.OriginalOriginICAO = source.OriginalOriginICAO;
            target.OriginalDistanceNM = source.OriginalDistanceNM;
            target.OriginalExperienceGain = source.OriginalExperienceGain;
        }

        private static void SyncReturnedMissionState(Mission target, Mission source)
        {
            target.IsAccepted = source.IsAccepted;
            target.PilotId = source.PilotId;
            target.ProgressData = source.ProgressData;
            target.OriginICAO = source.OriginICAO;
            target.DistanceNM = source.DistanceNM;
            target.ExperienceGain = source.ExperienceGain;
            target.ExpirationTime = source.ExpirationTime;
            SyncOriginalSnapshot(target, source);
        }

        private async Task RecalculateRemainingDistanceAsync(
            Mission mission,
            Mission? dbMission,
            string currentIcao,
            bool isMultiStop,
            MultiStopContractData? parsedContract,
            MissionProgress? progress)
        {
            var destIcao = dbMission?.DestinationICAO ?? mission.DestinationICAO;
            var destAirp = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == destIcao);
            var curAirp = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == currentIcao);
            if (destAirp == null || curAirp == null)
            {
                return;
            }

            double newDist;
            if (isMultiStop && parsedContract != null)
            {
                IReadOnlyList<StopPoint> stops = (IReadOnlyList<StopPoint>?)parsedContract.Stops ?? Array.Empty<StopPoint>();
                var remainingStops = MultiLegContract.RemainingStops(stops, progress?.CompletedStops ?? 0);
                newDist = MultiLegContract.RouteDistanceNm(
                    curAirp.Latitude, curAirp.Longitude,
                    remainingStops,
                    destAirp.Latitude, destAirp.Longitude);
            }
            else
            {
                newDist = LocationUtils.CalculateDistance(curAirp.Latitude, curAirp.Longitude, destAirp.Latitude, destAirp.Longitude);
            }

            double rounded = Math.Round(newDist, 0);
            mission.DistanceNM = rounded;
            if (dbMission != null)
            {
                dbMission.DistanceNM = rounded;
            }
        }

        private async Task<double?> ResolveFallbackDistanceAsync(
            Mission mission,
            string originalOriginIcao,
            string missionGen)
        {
            var progress = MissionProgressCodec.Deserialize(mission.ProgressData);
            if (mission.OriginalDistanceNM.HasValue || progress?.OriginalDistanceNm != null)
            {
                return null;
            }

            if (MultiLegContract.IsMultiLeg(missionGen))
            {
                var contract = MultiLegContract.ParseContract(mission.ContractData);
                if (contract == null) return null;

                var origAirp = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == originalOriginIcao);
                var destAirp = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == mission.DestinationICAO);
                if (origAirp == null || destAirp == null) return null;

                return MultiLegContract.RouteDistanceNm(
                    origAirp.Latitude, origAirp.Longitude,
                    contract.Stops,
                    destAirp.Latitude, destAirp.Longitude);
            }

            if (string.IsNullOrWhiteSpace(originalOriginIcao)
                || string.IsNullOrWhiteSpace(mission.DestinationICAO)
                || string.Equals(originalOriginIcao, mission.DestinationICAO, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var orig = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == originalOriginIcao);
            var dest = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == mission.DestinationICAO);
            if (orig == null || dest == null) return null;

            return LocationUtils.CalculateDistance(orig.Latitude, orig.Longitude, dest.Latitude, dest.Longitude);
        }
    }
}
