using System;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class MissionDispatchEstimatorTests
    {
        private static DispatchInput BaseInput() => new(
            DistanceNm: 220,
            CruiseKts: 110,
            FuelGph: 10,
            FuelPricePerGallon: 7.5,
            PayloadLbs: 900,
            MaxPayloadLbs: 1200,
            Passengers: 2,
            MaxPax: 4,
            RangeNm: 500,
            DestRunwayFt: 4000,
            AircraftMinRunwayFt: 2000,
            IsOverweight: false,
            DangerousCargoWithPassengers: false,
            Reward: 1000,
            FeesTotal: 80.4);

        [Fact]
        public void Estimate_CombustivelViagemReservaETotal()
        {
            var result = MissionDispatchEstimator.Estimate(BaseInput());

            Assert.Equal(2.0, result.TripHours, 3);
            Assert.Equal(20.0, result.TripFuelGal, 1);
            Assert.Equal(7.5, result.ReserveFuelGal, 1);
            Assert.Equal(27.5, result.TotalFuelGal, 1);
        }

        [Fact]
        public void Estimate_PadroesQuandoZero()
        {
            var input = BaseInput() with { CruiseKts = 0, FuelGph = 0 };
            var result = MissionDispatchEstimator.Estimate(input);

            Assert.Equal(2.0, result.TripHours, 3);
            Assert.Equal(16.0, result.TripFuelGal, 1);
            Assert.Equal(6.0, result.ReserveFuelGal, 1);
            Assert.Equal(22.0, result.TotalFuelGal, 1);
        }

        [Fact]
        public void Estimate_TempoMinimo()
        {
            var input = BaseInput() with { DistanceNm = 5, CruiseKts = 110 };
            var result = MissionDispatchEstimator.Estimate(input);

            Assert.Equal(0.1, result.TripHours, 3);
        }

        [Fact]
        public void Estimate_CustoTaxasEResultado()
        {
            var result = MissionDispatchEstimator.Estimate(BaseInput());

            Assert.Equal(150.0, result.FuelCost, 0);
            Assert.Equal(80.0, result.Fees, 0);
            Assert.Equal(770.0, result.NetBeforeMaintenance, 0);
        }

        [Fact]
        public void Estimate_PercentualDeCarga()
        {
            var normal = MissionDispatchEstimator.Estimate(BaseInput());
            var zeroMax = MissionDispatchEstimator.Estimate(BaseInput() with { MaxPayloadLbs = 0 });

            Assert.Equal(75, normal.PayloadPercent);
            Assert.Equal(0, zeroMax.PayloadPercent);
        }

        [Fact]
        public void Estimate_AvisosNaOrdemComTextoExato()
        {
            var input = new DispatchInput(
                DistanceNm: 1200,
                CruiseKts: 110,
                FuelGph: 10,
                FuelPricePerGallon: 7.5,
                PayloadLbs: 1200,
                MaxPayloadLbs: 1000,
                Passengers: 4,
                MaxPax: 3,
                RangeNm: 500,
                DestRunwayFt: 2500,
                AircraftMinRunwayFt: 3000,
                IsOverweight: true,
                DangerousCargoWithPassengers: true,
                Reward: 1000,
                FeesTotal: 80);

            var result = MissionDispatchEstimator.Estimate(input);

            Assert.Equal(
                new[]
                {
                    "Acima da capacidade da aeronave: 1.200 de 1.000 lb, 4 de 3 assentos",
                    "Fora do alcance: 1.200 NM (alcance 500 NM)",
                    "Pista do destino curta: 2.500 ft (a aeronave pede 3.000 ft)",
                    "Carga perigosa só em cargueiro: não pode levar passageiros"
                },
                result.Warnings);
        }

        [Fact]
        public void Estimate_SemAvisos()
        {
            var result = MissionDispatchEstimator.Estimate(BaseInput());

            Assert.Empty(result.Warnings);
        }

        [Fact]
        public void Estimate_AlcanceOuPistaDesconhecidos_SemAviso()
        {
            var semAlcanceOuPista = BaseInput() with { DistanceNm = 500, RangeNm = 0, DestRunwayFt = 0, AircraftMinRunwayFt = 3000 };
            var semMinimoAeronave = BaseInput() with { DistanceNm = 500, RangeNm = 0, DestRunwayFt = 2000, AircraftMinRunwayFt = 0 };

            Assert.Empty(MissionDispatchEstimator.Estimate(semAlcanceOuPista).Warnings);
            Assert.Empty(MissionDispatchEstimator.Estimate(semMinimoAeronave).Warnings);
        }

        [Fact]
        public void ContractCode_OitoHexMaiusculos()
        {
            var code = MissionDispatchEstimator.ContractCode(new Guid("0f8fad5b-d9cb-469f-a165-70867728950e"));

            Assert.Equal("#0F8FAD5B", code);
        }

        [Fact]
        public void RunwayDisplay_Formatos()
        {
            Assert.Equal("3.000 ft", MissionDispatchEstimator.RunwayDisplay(3000, true));
            Assert.Equal("2.500 ft · sem pavimento", MissionDispatchEstimator.RunwayDisplay(2500, false));
            Assert.Equal("—", MissionDispatchEstimator.RunwayDisplay(0, true));
        }

        [Fact]
        public void ElevationDisplay_Formatos()
        {
            Assert.Equal("2.120 ft", MissionDispatchEstimator.ElevationDisplay(2120));
            Assert.Equal("—", MissionDispatchEstimator.ElevationDisplay(null));
        }
    }
}
