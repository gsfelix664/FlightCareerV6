using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FlightCareer.Application.Interfaces;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Career;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Infrastructure.Services;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class MissionGeneratorLocalTests
    {
        private static Airport CreateOriginAirport(string icao = "SBJD", double lat = -23.18, double lon = -46.94)
        {
            return new Airport
            {
                ICAO = icao,
                Name = "Aeroporto Estadual de Jundiaí",
                City = "Jundiaí",
                Country = "BR",
                Tier = 2,
                Latitude = lat,
                Longitude = lon,
                ElevationFt = 2484
            };
        }

        private static MissionDefinition GetSubConfig(string id)
        {
            return MissionCatalog.Shared.Get(id)
                ?? MissionCatalog.Shared.Missions.Values.FirstOrDefault(m => m.LegacyCodes.Contains(id, StringComparer.OrdinalIgnoreCase))
                ?? new MissionDefinition { Id = id, Name = "Test Sub" };
        }

        [Fact]
        public void Subtype341_LocalInstruction_GeneratesProperAreaAndTgl()
        {
            var origin = CreateOriginAirport();
            var sub = GetSubConfig("instrucao_local");
            var rng = new Random(42);

            var mission = MissionGenerator.CreateLocalInstructionMissionSync(
                origin, sub, rng, DateTime.UtcNow);

            Assert.Equal("instrucao_local", mission.SubId);
            Assert.Equal(origin.ICAO, mission.OriginICAO);
            Assert.Equal(origin.ICAO, mission.DestinationICAO);
            Assert.InRange(mission.RequiredTouchAndGoes, 1, 2);
            Assert.False(string.IsNullOrWhiteSpace(mission.OverflyWaypoints));
            Assert.StartsWith("P:Área de instrução", mission.OverflyWaypoints);

            // Confere formatação sem marcadores soltos
            Assert.DoesNotMatch(@"\{[a-zA-Z0-9_]+\}", mission.Title);
            Assert.DoesNotMatch(@"\{[a-zA-Z0-9_]+\}", mission.Description);
        }

        [Fact]
        public void LocalInstruction_Tgl_EntreUmEDois()
        {
            var origin = CreateOriginAirport();
            var sub = GetSubConfig("instrucao_local");

            for (int seed = 1; seed <= 50; seed++)
            {
                var rng = new Random(seed);
                var mission = MissionGenerator.CreateLocalInstructionMissionSync(origin, sub, rng, DateTime.UtcNow);

                Assert.InRange(mission.RequiredTouchAndGoes, 1, 2);

                var waypoints = OverflyWaypointCodec.Parse(mission.OverflyWaypoints);
                Assert.Single(waypoints);
                var wp = waypoints[0];

                Assert.True(wp.MinAglFt >= 2500 && wp.MinAglFt <= 3500);
                Assert.True(wp.MaxAglFt >= 3500 && wp.MaxAglFt <= 4500);
                Assert.True(wp.MinAglFt < wp.MaxAglFt);
                Assert.Equal(2500.0, wp.RefElevationFt);

                double minMsl = wp.RefElevationFt!.Value + wp.MinAglFt;
                double maxMsl = wp.RefElevationFt!.Value + wp.MaxAglFt;
                var ptBr = new System.Globalization.CultureInfo("pt-BR");
                string expectedBand = string.Format(ptBr, "{0:N0} a {1:N0} ft MSL", minMsl, maxMsl);

                Assert.True(
                    mission.Description.Contains(expectedBand),
                    $"Descrição deveria conter faixa MSL '{expectedBand}'. Desc: {mission.Description}");
            }
        }

        [Fact]
        public void Subtype343_Checkride_RequiresExaminerAndSimulatedFailure()
        {
            var origin = CreateOriginAirport();
            var sub = GetSubConfig("voo_de_cheque");
            var rng = new Random(100);

            var mission = MissionGenerator.CreateCheckrideMissionSync(
                origin, sub, rng, DateTime.UtcNow);

            Assert.True(mission.SubId == "cheque" || mission.SubId == "voo_de_cheque");
            Assert.Equal(origin.ICAO, mission.OriginICAO);
            Assert.Equal(origin.ICAO, mission.DestinationICAO);
            Assert.Equal(1, mission.PassengerCount);
            Assert.Equal(2, mission.RequiredTouchAndGoes);

            var combinedText = (mission.Title + " " + mission.Description).ToLowerInvariant();
            Assert.True(combinedText.Contains("cheque") || combinedText.Contains("examinador") || combinedText.Contains("pane") || combinedText.Contains("simulad"));
            Assert.DoesNotMatch(@"\{[a-zA-Z0-9_]+\}", mission.Title);
            Assert.DoesNotMatch(@"\{[a-zA-Z0-9_]+\}", mission.Description);
        }

        [Fact]
        public void Subtype351_ScenicTour_WithPois_UsesPois_WithoutPois_ReturnsNull()
        {
            var origin = CreateOriginAirport();
            var sub = GetSubConfig("voo_panoramico");
            var rng = new Random(200);

            // Mock com 3 POIs a ~10, ~15 e ~20 NM da origem (-23.18, -46.94)
            var mockPois = new List<TouristPoiInfo>
            {
                new("poi1", "Parque da Cidade", -23.01, -46.94, "parque", "BR", 80),
                new("poi2", "Serra do Japi", -23.18, -46.67, "parque_nacional", "BR", 90),
                new("poi3", "Represa Municipal", -23.51, -46.94, "lago", "BR", 70)
            };
            var placesWithPois = PlacesDataService.FromData(dropZones: null, trainingAerodromes: null, pois: mockPois);

            var missionWithPois = MissionGenerator.CreateScenicTourMissionSync(
                origin, sub, rng, DateTime.UtcNow, placesService: placesWithPois);

            Assert.NotNull(missionWithPois);
            Assert.Contains("P:", missionWithPois!.OverflyWaypoints);
            var parsed = OverflyWaypointCodec.Parse(missionWithPois.OverflyWaypoints);
            Assert.InRange(parsed.Count, 2, 3);

            // Sem POIs -> retorna null (para fazer fallback aos aeródromos no gerador principal)
            var placesEmpty = PlacesDataService.FromData(dropZones: null, trainingAerodromes: null, pois: Array.Empty<TouristPoiInfo>());
            var missionEmpty = MissionGenerator.CreateScenicTourMissionSync(
                origin, sub, rng, DateTime.UtcNow, placesService: placesEmpty);
            Assert.Null(missionEmpty);
        }

        [Fact]
        public void Subtype361_Survey_WithInfrastructurePoi_CentersOnPoi()
        {
            var origin = CreateOriginAirport();
            var sub = GetSubConfig("aerolevantamento");
            var rng = new Random(300);

            var mockPois = new List<TouristPoiInfo>
            {
                new("bar1", "Usina Hidrelétrica de Porto Primavera", -22.50, -52.90, "barragem", "BR", 100)
            };
            // Coloca a origem a ~10 NM da barragem (faixa 5 a 25 NM)
            var originNearDam = CreateOriginAirport("SBNP", -22.35, -52.85);
            var places = PlacesDataService.FromData(dropZones: null, trainingAerodromes: null, pois: mockPois);

            var mission = MissionGenerator.CreateSurveyMissionSync(
                originNearDam, sub, rng, DateTime.UtcNow, placesService: places);

            Assert.Equal("aerolevantamento", mission.SubId);
            Assert.NotNull(mission.ContractData);

            var contract = JsonSerializer.Deserialize<SurveyContractData>(mission.ContractData);
            Assert.NotNull(contract);
            // Deve estar centralizado no POI da barragem
            Assert.Equal(-22.50, contract!.CenterLatitude, 3);
            Assert.Equal(-52.90, contract.CenterLongitude, 3);
            Assert.Contains("barragem", mission.Description.ToLowerInvariant());
        }

        [Fact]
        public void Subtype362_Skydive_WithDropZone_UsesDzCoordinatesAndName()
        {
            var origin = CreateOriginAirport("SDTI", -23.28, -47.67); // Boituva
            var sub = GetSubConfig("paraquedismo");
            var rng = new Random(400);

            var mockDzs = new List<DropZoneInfo>
            {
                new("SDTI", "Boituva Parachuting Center", "BR", "Centro Nacional de Paraquedismo", -23.295, -47.685)
            };
            var places = PlacesDataService.FromData(dropZones: mockDzs, trainingAerodromes: null, pois: null);

            var mission = MissionGenerator.CreateSkydiveMissionSync(
                origin, sub, rng, DateTime.UtcNow, 25.0, placesService: places, engineClass: "turboprop");

            Assert.Equal("paraquedismo", mission.SubId);
            Assert.NotNull(mission.ContractData);

            var contract = JsonSerializer.Deserialize<SkydiveContractData>(mission.ContractData);
            Assert.NotNull(contract);
            Assert.Equal(-23.295, contract!.DropZoneLatitude, 3);
            Assert.Equal(-47.685, contract.DropZoneLongitude, 3);
            Assert.InRange(contract.TargetAltitudeAglFt, 12000, 14500); // turboprop: 12k-14k
            Assert.Contains("Centro Nacional de Paraquedismo", mission.Description);
        }

        [Fact]
        public void MissionGenerator_DropZoneWeightSkew_GeneratesRoughly80PercentSkydive()
        {
            var origin = CreateOriginAirport("SDTI", -23.28, -47.67);
            var mockDzs = new List<DropZoneInfo>
            {
                new("SDTI", "Boituva", "BR", "DZ Boituva", -23.28, -47.67)
            };
            var places = PlacesDataService.FromData(dropZones: mockDzs, trainingAerodromes: null, pois: null);

            var allAirports = new List<Airport> { origin };
            var rng = new Random(777);

            int skydiveCount = 0;
            int surveyCount = 0;

            for (int i = 0; i < 500; i++)
            {
                var missions = MissionGenerator.GenerateMissionsInMemory(
                    currentAirport: origin,
                    allAirports: allAirports,
                    hubService: null,
                    random: rng,
                    referenceTime: DateTime.UtcNow,
                    countOverride: 15,
                    placesService: places);

                foreach (var m in missions)
                {
                    if (m.SubId == "paraquedismo") skydiveCount++;
                    else if (m.SubId == "aerolevantamento") surveyCount++;
                }
            }

            int totalSae = skydiveCount + surveyCount;
            Assert.True(totalSae > 0, "Deveria ter gerado contratos SAE (3.6.x)");

            double skydiveRatio = (double)skydiveCount / totalSae;
            // Proporção com tag zona_salto (x10) vs aerolevantamento (x1): [0.70, 0.98].
            Assert.InRange(skydiveRatio, 0.70, 0.98);
        }

        [Fact]
        public void Subtype351_ScenicTour_WithCuratedAerodrome_UsesCuratedPointsAndAttributes()
        {
            var origin = CreateOriginAirport("SBJR", -22.98, -43.37);
            var sub = GetSubConfig("3.5.1");
            var rng = new Random(555);

            var mockPoints = new List<ScenicPoint>
            {
                new("Cristo Redentor", -22.95192, -43.21046),
                new("Pão de Açúcar", -22.94944, -43.15667),
                new("Lagoa Rodrigo de Freitas", -22.97111, -43.21167),
                new("Copacabana", -22.96703, -43.1807),
                new("Ipanema", -22.98382, -43.20453)
            };

            var mockScenic = new List<ScenicAerodromeInfo>
            {
                new("SBJR", "Passeios aéreos do Rio de Janeiro", "BR", "Corredores visuais dedicados (REA) sobre a Baía.", mockPoints)
            };

            var places = PlacesDataService.FromData(dropZones: null, trainingAerodromes: null, pois: null, scenicAerodromes: mockScenic);

            var mission = MissionGenerator.CreateScenicTourMissionSync(
                origin, sub, rng, DateTime.UtcNow, placesService: places);

            Assert.NotNull(mission);
            Assert.True(mission!.SubId == "panoramico" || mission.SubId == "voo_panoramico");
            Assert.Equal(origin.ICAO, mission.OriginICAO);
            Assert.Equal(origin.ICAO, mission.DestinationICAO);

            var parsedWaypoints = OverflyWaypointCodec.Parse(mission.OverflyWaypoints);
            Assert.InRange(parsedWaypoints.Count, 2, 4);

            var pointNames = mockPoints.Select(p => OverflyWaypointCodec.SanitizeName(p.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var wp in parsedWaypoints)
            {
                Assert.Contains(wp.Ident, pointNames);
                Assert.Equal(1.5, wp.RadiusNm);
                Assert.Equal(3000, wp.MaxAglFt);
            }

            Assert.DoesNotMatch(@"\{[a-zA-Z0-9_]+\}", mission.Title);
            Assert.DoesNotMatch(@"\{[a-zA-Z0-9_]+\}", mission.Description);
        }

        [Fact]
        public void Subtype351_ScenicTour_NonCuratedAerodrome_UsesTouristPois()
        {
            var origin = CreateOriginAirport("SBJD", -23.18, -46.94);
            var sub = GetSubConfig("voo_panoramico");
            var rng = new Random(666);

            var mockPois = new List<TouristPoiInfo>
            {
                new("poi1", "Parque da Cidade", -23.01, -46.94, "parque", "BR", 80),
                new("poi2", "Serra do Japi", -23.18, -46.67, "parque_nacional", "BR", 90),
                new("poi3", "Represa Municipal", -23.51, -46.94, "lago", "BR", 70)
            };

            var mockScenic = new List<ScenicAerodromeInfo>
            {
                new("SBJR", "Rio Panorâmico", "BR", "Nota", new List<ScenicPoint> { new("Cristo", -22.95, -43.21) })
            };

            var places = PlacesDataService.FromData(dropZones: null, trainingAerodromes: null, pois: mockPois, scenicAerodromes: mockScenic);

            var mission = MissionGenerator.CreateScenicTourMissionSync(
                origin, sub, rng, DateTime.UtcNow, placesService: places);

            Assert.NotNull(mission);
            var parsed = OverflyWaypointCodec.Parse(mission!.OverflyWaypoints);
            Assert.InRange(parsed.Count, 2, 3);
            Assert.All(parsed, wp => Assert.Contains(wp.Ident, mockPois.Select(p => p.Name)));
        }

        [Fact]
        public void MissionGenerator_CuratedScenicAerodrome_WeightsAndGeneratesRoughly70PercentScenicTour()
        {
            var origin = CreateOriginAirport("SBJR", -22.98, -43.37);
            var mockPoints = new List<ScenicPoint>
            {
                new("Cristo Redentor", -22.95192, -43.21046),
                new("Pão de Açúcar", -22.94944, -43.15667),
                new("Copacabana", -22.96703, -43.1807)
            };
            var mockScenic = new List<ScenicAerodromeInfo>
            {
                new("SBJR", "Rio Scenic", "BR", "Nota", mockPoints)
            };

            var places = PlacesDataService.FromData(dropZones: null, trainingAerodromes: null, pois: null, scenicAerodromes: mockScenic);
            var allAirports = new List<Airport> { origin };
            var rng = new Random(888);

            int scenicTourCount = 0;
            int otherClubCount = 0;

            for (int i = 0; i < 500; i++)
            {
                var missions = MissionGenerator.GenerateMissionsInMemory(
                    currentAirport: origin,
                    allAirports: allAirports,
                    hubService: null,
                    random: rng,
                    referenceTime: DateTime.UtcNow,
                    countOverride: 15,
                    placesService: places);

                foreach (var m in missions)
                {
                    if (m.SubId == "voo_panoramico" || m.SubId == "panoramico") scenicTourCount++;
                    else if (m.SubId == "circuito_tgl" || m.SubId == "translado_basico" || m.SubId == "ferry_posicionamento") otherClubCount++;
                }
            }

            int totalClub = scenicTourCount + otherClubCount;
            Assert.True(totalClub > 0, "Deveria ter gerado missões do Aeroclube (3.5.x)");

            double scenicRatio = (double)scenicTourCount / totalClub;
            // Proporção esperada: panoramico (x8 com tag turistico_curado:base) vs outras [0.40, 0.95].
            Assert.InRange(scenicRatio, 0.40, 0.95);
        }

        [Fact]
        public void CuratedScenicAerodrome_RecebeTagTuristicoCuradoBase_EAumentaPesoDePanoramico()
        {
            // Aeródromo Tier 1 sem etiquetas de turismo nativas
            var origin = new Airport
            {
                ICAO = "TEST_SCENIC",
                Name = "Aeroporto Teste",
                Tier = 1,
                Latitude = -25.59,
                Longitude = -54.58
            };

            var mockScenic = new List<ScenicAerodromeInfo>
            {
                new("TEST_SCENIC", "Panorâmica Teste", "BR", "Ponto turístico", new List<ScenicPoint>
                {
                    new("Ponto 1", -25.69, -54.43),
                    new("Ponto 2", -25.04, -54.45)
                }, Role: "panoramico")
            };

            var places = PlacesDataService.FromData(dropZones: null, trainingAerodromes: null, pois: null, scenicAerodromes: mockScenic);
            var baseTags = AirportProfileCatalog.Shared.TagsFor(origin.ICAO);
            var augmentedTags = MissionBoardCore.AugmentOriginTags(origin, baseTags, places);

            Assert.Contains("turistico_curado:base", augmentedTags);

            var defPanoramico = MissionCatalog.Shared.Get("panoramico");
            Assert.NotNull(defPanoramico);

            double weightSemCurado = MissionWeighting.OriginWeight(defPanoramico!, origin.Tier, baseTags);
            double weightComCurado = MissionWeighting.OriginWeight(defPanoramico!, origin.Tier, augmentedTags);

            Assert.True(weightComCurado > weightSemCurado, $"Peso com curado ({weightComCurado}) deve ser maior que sem curado ({weightSemCurado})");
            Assert.Equal(weightSemCurado * 8.0, weightComCurado);
        }

        [Fact]
        public void MissionBoard_CircuitoTgl_Entre1e3()
        {
            var origin = CreateOriginAirport("SBSJ", -23.2289, -45.8625);
            var def = GetSubConfig("circuito_tgl");
            var candidates = Array.Empty<AirportCandidate>();
            var originTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "aeroclube" };
            var runway = new Runway { AirportIdent = "SBSJ", LengthFt = 8779, WidthFt = 148, Surface = "Asphalt" };
            var seenCounts = new HashSet<int>();

            for (int seed = 1; seed <= 60; seed++)
            {
                var rng = new Random(seed);
                var mission = MissionBoardCore.CreateSingleMission(
                    origin,
                    def,
                    candidates,
                    originTags,
                    _ => new HashSet<string>(),
                    rng,
                    new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc),
                    originRunway: runway);

                Assert.NotNull(mission);
                Assert.InRange(mission!.RequiredTouchAndGoes, 1, 3);
                seenCounts.Add(mission.RequiredTouchAndGoes);
                Assert.Equal($"Circuito de Tráfego ({mission.RequiredTouchAndGoes} TGL)", mission.Title);
                if (mission.RequiredTouchAndGoes == 1)
                {
                    Assert.Contains("1 toque e arremetida (TGL) seguido", mission.Description);
                }
                else
                {
                    Assert.Contains($"{mission.RequiredTouchAndGoes} toques e arremetidas (TGL) seguidos", mission.Description);
                }
            }

            Assert.Equal(new[] { 1, 2, 3 }, seenCounts.OrderBy(x => x).ToArray());
        }

        [Fact]
        public void ScenicTour_Curado_CadaPontoUsaRefDoAerodromoMaisProximo()
        {
            var origin = new Airport
            {
                ICAO = "SBBA",
                Name = "Origem Baixa",
                Country = "BR",
                Tier = 2,
                Latitude = -23.00,
                Longitude = -46.00,
                ElevationFt = 10
            };
            var highAirport = new Airport
            {
                ICAO = "SBAL",
                Name = "Aeroporto Alto",
                Country = "BR",
                Tier = 2,
                Latitude = -23.30,
                Longitude = -46.00,
                ElevationFt = 2910
            };

            var mockPoints = new List<ScenicPoint>
            {
                new("Ponto Baixo", -23.02, -46.00),
                new("Ponto Alto", -23.29, -46.00)
            };
            var mockScenic = new List<ScenicAerodromeInfo>
            {
                new("SBBA", "Circuito Serra e Vale", "BR", "Nota do circuito.", mockPoints)
            };
            var places = PlacesDataService.FromData(dropZones: null, trainingAerodromes: null, pois: null, scenicAerodromes: mockScenic);
            var sub = GetSubConfig("panoramico");
            var emptyCatalog = new MissionTextCatalog(new Dictionary<string, List<MissionTextVariant>>());

            var missionFallback = MissionGenerator.CreateScenicTourMissionSync(
                origin, sub, new Random(10), DateTime.UtcNow,
                placesService: places, textCatalog: emptyCatalog, referenceAirports: new[] { highAirport });

            Assert.NotNull(missionFallback);
            var parsed = OverflyWaypointCodec.Parse(missionFallback!.OverflyWaypoints);
            Assert.Equal(2, parsed.Count);

            var wpLow = parsed.Single(w => w.Ident == "Ponto Baixo");
            var wpHigh = parsed.Single(w => w.Ident == "Ponto Alto");
            Assert.Equal(100.0, wpLow.RefElevationFt);
            Assert.Equal(3000.0, wpHigh.RefElevationFt);
            Assert.All(parsed, w =>
            {
                Assert.Equal(1.5, w.RadiusNm);
                Assert.Equal(3000.0, w.MaxAglFt);
                Assert.Equal(0.0, w.MinAglFt);
            });

            Assert.DoesNotContain("3.000 ft AGL", missionFallback.Description);
            Assert.Contains("no máximo 3.000 ft acima do aeródromo mais próximo de cada ponto", missionFallback.Description);

            // Também confere variantes do catálogo padrão
            var missionCatalog = MissionGenerator.CreateScenicTourMissionSync(
                origin, sub, new Random(1), DateTime.UtcNow,
                placesService: places, referenceAirports: new[] { highAirport });
            Assert.NotNull(missionCatalog);
            Assert.DoesNotContain("3.000 ft AGL", missionCatalog!.Description);
        }

        [Fact]
        public void ScenicTour_LegadoPois_CadaPontoUsaRefDoAerodromoMaisProximo()
        {
            var origin = new Airport
            {
                ICAO = "SBLW",
                Name = "Origem Baixa",
                Country = "BR",
                Tier = 2,
                Latitude = -23.00,
                Longitude = -46.00,
                ElevationFt = 10
            };
            var highAirport = new Airport
            {
                ICAO = "SBHI",
                Name = "Aeroporto Alto",
                Country = "BR",
                Tier = 2,
                Latitude = -23.35,
                Longitude = -46.00,
                ElevationFt = 2450
            };

            var mockPois = new List<TouristPoiInfo>
            {
                new("poi1", "Lago da Baixada", -23.10, -46.00, "lago", "BR", 80),
                new("poi2", "Pico da Serra", -23.34, -46.00, "parque_nacional", "BR", 90)
            };
            var places = PlacesDataService.FromData(dropZones: null, trainingAerodromes: null, pois: mockPois);
            var sub = GetSubConfig("voo_panoramico");
            var emptyCatalog = new MissionTextCatalog(new Dictionary<string, List<MissionTextVariant>>());

            var mission = MissionGenerator.CreateScenicTourMissionSync(
                origin, sub, new Random(15), DateTime.UtcNow,
                placesService: places, textCatalog: emptyCatalog, referenceAirports: new[] { highAirport });

            Assert.NotNull(mission);
            var parsed = OverflyWaypointCodec.Parse(mission!.OverflyWaypoints);
            Assert.Equal(2, parsed.Count);

            var wpLow = parsed.Single(w => w.Ident == "Lago da Baixada");
            var wpHigh = parsed.Single(w => w.Ident == "Pico da Serra");
            Assert.Equal(100.0, wpLow.RefElevationFt);
            Assert.Equal(2500.0, wpHigh.RefElevationFt);
            Assert.DoesNotContain("3.000 ft AGL", mission.Description);
            Assert.Contains("no máximo 3.000 ft acima do aeródromo mais próximo de cada ponto", mission.Description);
        }
    }
}
