using System.Collections.Generic;
using System.Text.Json;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class MissionPinLayoutTests
    {
        [Theory]
        [InlineData("sbmt", "SBMT ", true)]
        [InlineData("SBMT", "SBJD", false)]
        public void IsLocal_IgnoraCaixa(string origin, string destination, bool expected)
        {
            var mission = new Mission
            {
                OriginICAO = origin,
                DestinationICAO = destination
            };

            Assert.Equal(expected, MissionPinLayout.IsLocal(mission));
        }

        [Fact]
        public void PointOfInterest_Paraquedismo_UsaZonaDeSalto()
        {
            var skydive = new SkydiveContractData
            {
                DropZoneLatitude = -23.35,
                DropZoneLongitude = -47.85,
                TargetAltitudeAglFt = 10000,
                MaxDropSpeedKt = 90
            };

            var mission = new Mission
            {
                SubId = "paraquedismo",
                OriginICAO = "SDCO",
                DestinationICAO = "SDCO",
                ContractData = JsonSerializer.Serialize(skydive)
            };

            var poi = MissionPinLayout.PointOfInterest(mission);

            Assert.NotNull(poi);
            Assert.Equal(-23.35, poi!.Lat, 4);
            Assert.Equal(-47.85, poi.Lon, 4);
        }

        [Fact]
        public void PointOfInterest_Sobrevoo_UsaPrimeiroPonto()
        {
            var mission = new Mission
            {
                SubId = "panoramico",
                OriginICAO = "SBMT",
                DestinationICAO = "SBMT",
                OverflyWaypoints = "P:Pico do Jaraguá@-23.45,-46.76,1.5,3000;P:Serra da Cantareira@-23.40,-46.63,1.5,3500"
            };

            var poi = MissionPinLayout.PointOfInterest(mission);

            Assert.NotNull(poi);
            Assert.Equal(-23.45, poi!.Lat, 4);
            Assert.Equal(-46.76, poi.Lon, 4);
        }

        [Fact]
        public void PointOfInterest_Aerolevantamento_UsaCentroDaArea()
        {
            var survey = new SurveyContractData
            {
                CenterLatitude = -23.0,
                CenterLongitude = -47.0,
                WidthNM = 4.0,
                LengthNM = 2.0,
                OrientationDeg = 35.0,
                RequiredLegs = 3
            };

            var mission = new Mission
            {
                SubId = "aerolevantamento",
                OriginICAO = "SDCO",
                DestinationICAO = "SDCO",
                ContractData = JsonSerializer.Serialize(survey)
            };

            var poi = MissionPinLayout.PointOfInterest(mission);

            Assert.NotNull(poi);
            Assert.Equal(-23.0, poi!.Lat, 3);
            Assert.Equal(-47.0, poi.Lon, 3);
        }

        [Fact]
        public void PointOfInterest_InstrucaoLocal_Nulo()
        {
            var mission = new Mission
            {
                SubId = "instrucao_local",
                OriginICAO = "SBMT",
                DestinationICAO = "SBMT"
            };

            Assert.Null(MissionPinLayout.PointOfInterest(mission));
        }

        [Fact]
        public void RouteDisplay_StolLocal_MostraPistaStolNoItinerario()
        {
            var stol = new StolContractData
            {
                StripIcao = "sdxf",
                Lat = -23.10,
                Lon = -47.20
            };
            var mission = new Mission
            {
                SubId = "instrucao_stol",
                OriginICAO = "SDAI",
                DestinationICAO = "SDAI",
                ContractData = JsonSerializer.Serialize(stol)
            };

            Assert.Equal(new[] { "SDXF" }, MissionPinLayout.ExtractStopIcaos(mission));
            Assert.Equal("SDAI ➔ SDXF ➔ SDAI", MissionPinLayout.RouteDisplay(mission));
        }

        [Theory]
        [InlineData("paraquedismo", "Salto")]
        [InlineData("aerolevantamento", "Levant.")]
        [InlineData("panoramico", "Panorâm.")]
        [InlineData("sar", "SAR")]
        [InlineData("pulverizacao", "Agríc.")]
        public void RouteDisplay_LocalComPontoOperacional_MostraRotuloDaOperacao(string subId, string expected)
        {
            var mission = new Mission
            {
                SubId = subId,
                OriginICAO = "SDAI",
                DestinationICAO = "SDAI",
                OverflyWaypoints = "P:Alvo@-23.45,-46.76,1.5,3000"
            };

            Assert.Equal($"SDAI (Local · {expected})", MissionPinLayout.RouteDisplay(mission));
        }

        [Fact]
        public void RouteDisplay_IdaEVoltaComEscala_MostraItinerarioCompleto()
        {
            var oneStop = new MultiStopContractData
            {
                Stops = new List<StopPoint> { new() { Icao = "sbjd", Lat = -23.18, Lon = -46.94 } }
            };
            var m1 = new Mission
            {
                SubId = "saude_familia",
                OriginICAO = "SDAI",
                DestinationICAO = "SDAI",
                ContractData = JsonSerializer.Serialize(oneStop)
            };
            Assert.Equal("SDAI ➔ SBJD ➔ SDAI", MissionPinLayout.RouteDisplay(m1));

            var twoStops = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SBJD", Lat = -23.18, Lon = -46.94 },
                    new() { Icao = "SDCO", Lat = -23.48, Lon = -47.49 }
                }
            };
            var m2 = new Mission
            {
                SubId = "navegacao_vfr",
                OriginICAO = "SDAI",
                DestinationICAO = "SDAI",
                ContractData = JsonSerializer.Serialize(twoStops)
            };
            Assert.Equal("SDAI ➔ SBJD ➔ SDCO ➔ SDAI", MissionPinLayout.RouteDisplay(m2));
        }

        [Fact]
        public void RouteDisplay_LocalComPontoESemPonto()
        {
            var skydive = new SkydiveContractData
            {
                DropZoneLatitude = -23.35,
                DropZoneLongitude = -47.85,
                TargetAltitudeAglFt = 10000,
                MaxDropSpeedKt = 90
            };
            var mLocalComPonto = new Mission
            {
                SubId = "paraquedismo",
                OriginICAO = "SDAI",
                DestinationICAO = "SDAI",
                ContractData = JsonSerializer.Serialize(skydive)
            };
            Assert.Equal("SDAI (Local · Salto)", MissionPinLayout.RouteDisplay(mLocalComPonto));

            var mLocalSemPonto = new Mission
            {
                SubId = "instrucao_local",
                OriginICAO = "SDAI",
                DestinationICAO = "SDAI"
            };
            Assert.Equal("SDAI (Local)", MissionPinLayout.RouteDisplay(mLocalSemPonto));
        }

        [Fact]
        public void RouteDisplay_PontoAPonto()
        {
            var m = new Mission
            {
                SubId = "malotes",
                OriginICAO = "sdai",
                DestinationICAO = "sbjd"
            };
            Assert.Equal("SDAI ➔ SBJD", MissionPinLayout.RouteDisplay(m));
        }

        [Theory]
        [InlineData(null, "SBCA")]
        [InlineData("", "SBCA")]
        [InlineData("SBCA", "SBCA")]
        [InlineData("SSXX", "SSXX")]
        public void RouteDisplay_DestinoUsaSoOCodigoDoSimulador(string? simIdent, string expected)
        {
            var m = new Mission
            {
                SubId = "malotes",
                OriginICAO = "SBMT",
                DestinationICAO = "SBCA",
                DestinationMsfsIdent = simIdent
            };
            Assert.Equal($"SBMT ➔ {expected}", MissionPinLayout.RouteDisplay(m));
            Assert.Equal(expected, m.DestinationDisplayIdent);
        }
    }
}
