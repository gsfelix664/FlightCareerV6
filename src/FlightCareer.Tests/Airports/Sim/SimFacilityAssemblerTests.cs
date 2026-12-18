using System.Collections.Generic;
using FlightCareer.Domain.Airports.Sim;
using Xunit;

namespace FlightCareer.Tests.Airports.Sim
{
    public class SimFacilityAssemblerTests
    {
        [Fact]
        public void SimFacilityAssembler_MontaDetalheComPistasELuzes()
        {
            var assembler = new SimFacilityAssembler();

            // Luz antes de qualquer pista deve ser ignorada
            assembler.AddApproachLights(new SimFacilityApproachLightsData { System = 5 });

            assembler.SetAirport(new SimFacilityAirportData
            {
                Icao = "SBGR  ",
                Region = "SB ",
                Latitude = -23.4356,
                Longitude = -46.4731,
                Altitude = 750.0,
                Name64 = "Guarulhos Intl   ",
                TowerLatitude = -23.43,
                TowerLongitude = -46.47,
                NApproaches = 8,
                NJetways = 20
            });

            // 1ª pista: sem luzes
            assembler.AddRunway(new SimFacilityRunwayData
            {
                Length = 3000f,
                Width = 45f,
                Surface = 4,
                PrimaryIlsIcao = "",
                SecondaryIlsIcao = ""
            });
            assembler.AddApproachLights(new SimFacilityApproachLightsData());

            // 2ª pista: tem luz na primária e secundária zerada (não deve apagar!)
            assembler.AddRunway(new SimFacilityRunwayData
            {
                Length = 3700f,
                Width = 45f,
                Surface = 0,
                PrimaryIlsIcao = "IGR ",
                SecondaryIlsIcao = " IGL"
            });
            assembler.AddApproachLights(new SimFacilityApproachLightsData { HasReilLights = 1 });
            assembler.AddApproachLights(new SimFacilityApproachLightsData());

            var detail = assembler.Build("SBGR", "SB");

            Assert.NotNull(detail);
            Assert.Equal("SBGR", detail!.Ident);
            Assert.Equal("SB", detail.Region);
            Assert.Equal("Guarulhos Intl", detail.Name);
            Assert.Equal(8, detail.Approaches);
            Assert.Equal(20, detail.Jetways);
            Assert.Equal(2, detail.Runways.Count);

            Assert.False(detail.Runways[0].HasLights);
            Assert.True(detail.Runways[1].HasLights);
            Assert.Equal("IGR", detail.Runways[1].PrimaryIlsIcao);
            Assert.Equal("IGL", detail.Runways[1].SecondaryIlsIcao);
        }

        [Fact]
        public void SimFacilityAssembler_SemAeroporto_Null()
        {
            var assembler = new SimFacilityAssembler();
            assembler.AddRunway(new SimFacilityRunwayData { Length = 1500f, Width = 30f, Surface = 4 });

            Assert.Null(assembler.Build("SBSP", "SB"));
        }

        [Fact]
        public void SimFacilityAssembler_IdentVazioUsaPedido()
        {
            var assembler = new SimFacilityAssembler();
            assembler.SetAirport(new SimFacilityAirportData
            {
                Icao = "   ",
                Region = "",
                Name64 = "Aeródromo Teste",
                Latitude = -23.0,
                Longitude = -46.0,
                Altitude = 500.0
            });

            var detail = assembler.Build(" SBSP ", " SB ");

            Assert.NotNull(detail);
            Assert.Equal("SBSP", detail!.Ident);
            Assert.Equal("SB", detail.Region);
        }

        [Fact]
        public void SimAirportListAssembler_CompletaSoComTodosOsPacotes()
        {
            var assembler = new SimAirportListAssembler();

            Assert.False(assembler.Add(2, 3, new[]
            {
                new SimAirportListItem("SBGR", "SB", -23.43, -46.47, 750)
            }));
            Assert.False(assembler.IsComplete);

            Assert.False(assembler.Add(0, 3, new[]
            {
                new SimAirportListItem("SBSP", "SB", -23.62, -46.65, 802)
            }));
            Assert.False(assembler.IsComplete);

            Assert.True(assembler.Add(1, 3, new[]
            {
                new SimAirportListItem("SBKP", "SB", -23.00, -47.13, 661)
            }));
            Assert.True(assembler.IsComplete);
            Assert.Equal(3, assembler.Items.Count);

            var empty = new SimAirportListAssembler();
            Assert.True(empty.Add(0, 0, new List<SimAirportListItem>()));
            Assert.True(empty.IsComplete);
            Assert.Empty(empty.Items);
        }

        [Fact]
        public void SimAirportListAssembler_PacoteRepetidoNaoDuplica()
        {
            var assembler = new SimAirportListAssembler();

            Assert.False(assembler.Add(0, 2, new[]
            {
                new SimAirportListItem("SBSP", "SB", -23.62, -46.65, 802)
            }));
            Assert.False(assembler.Add(0, 2, new[]
            {
                new SimAirportListItem("SBSP", "SB", -23.62, -46.65, 802)
            }));
            Assert.Single(assembler.Items);

            Assert.True(assembler.Add(1, 2, new[]
            {
                new SimAirportListItem("SBGR", "SB", -23.43, -46.47, 750)
            }));
            Assert.Equal(2, assembler.Items.Count);
        }
    }
}
