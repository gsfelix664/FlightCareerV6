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
        [InlineData("panoramico", null, MissionPinGroup.Turismo)]
        [InlineData("ferry_permit", null, MissionPinGroup.Translado)]
        [InlineData("demo_flight", null, MissionPinGroup.Passageiros)]
        [InlineData("circuito_tgl", null, MissionPinGroup.Instrucao)]
        [InlineData("sar", null, MissionPinGroup.TrabalhoAereo)]
        [InlineData("malotes", null, MissionPinGroup.Carga)]
        [InlineData("orgaos", null, MissionPinGroup.Passageiros)]
        [InlineData(null, "Carga", MissionPinGroup.Carga)]
        public void GroupOf_PorSubId(string? subId, string? legacyType, MissionPinGroup expected)
        {
            var mission = new Mission
            {
                SubId = subId,
                MissionCategoryType = legacyType ?? string.Empty
            };

            Assert.Equal(expected, MissionPinLayout.GroupOf(mission));
        }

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
        public void Place_NaoLocal_NoAeroporto()
        {
            var mission = new Mission
            {
                SubId = "malotes",
                OriginICAO = "SBMT",
                DestinationICAO = "SBJD",
                OverflyWaypoints = "P:Ponto VFR@-23.30,-46.80,1.5,3000"
            };

            var placements = MissionPinLayout.Place(new[]
            {
                new MissionPinInput("k1", mission, -23.18, -46.94)
            });

            var p = Assert.Single(placements);
            Assert.Equal("k1", p.Key);
            Assert.Equal(MissionPinGroup.Carga, p.Group);
            Assert.Equal(-23.18, p.Lat, 4);
            Assert.Equal(-46.94, p.Lon, 4);
            Assert.False(p.IsLocal);
            Assert.False(p.HasOwnPoint);
        }

        [Fact]
        public void Place_LocalComPonto_NoPonto()
        {
            var mission = new Mission
            {
                SubId = "panoramico",
                OriginICAO = "SBMT",
                DestinationICAO = "SBMT",
                OverflyWaypoints = "P:Represa@-23.70,-46.70,1.5,3000"
            };

            var placements = MissionPinLayout.Place(new[]
            {
                new MissionPinInput("k2", mission, -23.51, -46.63)
            });

            var p = Assert.Single(placements);
            Assert.Equal(MissionPinGroup.Turismo, p.Group);
            Assert.Equal(-23.70, p.Lat, 4);
            Assert.Equal(-46.70, p.Lon, 4);
            Assert.True(p.IsLocal);
            Assert.True(p.HasOwnPoint);
        }

        [Fact]
        public void Place_LocalSemPonto_NoAeroporto()
        {
            var mission = new Mission
            {
                SubId = "circuito_tgl",
                OriginICAO = "SBMT",
                DestinationICAO = "SBMT"
            };

            var placements = MissionPinLayout.Place(new[]
            {
                new MissionPinInput("k3", mission, -23.51, -46.63)
            });

            var p = Assert.Single(placements);
            Assert.Equal(MissionPinGroup.Instrucao, p.Group);
            Assert.Equal(-23.51, p.Lat, 4);
            Assert.Equal(-46.63, p.Lon, 4);
            Assert.True(p.IsLocal);
            Assert.False(p.HasOwnPoint);
        }

        [Fact]
        public void Place_SemCoordenadasESemPonto_FicaFora()
        {
            var mission = new Mission
            {
                SubId = "circuito_tgl",
                OriginICAO = "SBMT",
                DestinationICAO = "SBMT"
            };

            var placements = MissionPinLayout.Place(new[]
            {
                new MissionPinInput("k4", mission, 0, 0)
            });

            Assert.Empty(placements);
        }

        [Fact]
        public void Cluster_Perto_Agrupa_CentroideCorreto()
        {
            var pins = new[]
            {
                new ScreenPin(0, 0, 0),
                new ScreenPin(1, 10, 0),
                new ScreenPin(2, 200, 0)
            };

            var clusters = MissionPinLayout.Cluster(pins);

            Assert.Equal(2, clusters.Count);

            Assert.Equal(new[] { 0, 1 }, clusters[0].Members);
            Assert.Equal(5.0, clusters[0].X, 4);
            Assert.Equal(0.0, clusters[0].Y, 4);

            Assert.Equal(new[] { 2 }, clusters[1].Members);
            Assert.Equal(200.0, clusters[1].X, 4);
            Assert.Equal(0.0, clusters[1].Y, 4);
        }

        [Fact]
        public void PinLabel_NaoLocal_UsaDestino()
        {
            var mission = new Mission
            {
                SubId = "malotes",
                OriginICAO = "sdai",
                DestinationICAO = " sbjd "
            };

            Assert.Equal("SBJD", MissionPinLayout.PinLabel(mission));
        }

        [Fact]
        public void PinLabel_IdaEVoltaUmaEscala_MostraEscalaComRetorno()
        {
            var contract = new MultiStopContractData
            {
                Stops = new List<StopPoint> { new() { Icao = "sbjd", Lat = -23.18, Lon = -46.94 } }
            };
            var mission = new Mission
            {
                SubId = "saude_familia",
                OriginICAO = "SDAI",
                DestinationICAO = "SDAI",
                ContractData = JsonSerializer.Serialize(contract)
            };

            Assert.Equal("SBJD ↺", MissionPinLayout.PinLabel(mission, hasOwnPoint: true));
        }

        [Fact]
        public void PinLabel_IdaEVoltaMultiEscalas_MostraPrimeiraMaisContagem()
        {
            var contract = new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SBJD", Lat = -23.18, Lon = -46.94 },
                    new() { Icao = "SDCO", Lat = -23.48, Lon = -47.49 }
                }
            };
            var mission = new Mission
            {
                SubId = "navegacao_vfr",
                OriginICAO = "SDAI",
                DestinationICAO = "SDAI",
                ContractData = JsonSerializer.Serialize(contract)
            };

            Assert.Equal("SBJD +1 ↺", MissionPinLayout.PinLabel(mission, hasOwnPoint: true));
        }

        [Fact]
        public void PinLabel_StolLocal_MostraPistaStolComRetorno()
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

            Assert.Equal("SDXF ↺", MissionPinLayout.PinLabel(mission, hasOwnPoint: true));
        }

        [Theory]
        [InlineData("paraquedismo", "Salto")]
        [InlineData("aerolevantamento", "Levant.")]
        [InlineData("panoramico", "Panorâm.")]
        [InlineData("sar", "SAR")]
        [InlineData("pulverizacao", "Agríc.")]
        public void PinLabel_LocalComPontoOperacional_MostraOperacaoNaoOrigem(string subId, string expected)
        {
            var mission = new Mission
            {
                SubId = subId,
                OriginICAO = "SDAI",
                DestinationICAO = "SDAI"
            };

            string label = MissionPinLayout.PinLabel(mission, hasOwnPoint: true);
            Assert.Equal(expected, label);
            Assert.DoesNotContain("SDAI", label);
        }

        [Fact]
        public void PinLabel_LocalSemPonto_MostraOrigemComRetorno()
        {
            var mission = new Mission
            {
                SubId = "circuito_tgl",
                OriginICAO = "sdai",
                DestinationICAO = "SDAI"
            };

            Assert.Equal("SDAI ↺", MissionPinLayout.PinLabel(mission, hasOwnPoint: false));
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

        [Fact]
        public void ClusterLabel_MesmoAerodromo_MostraIcaoEContagem()
        {
            Assert.Equal("SDAI · 4", MissionPinLayout.ClusterLabel(new[] { "sdai", "SDAI", "SDAI", "SDAI" }, samePoint: true));
        }

        [Fact]
        public void ClusterLabel_AerodromosDiferentes_MostraColchetes()
        {
            Assert.Equal("[ 3 ]", MissionPinLayout.ClusterLabel(new[] { "SDAI", "SBJD", "SDCO" }, samePoint: false));
            Assert.Equal("[ 2 ]", MissionPinLayout.ClusterLabel(new[] { "SDAI", "SBJD" }, samePoint: true));
        }
    }
}
