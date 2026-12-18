using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FlightCareer.Application.DTOs;
using FlightCareer.Application.Interfaces;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Repositories;
using FlightCareer.Domain.Services;
using FlightCareer.Domain.Utils;
using FlightCareer.Domain.Xp;

namespace FlightCareer.TestPilot.Engine
{
    /// <summary>
    /// Envoltório de <see cref="FlightService"/> que registra a última chamada de finalização
    /// para permitir repetir <see cref="FlightService.ProcessFlightFinishAsync"/> no caos <c>refinish</c>.
    /// </summary>
    public sealed class RecordingFlightService : FlightService
    {
        private Func<Task<FlightOutcome>>? _lastFinishReplay;

        public int FinishCalls { get; private set; }

        public RecordingFlightService(
            IAppDbContext context,
            IPilotRepository pilotRepository,
            IMissionGenerator missionGenerator,
            IClock? clock = null)
            : base(context, pilotRepository, missionGenerator, clock)
        {
        }

        public override async Task<FlightOutcome> ProcessFlightFinishAsync(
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
            _lastFinishReplay = () => base.ProcessFlightFinishAsync(
                pilotId,
                aircraftId,
                originIcao,
                destinationIcao,
                startTime,
                initialFuel,
                finalFuel,
                distanceNM,
                activeMissions,
                qualityService,
                engineCondition,
                tiresCondition,
                airframeCondition,
                avionicsCondition,
                landingsCount,
                isOffFieldLanding,
                nearestDistance,
                flightDurationMinutes,
                magnetosCondition,
                oilCondition,
                realFuelUsed,
                isFlightInvalidated,
                invalidationReason,
                autoStartUsed,
                xpInputs,
                visitedWaypoints,
                touchAndGoCount,
                surveyLegsCompleted,
                skydiveDropCompleted,
                skydiveThermalShock,
                skydiveMaxCoolingRate,
                trackers,
                terrainDamageApplied,
                finalFuelGal);

            FinishCalls++;

            return await base.ProcessFlightFinishAsync(
                pilotId,
                aircraftId,
                originIcao,
                destinationIcao,
                startTime,
                initialFuel,
                finalFuel,
                distanceNM,
                activeMissions,
                qualityService,
                engineCondition,
                tiresCondition,
                airframeCondition,
                avionicsCondition,
                landingsCount,
                isOffFieldLanding,
                nearestDistance,
                flightDurationMinutes,
                magnetosCondition,
                oilCondition,
                realFuelUsed,
                isFlightInvalidated,
                invalidationReason,
                autoStartUsed,
                xpInputs,
                visitedWaypoints,
                touchAndGoCount,
                surveyLegsCompleted,
                skydiveDropCompleted,
                skydiveThermalShock,
                skydiveMaxCoolingRate,
                trackers,
                terrainDamageApplied,
                finalFuelGal);
        }

        public async Task<FlightOutcome?> ReplayLastFinishAsync()
        {
            if (_lastFinishReplay == null)
            {
                return null;
            }

            FinishCalls++;
            return await _lastFinishReplay();
        }
    }
}
