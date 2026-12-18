using System;
using System.Collections.Generic;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class MultiStopTrackerTests
    {
        private static MultiStopContractData CreateTestData()
        {
            return new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SBDN", Lat = -22.1969, Lon = -49.9261, ElevationFt = 1476 },
                    new() { Icao = "SDCO", Lat = -23.4808, Lon = -47.4897, ElevationFt = 2077 }
                },
                RequireNoRefuel = true
            };
        }

        [Fact]
        public void EscalasNaOrdem_ComParadaCompleta_CompletaComSucesso()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            tracker.Configure(data, initialIsOnGround: true);

            // 1. Decolagem da origem
            tracker.Update(isOnGround: false, -23.4356, -46.4731, groundSpeedKt: 90.0, fuelTotalGallons: 50.0, simDtSeconds: 10.0);
            Assert.Equal(0, tracker.CompletedStopsCount);
            Assert.False(tracker.AllStopsCompleted);

            // 2. Aproximação e toque na escala 1 (SBDN)
            tracker.Update(isOnGround: true, -22.1969, -49.9261, groundSpeedKt: 2.0, fuelTotalGallons: 40.0, simDtSeconds: 5.5);
            Assert.Equal(1, tracker.CompletedStopsCount);
            Assert.False(tracker.AllStopsCompleted);

            // 3. Decolagem da escala 1 (no ar >= 5 s)
            tracker.Update(isOnGround: false, -22.1969, -49.9261, groundSpeedKt: 95.0, fuelTotalGallons: 38.0, simDtSeconds: 6.0);

            // 4. Aproximação e parada completa na escala 2 (SDCO)
            tracker.Update(isOnGround: true, -23.4808, -47.4897, groundSpeedKt: 1.5, fuelTotalGallons: 30.0, simDtSeconds: 5.2);
            Assert.Equal(2, tracker.CompletedStopsCount);
            Assert.True(tracker.AllStopsCompleted);
            Assert.False(tracker.RefuelViolationDetected);
            Assert.Null(tracker.FailureReason);
        }

        [Fact]
        public void EscalaPulada_NaoCompleta_InformaEscalaNaoVisitada()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            tracker.Configure(data, initialIsOnGround: true);

            // Decolagem da origem
            tracker.Update(isOnGround: false, -23.4356, -46.4731, 100.0, 50.0, 10.0);

            // Pousa no destino final sem visitar SBDN nem SDCO
            tracker.Update(isOnGround: true, -23.1822, -46.9431, 1.0, 35.0, 6.0);

            Assert.False(tracker.AllStopsCompleted);
            Assert.Equal(0, tracker.CompletedStopsCount);
            Assert.NotNull(tracker.FailureReason);
            Assert.Contains("SBDN", tracker.FailureReason);
        }

        [Fact]
        public void OrdemTrocada_ParadaNaSegundaEscalaAntesDaPrimeira_GeraFalha()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            tracker.Configure(data, initialIsOnGround: true);

            // Decola da origem
            tracker.Update(isOnGround: false, -23.4356, -46.4731, 100.0, 50.0, 10.0);

            // Pousa e para em SDCO (escala 2) antes de passar por SBDN (escala 1)
            tracker.Update(isOnGround: true, -23.4808, -47.4897, 1.0, 40.0, 6.0);

            Assert.True(tracker.OrderViolationDetected);
            Assert.False(tracker.AllStopsCompleted);
            Assert.Contains("SDCO", tracker.FailureReason);
            Assert.Contains("SBDN", tracker.FailureReason);
        }

        [Fact]
        public void ToqueSemParar_RolagemRapida_NaoContaEscala()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            tracker.Configure(data, initialIsOnGround: true);

            tracker.Update(isOnGround: false, -23.4356, -46.4731, 100.0, 50.0, 10.0);

            // Toque em SBDN mas velocidade permanece > 3 kt (ex.: 20 kt corrida rápida de arremetida)
            tracker.Update(isOnGround: true, -22.1969, -49.9261, 20.0, 42.0, 6.0);
            tracker.Update(isOnGround: false, -22.1969, -49.9261, 80.0, 41.0, 6.0);

            Assert.Equal(0, tracker.CompletedStopsCount);
        }

        [Fact]
        public void CombustivelSubindo5Gal_EntreEscalas_GeraFalhaDeReabastecimento()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            tracker.Configure(data, initialIsOnGround: true);

            // Decola com 50 gal
            tracker.Update(isOnGround: false, -23.4356, -46.4731, 100.0, 50.0, 10.0);

            // Consumiu até 35 gal
            tracker.Update(isOnGround: false, -22.5, -48.0, 100.0, 35.0, 10.0);

            // Reabasteceu 5 gal (subiu para 40 gal > 35 + max(1, 0.7) = 36)
            tracker.Update(isOnGround: true, -22.1969, -49.9261, 1.0, 41.0, 6.0);

            Assert.True(tracker.RefuelViolationDetected);
            Assert.Contains("Reabasteceu", tracker.FailureReason);
        }

        [Fact]
        public void CombustivelSubindoRuido_0Ponto5Gal_NaoReprova()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            tracker.Configure(data, initialIsOnGround: true);

            // Decola com 50 gal
            tracker.Update(isOnGround: false, -23.4356, -46.4731, 100.0, 50.0, 10.0);

            // Consumiu até 40 gal
            tracker.Update(isOnGround: false, -22.5, -48.0, 100.0, 40.0, 10.0);

            // Ruído de leitura de 0.5 gal (sobe para 40.5 gal <= 40 + 1.0)
            tracker.Update(isOnGround: true, -22.1969, -49.9261, 1.0, 40.5, 6.0);

            Assert.False(tracker.RefuelViolationDetected);
        }

        [Fact]
        public void ModoTgl_TglEmAeBNaOrdem_CompletaComSucesso()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            data.StopMode = "touch_and_go";
            tracker.Configure(data, initialIsOnGround: true);

            // 1. Decolagem inicial da origem
            tracker.Update(isOnGround: false, -23.4356, -46.4731, groundSpeedKt: 90.0, fuelTotalGallons: 50.0, simDtSeconds: 10.0);
            Assert.Equal(0, tracker.CompletedStopsCount);
            Assert.False(tracker.AllStopsCompleted);

            // 2. Toque e rolagem em SBDN (escala 1, dist 0 NM): roll 2.0 s, max GS 45 kt, min GS 25 kt
            tracker.Update(isOnGround: true, -22.1969, -49.9261, groundSpeedKt: 45.0, fuelTotalGallons: 40.0, simDtSeconds: 2.0);
            Assert.Equal(0, tracker.CompletedStopsCount); // Ainda no solo

            // Decolagem de SBDN (transição solo -> ar)
            tracker.Update(isOnGround: false, -22.1969, -49.9261, groundSpeedKt: 70.0, fuelTotalGallons: 39.5, simDtSeconds: 1.0);
            Assert.Equal(1, tracker.CompletedStopsCount); // Escala 1 cumprida via TGL!
            Assert.False(tracker.AllStopsCompleted);

            // 3. Permanece no ar por >= 5 s
            tracker.Update(isOnGround: false, -22.5, -48.5, groundSpeedKt: 100.0, fuelTotalGallons: 38.0, simDtSeconds: 6.0);

            // 4. Toque e rolagem em SDCO (escala 2, dist 0 NM): roll 2.5 s, max GS 40 kt, sem parada
            tracker.Update(isOnGround: true, -23.4808, -47.4897, groundSpeedKt: 40.0, fuelTotalGallons: 32.0, simDtSeconds: 2.5);
            Assert.Equal(1, tracker.CompletedStopsCount);

            // Decolagem de SDCO
            tracker.Update(isOnGround: false, -23.4808, -47.4897, groundSpeedKt: 75.0, fuelTotalGallons: 31.5, simDtSeconds: 1.0);
            Assert.Equal(2, tracker.CompletedStopsCount);
            Assert.True(tracker.AllStopsCompleted);
            Assert.Null(tracker.FailureReason);
        }

        [Fact]
        public void ModoTgl_TglForaDoRaio1Ponto5Nm_NaoConta()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            data.StopMode = "touch_and_go";
            tracker.Configure(data, initialIsOnGround: true);

            // Decolagem inicial
            tracker.Update(isOnGround: false, -23.4356, -46.4731, groundSpeedKt: 90.0, fuelTotalGallons: 50.0, simDtSeconds: 10.0);

            // Toque e rolagem a ~3 NM de SBDN (-22.15, -49.92)
            tracker.Update(isOnGround: true, -22.1500, -49.9261, groundSpeedKt: 45.0, fuelTotalGallons: 42.0, simDtSeconds: 2.0);
            tracker.Update(isOnGround: false, -22.1500, -49.9261, groundSpeedKt: 70.0, fuelTotalGallons: 41.5, simDtSeconds: 1.0);

            Assert.Equal(0, tracker.CompletedStopsCount);
            Assert.False(tracker.AllStopsCompleted);
        }

        [Fact]
        public void ModoTgl_ToqueComQuique_NaoConta()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            data.StopMode = "touch_and_go";
            tracker.Configure(data, initialIsOnGround: true);

            // Decolagem inicial
            tracker.Update(isOnGround: false, -23.4356, -46.4731, groundSpeedKt: 90.0, fuelTotalGallons: 50.0, simDtSeconds: 10.0);

            // Quique em SBDN: duração no solo apenas 0.5 s (< 1.0 s)
            tracker.Update(isOnGround: true, -22.1969, -49.9261, groundSpeedKt: 55.0, fuelTotalGallons: 42.0, simDtSeconds: 0.5);
            tracker.Update(isOnGround: false, -22.1969, -49.9261, groundSpeedKt: 65.0, fuelTotalGallons: 41.9, simDtSeconds: 0.5);

            Assert.Equal(0, tracker.CompletedStopsCount);
            Assert.False(tracker.AllStopsCompleted);
        }

        [Fact]
        public void ModoTgl_ParadaCompletaEmA_Conta()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            data.StopMode = "touch_and_go";
            tracker.Configure(data, initialIsOnGround: true);

            // Decolagem inicial
            tracker.Update(isOnGround: false, -23.4356, -46.4731, groundSpeedKt: 90.0, fuelTotalGallons: 50.0, simDtSeconds: 10.0);

            // Parada completa em SBDN (GS < 3.0 kt por >= 5.0 s)
            tracker.Update(isOnGround: true, -22.1969, -49.9261, groundSpeedKt: 1.5, fuelTotalGallons: 40.0, simDtSeconds: 5.5);

            Assert.Equal(1, tracker.CompletedStopsCount); // Parada completa aceita no modo TGL!
        }

        [Fact]
        public void RestoreProgress_ContinuaDaSegundaEscala()
        {
            var tracker = new MultiStopTracker();
            var data = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SBST", Lat = -23.9250, Lon = -46.2981, ElevationFt = 10 },
                    new() { Icao = "SDWL", Lat = -23.7500, Lon = -45.4000, ElevationFt = 15 }
                },
                RequireNoRefuel = false,
                StopMode = "full_stop"
            };

            tracker.Configure(data, initialIsOnGround: true);
            tracker.RestoreProgress(completedStops: 1, lastSegmentFuelGal: 30.0);

            Assert.Equal(1, tracker.CompletedStopsCount);
            Assert.Equal("SDWL", tracker.NextStopIcao);
            Assert.False(tracker.AllStopsCompleted);

            // Decola de SBST e para na 2ª escala (SDWL)
            tracker.Update(isOnGround: false, -23.9250, -46.2981, groundSpeedKt: 85.0, fuelTotalGallons: 29.0, simDtSeconds: 10.0);
            tracker.Update(isOnGround: true, -23.7500, -45.4000, groundSpeedKt: 1.0, fuelTotalGallons: 24.0, simDtSeconds: 5.5);

            Assert.Equal(2, tracker.CompletedStopsCount);
            Assert.True(tracker.AllStopsCompleted);
            Assert.Null(tracker.FailureReason);
        }

        [Fact]
        public void RestoreProgress_NaoPassaDoTotal()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            tracker.Configure(data, initialIsOnGround: true);

            tracker.RestoreProgress(completedStops: 5, lastSegmentFuelGal: null);

            Assert.Equal(2, tracker.CompletedStopsCount);
            Assert.True(tracker.AllStopsCompleted);
        }

        [Fact]
        public void RestoreProgress_ReabasteceuEntreVoos_ComRequireNoRefuel_Viola()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            data.RequireNoRefuel = true;
            tracker.Configure(data, initialIsOnGround: true);
            tracker.RestoreProgress(completedStops: 1, lastSegmentFuelGal: 30.0);

            // Primeira leitura no solo com 40 gal (acima de 30 + max(1, 2% de 30) = 31)
            tracker.Update(isOnGround: true, -22.1969, -49.9261, groundSpeedKt: 0.0, fuelTotalGallons: 40.0, simDtSeconds: 1.0);

            Assert.True(tracker.RefuelViolationDetected);
            Assert.Equal("Reabasteceu entre escalas (entre voos).", tracker.FailureReason);
        }

        [Fact]
        public void RestoreProgress_ReabasteceuEntreVoos_SemRequireNoRefuel_NaoViola()
        {
            var tracker = new MultiStopTracker();
            var data = CreateTestData();
            data.RequireNoRefuel = false;
            tracker.Configure(data, initialIsOnGround: true);
            tracker.RestoreProgress(completedStops: 1, lastSegmentFuelGal: 30.0);

            // Primeira leitura no solo com 50 gal (triângulo VFR permite reabastecer entre voos)
            tracker.Update(isOnGround: true, -22.1969, -49.9261, groundSpeedKt: 0.0, fuelTotalGallons: 50.0, simDtSeconds: 1.0);

            Assert.False(tracker.RefuelViolationDetected);
        }

        [Fact]
        public void RestoreProgress_ViolacaoDoVooAnterior_Persiste()
        {
            // 1. Violação de reabastecimento no voo anterior persiste mesmo completando a 2ª escala sem reabastecer
            var refuelTracker = new MultiStopTracker();
            var refuelData = CreateTestData();
            refuelData.RequireNoRefuel = true;
            refuelTracker.Configure(refuelData, initialIsOnGround: true);
            refuelTracker.RestoreProgress(
                completedStops: 1,
                lastSegmentFuelGal: 30.0,
                refuelViolation: true,
                orderViolation: false,
                failureReason: "Reabasteceu entre escalas.");

            refuelTracker.Update(isOnGround: false, -22.1969, -49.9261, groundSpeedKt: 90.0, fuelTotalGallons: 29.0, simDtSeconds: 10.0);
            refuelTracker.Update(isOnGround: true, -23.4808, -47.4897, groundSpeedKt: 1.0, fuelTotalGallons: 24.0, simDtSeconds: 5.5);

            Assert.True(refuelTracker.RefuelViolationDetected);
            Assert.False(refuelTracker.OrderViolationDetected);
            Assert.Equal("Reabasteceu entre escalas.", refuelTracker.FailureReason);
            Assert.Equal("Reabasteceu entre escalas.", refuelTracker.ViolationReason);

            var pingaMission = new Domain.Entities.Mission
            {
                Id = Guid.NewGuid(),
                SubId = "pinga_pinga",
                OriginICAO = "SDCO",
                DestinationICAO = "SBSJ"
            };
            var refuelCompletion = MissionCompletion.Evaluate(
                pingaMission,
                landedIcao: "SBSJ",
                trackers: new MissionTrackerResults(MultiStop: refuelTracker));
            Assert.False(refuelCompletion.IsCompleted);
            Assert.Equal("Reabasteceu entre escalas.", refuelCompletion.Reason);

            // 2. Violação de ordem no voo anterior persiste mesmo completando a 2ª escala
            var orderTracker = new MultiStopTracker();
            var orderData = CreateTestData();
            orderData.RequireNoRefuel = false;
            orderTracker.Configure(orderData, initialIsOnGround: true);
            orderTracker.RestoreProgress(
                completedStops: 1,
                lastSegmentFuelGal: 30.0,
                refuelViolation: false,
                orderViolation: true,
                failureReason: "Escala SDCO visitada antes de SBDN.");

            orderTracker.Update(isOnGround: false, -22.1969, -49.9261, groundSpeedKt: 90.0, fuelTotalGallons: 29.0, simDtSeconds: 10.0);
            orderTracker.Update(isOnGround: true, -23.4808, -47.4897, groundSpeedKt: 1.0, fuelTotalGallons: 24.0, simDtSeconds: 5.5);

            Assert.False(orderTracker.RefuelViolationDetected);
            Assert.True(orderTracker.OrderViolationDetected);
            Assert.False(orderTracker.AllStopsCompleted);
            Assert.Equal("Escala SDCO visitada antes de SBDN.", orderTracker.FailureReason);
            Assert.Equal("Escala SDCO visitada antes de SBDN.", orderTracker.ViolationReason);

            var vfrMission = new Domain.Entities.Mission
            {
                Id = Guid.NewGuid(),
                SubId = "navegacao_vfr",
                OriginICAO = "SDCO",
                DestinationICAO = "SBSJ"
            };
            var orderCompletion = MissionCompletion.Evaluate(
                vfrMission,
                landedIcao: "SBSJ",
                trackers: new MissionTrackerResults(MultiStop: orderTracker));
            Assert.False(orderCompletion.IsCompleted);
            Assert.Equal("Escala SDCO visitada antes de SBDN.", orderCompletion.Reason);
        }
    }
}
