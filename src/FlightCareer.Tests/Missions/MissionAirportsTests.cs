using System;
using System.Collections.Generic;
using System.Text.Json;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class MissionAirportsTests
    {
        [Fact]
        public void ForBoard_MultiEscala_IncluiOrigemDestinoEscalas()
        {
            var contract = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SDCO", Lat = -23.48, Lon = -47.49 },
                    new() { Icao = "SBLO", Lat = -23.33, Lon = -51.13 },
                    new() { Icao = "SBGR", Lat = -23.43, Lon = -46.47 } // duplicada com origem
                }
            };

            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                OriginICAO = "SBGR",
                DestinationICAO = "SBKP",
                ContractData = JsonSerializer.Serialize(contract)
            };

            var airports = MissionAirports.ForBoard(mission);

            Assert.Equal(new[] { "SBGR", "SBKP", "SDCO", "SBLO" }, airports);
        }

        [Fact]
        public void ForBoard_Stol_IncluiPista()
        {
            var stol = new StolContractData
            {
                StripIcao = "SDPW",
                Lat = -23.1,
                Lon = -46.2,
                ElevationFt = 2500,
                RunwayLengthFt = 1800,
                RequiredLandings = 3,
                MaxStopDistanceFt = 900
            };

            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                OriginICAO = "SBMT",
                DestinationICAO = "SBMT",
                ContractData = JsonSerializer.Serialize(stol)
            };

            var airports = MissionAirports.ForBoard(mission);

            Assert.Equal(new[] { "SBMT", "SDPW" }, airports);
        }

        [Fact]
        public void ForBoard_JsonInvalido_NaoLanca()
        {
            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                OriginICAO = "SBMT",
                DestinationICAO = "SDCO",
                ContractData = "{json-quebrado"
            };

            var airports = MissionAirports.ForBoard(mission);

            Assert.Equal(new[] { "SBMT", "SDCO" }, airports);
        }

        [Fact]
        public void ForBoard_Sobrevoo_NaoConta()
        {
            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                OriginICAO = "SBMT",
                DestinationICAO = "SBMT",
                OverflyWaypoints = "SDCO;P:Ponto@ -23.5,-46.6,2,3000;SBLO"
            };

            var airports = MissionAirports.ForBoard(mission);

            Assert.Equal(new[] { "SBMT" }, airports);
        }

        [Fact]
        public void ForAccepted_EscalaCumprida_NaoConta()
        {
            var contract = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SDCO", Lat = -23.48, Lon = -47.49 },
                    new() { Icao = "SBLO", Lat = -23.33, Lon = -51.13 }
                }
            };
            var progress = new MissionProgress(
                CompletedStops: 1,
                VisitedWaypoints: Array.Empty<string>(),
                LastSegmentFuelGal: null);

            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                IsAccepted = true,
                OriginICAO = "SDCO",
                DestinationICAO = "SBKP",
                ContractData = JsonSerializer.Serialize(contract),
                ProgressData = MissionProgressCodec.Serialize(progress)
            };

            var airports = MissionAirports.ForAccepted(mission, "SDCO");

            Assert.DoesNotContain("SDCO", airports, StringComparer.OrdinalIgnoreCase);
            Assert.Equal(new[] { "SBKP", "SBLO" }, airports);
        }

        [Fact]
        public void ForAccepted_AviaoNaOrigem_OrigemNaoConta()
        {
            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                IsAccepted = true,
                OriginICAO = "SBGR",
                DestinationICAO = "SBKP"
            };

            var airports = MissionAirports.ForAccepted(mission, " sbgr ");

            Assert.Equal(new[] { "SBKP" }, airports);
        }

        [Fact]
        public void ForAccepted_AviaoLonge_OrigemConta()
        {
            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                IsAccepted = true,
                OriginICAO = "SBGR",
                DestinationICAO = "SBKP"
            };

            var airports = MissionAirports.ForAccepted(mission, "SBMT");

            Assert.Equal(new[] { "SBGR", "SBKP" }, airports);
        }
    }
}
