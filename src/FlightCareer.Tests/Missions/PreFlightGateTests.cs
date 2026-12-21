using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class PreFlightGateTests
    {
        private static GateInput BaseOkInput() => new(
            Connected: true,
            AircraftOk: true,
            HangarModel: "C172SP G1000 (PT-ABC)",
            SimTitle: "Cessna Skyhawk G1000",
            AirportOk: true,
            ExpectedAirport: "SBMT",
            SimAirportText: "SBMT",
            PayloadOk: true,
            FuelOk: true,
            PlannedPayloadLbs: 630,
            SimPayloadLbs: 630,
            PlannedFuelGal: 112,
            SimFuelGal: 112,
            PlannedPax: 2,
            PlannedPaxLbs: 340,
            PilotLbs: 170,
            PlannedCargoLbs: 120);

        [Fact]
        public void BuildWeightHint_Sobrando_MostraTotalComposicaoEDiferenca()
        {
            var hint = PreFlightGate.BuildWeightHint(BaseOkInput() with
            {
                PayloadOk = false, PlannedPayloadLbs = 532, SimPayloadLbs = 620, PlannedCargoLbs = 22
            });

            Assert.StartsWith("Total a bordo: 532 lb\nPiloto 170 + 2 passageiros 340 + carga/bagagem 22\n", hint);
            Assert.Contains("Sobram 88 lb.", hint);
            Assert.Contains("Sem aba de carga", hint);
        }

        [Fact]
        public void BuildWeightHint_FaltandoSemCarga_NaoFalaDeCarga()
        {
            var hint = PreFlightGate.BuildWeightHint(BaseOkInput() with
            {
                PayloadOk = false, PlannedPax = 1, PlannedPaxLbs = 170, PlannedCargoLbs = 0, PlannedPayloadLbs = 340, SimPayloadLbs = 170
            });

            Assert.Contains("Piloto 170 + 1 passageiro 170\n", hint);
            Assert.Contains("Faltam 170 lb.", hint);
            Assert.DoesNotContain("carga", hint);
        }

        [Fact]
        public void BuildWeightHint_PesoCertoOuDesconectado_NaoMostraDiferenca()
        {
            Assert.Contains("Peso certo. Pode redistribuir", PreFlightGate.BuildWeightHint(BaseOkInput()));

            var semSim = PreFlightGate.BuildWeightHint(BaseOkInput() with { Connected = false, PayloadOk = false, SimPayloadLbs = 0 });
            Assert.StartsWith("Total a bordo: 630 lb", semSim);
            Assert.DoesNotContain("Faltam", semSim);
        }

        [Fact]
        public void BuildWeightHint_SemDicaDeCarga_OmiteUltimaLinha()
        {
            var hint = PreFlightGate.BuildWeightHint(BaseOkInput() with { PlannedCargoLbs = 120 }, includeNoCargoTip: false);
            Assert.DoesNotContain("Sem aba de carga", hint);
        }

        [Fact]
        public void Evaluate_Desconectado_QuatroPendingNaoPodeIniciar()
        {
            var input = BaseOkInput() with
            {
                Connected = false,
                AircraftOk = false,
                AirportOk = false,
                PayloadOk = false,
                FuelOk = false
            };

            var result = PreFlightGate.Evaluate(input);

            Assert.Equal(4, result.Items.Count);
            Assert.DoesNotContain(result.Items, x => x.Key.Contains("simconnect"));
            Assert.All(result.Items, item =>
            {
                Assert.Equal(GateStatus.Pending, item.Status);
                Assert.Equal("Aguardando simulador", item.Detail);
            });
            Assert.Equal(0, result.PassedCount);
            Assert.False(result.CanStart);
            Assert.Contains("desconectado", result.BlockReason.ToLowerInvariant());
        }

        [Fact]
        public void Evaluate_TudoOk_QuatroOkPodeIniciar()
        {
            var result = PreFlightGate.Evaluate(BaseOkInput());

            Assert.Equal(4, result.Items.Count);
            Assert.All(result.Items, item => Assert.Equal(GateStatus.Ok, item.Status));
            Assert.Equal(4, result.PassedCount);
            Assert.True(result.CanStart);
            Assert.Equal(string.Empty, result.BlockReason);
        }

        [Fact]
        public void Evaluate_PayloadDivergente_WarningBloqueia()
        {
            var input = BaseOkInput() with
            {
                PayloadOk = false,
                SimPayloadLbs = 670
            };

            var result = PreFlightGate.Evaluate(input);

            var payloadItem = Assert.Single(result.Items, x => x.Key == "payload");
            Assert.Equal(GateStatus.Warning, payloadItem.Status);
            Assert.Contains("+40 lbs", payloadItem.Detail);
            Assert.Equal(3, result.PassedCount);
            Assert.False(result.CanStart);
            Assert.Contains("Peso e Balanceamento", result.BlockReason);
        }

        [Fact]
        public void Evaluate_CombustivelDivergente_WarningComDiferenca()
        {
            var input = BaseOkInput() with
            {
                FuelOk = false,
                PlannedFuelGal = 112.0,
                SimFuelGal = 109.0
            };

            var result = PreFlightGate.Evaluate(input);

            var fuelItem = Assert.Single(result.Items, x => x.Key == "fuel");
            Assert.Equal(GateStatus.Warning, fuelItem.Status);
            Assert.Contains("−3,0 gal", fuelItem.Detail);
            Assert.False(result.CanStart);
            Assert.Contains("combustível", result.BlockReason.ToLowerInvariant());
        }

        [Fact]
        public void Evaluate_ModeloErrado_FailComPrioridadeSobreAeródromo()
        {
            var input = BaseOkInput() with
            {
                AircraftOk = false,
                SimTitle = "Boeing 737",
                AirportOk = false,
                SimAirportText = "SBGR",
                FuelOk = false,
                PayloadOk = false
            };

            var result = PreFlightGate.Evaluate(input);

            var aircraftItem = Assert.Single(result.Items, x => x.Key == "aircraft");
            var airportItem = Assert.Single(result.Items, x => x.Key == "airport");
            Assert.Equal(GateStatus.Fail, aircraftItem.Status);
            Assert.Equal(GateStatus.Fail, airportItem.Status);
            Assert.False(result.CanStart);
            Assert.Contains("Boeing 737", result.BlockReason);
            Assert.DoesNotContain("SBGR", result.BlockReason);
        }

        [Fact]
        public void Evaluate_ContagemPassed()
        {
            var input = BaseOkInput() with
            {
                PayloadOk = false,
                FuelOk = false
            };

            var result = PreFlightGate.Evaluate(input);

            Assert.Equal(2, result.PassedCount);
            Assert.False(result.CanStart);
        }

        [Fact]
        public void Evaluate_PayloadSeparadoNoDetalhe()
        {
            var result = PreFlightGate.Evaluate(BaseOkInput());

            var payloadItem = Assert.Single(result.Items, x => x.Key == "payload");
            Assert.Equal("PAX 2 (340) · Piloto 170 · Carga/bag. 120 = 630 lbs · sim 630", payloadItem.Detail);
        }

        [Fact]
        public void Evaluate_AeroportoSoIcao()
        {
            var okResult = PreFlightGate.Evaluate(BaseOkInput());
            var airportOkItem = Assert.Single(okResult.Items, x => x.Key == "airport");
            Assert.Equal("SBMT", airportOkItem.Detail);

            var emptyResult = PreFlightGate.Evaluate(BaseOkInput() with { AirportOk = false, SimAirportText = "" });
            var airportEmptyItem = Assert.Single(emptyResult.Items, x => x.Key == "airport");
            Assert.Equal("Fora de aeródromo", airportEmptyItem.Detail);
        }
    }
}
