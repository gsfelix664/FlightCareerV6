using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Career;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class InstructionDistTests
    {
        private static AirportCandidate MakeCandidate(
            string icao,
            double lat,
            double lon,
            int tier,
            int runwayFt,
            string surface = "ASPH",
            string country = "Brazil",
            int elev = 2000,
            bool hasTower = false)
        {
            var airport = new Airport
            {
                ICAO = icao,
                Name = icao,
                Country = country,
                Tier = tier,
                Latitude = lat,
                Longitude = lon,
                ElevationFt = elev,
                HasTower = hasTower
            };
            var runway = new Runway
            {
                AirportIdent = icao,
                LengthFt = runwayFt,
                Surface = surface
            };
            return new AirportCandidate(airport, runway);
        }

        private static Airport CreateSbmtOrigin() => new()
        {
            ICAO = "SBMT",
            Name = "Campo de Marte",
            Country = "Brazil",
            Tier = 2,
            Latitude = -23.50667,
            Longitude = -46.63389,
            ElevationFt = 2369,
            HasTower = true
        };

        private static AirportCandidate CreateSdtbCandidate() =>
            MakeCandidate("SDTB", -23.12833, -46.57472, tier: 4, runwayFt: 3777, surface: "Dirt", elev: 2497, hasTower: false);

        [Fact]
        public void InstructionDestinations_Tier4PistaCurta_Inelegivel()
        {
            var origin = CreateSbmtOrigin();
            var rule = new MissionDestinationRule
            {
                Country = "same",
                Tiers = new List<int> { 3, 4 },
                MinRunwayFtByTier = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["4"] = 2500 }
            };
            var shortTier4 = MakeCandidate("SHRT", -23.20, -46.60, tier: 4, runwayFt: 2000, surface: "Dirt");

            Assert.False(InstructionDestinations.IsInstructionDestinationEligible(origin, shortTier4, rule));
        }

        [Fact]
        public void InstructionDestinations_Tier4Pista2500_Elegivel()
        {
            var origin = CreateSbmtOrigin();
            var rule = new MissionDestinationRule
            {
                Country = "same",
                Tiers = new List<int> { 3, 4 },
                MinRunwayFtByTier = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["4"] = 2500 }
            };
            var okTier4 = MakeCandidate("OK25", -23.20, -46.60, tier: 4, runwayFt: 2500, surface: "Dirt");

            Assert.True(InstructionDestinations.IsInstructionDestinationEligible(origin, okTier4, rule));
        }

        [Fact]
        public void Cheque_OutAndBack_SBMT_PodeEscolherSDTB()
        {
            var origin = CreateSbmtOrigin();
            var originRunway = new Runway { AirportIdent = "SBMT", LengthFt = 5249, Surface = "Asphalt" };
            var sdtb = CreateSdtbCandidate();
            var tier3Far = MakeCandidate("T350", -23.50667 + (50.0 / 60.0), -46.63389, tier: 3, runwayFt: 4500, surface: "ASPH");
            var candidates = new List<AirportCandidate>
            {
                new(origin, originRunway),
                sdtb,
                tier3Far
            };

            var def = MissionCatalog.Shared.Get("cheque")!;
            var originTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "instrucao" };
            bool sawSdtbOutAndBack = false;

            for (int seed = 1; seed <= 120; seed++)
            {
                var mission = MissionBoardCore.CreateSingleMission(
                    origin, def, candidates, originTags, _ => new HashSet<string>(), new Random(seed), DateTime.UtcNow, originRunway: originRunway);

                Assert.NotNull(mission);
                if (!string.IsNullOrEmpty(mission!.ContractData))
                {
                    var contract = JsonSerializer.Deserialize<MultiStopContractData>(mission.ContractData);
                    Assert.NotNull(contract);
                    Assert.Single(contract!.Stops);
                    Assert.Equal("full_stop", contract.StopMode);

                    var stop = contract.Stops[0];
                    double legDist = MissionGenerator.CalculateDistance(origin.Latitude, origin.Longitude, stop.Lat, stop.Lon);
                    Assert.InRange(legDist, 15.0, 30.0);
                    Assert.InRange(mission.DistanceNM, 30.0, 60.0);
                    Assert.NotEqual("T350", stop.Icao);
                    Assert.DoesNotContain("{", mission.Title);
                    Assert.DoesNotContain("{", mission.Description);

                    if (stop.Icao == "SDTB")
                    {
                        sawSdtbOutAndBack = true;
                        Assert.Contains("SDTB", mission.Title + " " + mission.Description);
                    }
                }
            }

            Assert.True(sawSdtbOutAndBack, "Esperava ao menos um cheque out_and_back escolhendo SDTB a partir de SBMT.");

            // Sem destino em 15-30 NM, o ramo checkride cai no cheque em área normal (2 TGL)
            var outOfRangeOnly = new List<AirportCandidate> { new(origin, originRunway), tier3Far };
            for (int seed = 1; seed <= 30; seed++)
            {
                var fallbackMission = MissionBoardCore.CreateSingleMission(
                    origin, def, outOfRangeOnly, originTags, _ => new HashSet<string>(), new Random(seed), DateTime.UtcNow, originRunway: originRunway);
                Assert.NotNull(fallbackMission);
                Assert.Null(fallbackMission!.ContractData);
                Assert.Equal(2, fallbackMission.RequiredTouchAndGoes);
            }
        }

        [Fact]
        public void NavegacaoVfrIda_NuncaEscolheAbaixoDe28Nm()
        {
            var origin = CreateSbmtOrigin();
            var sdtb = CreateSdtbCandidate(); // ~22.9 NM
            var tier3_40nm = MakeCandidate("T340", -23.50667 + (40.0 / 60.0), -46.63389, tier: 3, runwayFt: 4000, surface: "ASPH");
            var candidates = new List<AirportCandidate> { sdtb, tier3_40nm };

            var def = MissionCatalog.Shared.Get("navegacao_vfr_ida")!;
            var iniciante = def.Profiles.First(p => p.Variant == "iniciante");
            var intermediaria = def.Profiles.First(p => p.Variant == "intermediaria");

            for (int seed = 1; seed <= 40; seed++)
            {
                var mInit = MissionGenerator.CreateVfrOneWayMissionSync(
                    origin, def, new Random(seed), DateTime.UtcNow, candidates, profile: iniciante);
                Assert.NotNull(mInit);
                Assert.NotEqual("SDTB", mInit!.DestinationICAO);
                Assert.True(mInit.DistanceNM >= 28.0, $"Iniciante escolheu {mInit.DestinationICAO} a {mInit.DistanceNM} NM");

                var mInter = MissionGenerator.CreateVfrOneWayMissionSync(
                    origin, def, new Random(seed), DateTime.UtcNow, candidates, profile: intermediaria);
                Assert.NotNull(mInter);
                Assert.NotEqual("SDTB", mInter!.DestinationICAO);
                Assert.True(mInter.DistanceNM >= 28.0, $"Intermediária escolheu {mInter.DestinationICAO} a {mInter.DistanceNM} NM");
            }
        }

        [Fact]
        public void Triangulo_PernasEntre28E75_TotalEntre150E200()
        {
            var origin = new Airport { ICAO = "ORIG", Country = "Brazil", Tier = 3, Latitude = 0.0, Longitude = 0.0, ElevationFt = 1000 };

            // Triângulo válido: ORIG(0,0) -> A(55 NM N) -> B(55 NM Leste, 55 NM N) [A->B=55, B->ORIG~77.8 -> ajustar para <=75!]
            // Melhor: A = (1.0, 0.0) [60 NM], B = (0.5, 0.866) [60 NM de ORIG, 60 NM de A] => total 180 NM, pernas 60 NM!
            // Segundo ponto válido tier 4 pista >= 2500: C = (-0.5, 0.866) [60 NM de ORIG, 60 NM de B]
            // Pontos inválidos: curto (< 28 NM), longo (> 75 NM), tier 4 pista < 2500 ft
            var candA = MakeCandidate("TRIA", 1.0, 0.0, tier: 3, runwayFt: 4000);
            var candB = MakeCandidate("TRIB", 0.5, 0.866, tier: 4, runwayFt: 2600, surface: "Dirt");
            var candC = MakeCandidate("TRIC", -0.5, 0.866, tier: 3, runwayFt: 3500);
            var tooShort = MakeCandidate("SH20", 20.0 / 60.0, 0.0, tier: 3, runwayFt: 4000);
            var tooLong = MakeCandidate("LN85", 85.0 / 60.0, 0.0, tier: 3, runwayFt: 4000);
            var shortTier4 = MakeCandidate("T419", 0.9, 0.1, tier: 4, runwayFt: 1900, surface: "Dirt");

            var candidates = new List<AirportCandidate> { candA, candB, candC, tooShort, tooLong, shortTier4 };
            var def = MissionCatalog.Shared.Get("navegacao_vfr")!;
            var profile = def.Profiles.First(p => p.Variant == "triangle");

            int generated = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                var mission = MissionGenerator.CreateVfrTriangleMissionSync(
                    origin, def, new Random(seed), DateTime.UtcNow, candidates, profile: profile);
                Assert.NotNull(mission);
                generated++;

                Assert.InRange(mission!.DistanceNM, 150.0, 200.0);
                var contract = JsonSerializer.Deserialize<MultiStopContractData>(mission.ContractData!);
                Assert.NotNull(contract);
                Assert.Equal(2, contract!.Stops.Count);
                Assert.Equal("full_stop", contract.StopMode);

                var s1 = contract.Stops[0];
                var s2 = contract.Stops[1];
                Assert.NotEqual("SH20", s1.Icao);
                Assert.NotEqual("SH20", s2.Icao);
                Assert.NotEqual("LN85", s1.Icao);
                Assert.NotEqual("LN85", s2.Icao);
                Assert.NotEqual("T419", s1.Icao);
                Assert.NotEqual("T419", s2.Icao);

                double leg1 = MissionGenerator.CalculateDistance(origin.Latitude, origin.Longitude, s1.Lat, s1.Lon);
                double leg2 = MissionGenerator.CalculateDistance(s1.Lat, s1.Lon, s2.Lat, s2.Lon);
                double leg3 = MissionGenerator.CalculateDistance(s2.Lat, s2.Lon, origin.Latitude, origin.Longitude);

                Assert.InRange(leg1, 28.0, 75.0);
                Assert.InRange(leg2, 28.0, 75.0);
                Assert.InRange(leg3, 28.0, 75.0);
            }

            Assert.Equal(40, generated);
        }

        [Fact]
        public void TrianguloLongo_ExigeFase2()
        {
            var origin = new Airport { ICAO = "ORIG", Country = "Brazil", Tier = 3, Latitude = 0.0, Longitude = 0.0, ElevationFt = 1000 };
            var originRunway = new Runway { AirportIdent = "ORIG", LengthFt = 4500, Surface = "ASPH" };

            // Triângulo equilátero de ~114 NM por lado => total ~342 NM (em 300-400) e pernas ~114 NM (em 100-150)
            var candA = MakeCandidate("LNGA", 1.9, 0.0, tier: 3, runwayFt: 4000);
            var candB = MakeCandidate("LNGB", 0.95, 1.65, tier: 4, runwayFt: 3000, surface: "Dirt");
            var candidates = new List<AirportCandidate> { new(origin, originRunway), candA, candB };

            var baseDef = MissionCatalog.Shared.Get("navegacao_vfr")!;
            var longProfile = baseDef.Profiles.First(p => p.Variant == "triangle_long");
            var longOnlyDef = new MissionDefinition
            {
                Id = baseDef.Id,
                Name = baseDef.Name,
                Description = baseDef.Description,
                Enabled = true,
                Board = baseDef.Board,
                ExclusiveCabin = baseDef.ExclusiveCabin,
                ExclusiveBlocking = baseDef.ExclusiveBlocking,
                Phase = baseDef.Phase,
                PayFamily = baseDef.PayFamily,
                XpType = baseDef.XpType,
                Generator = baseDef.Generator,
                Destination = baseDef.Destination,
                Profiles = new List<MissionProfileDefinition> { longProfile },
                LuggagePerPersonKg = baseDef.LuggagePerPersonKg,
                Crew = baseDef.Crew
            };

            var mission = MissionBoardCore.CreateSingleMission(
                origin,
                longOnlyDef,
                candidates,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "instrucao" },
                _ => new HashSet<string>(),
                new Random(42),
                DateTime.UtcNow,
                originRunway: originRunway,
                pilotLevel: 3);

            Assert.NotNull(mission);
            Assert.Equal(CareerPhase.Phase2_SAE, mission!.RequiredPhase);
            Assert.InRange(mission.DistanceNM, 300.0, 400.0);
        }

        [Fact]
        public void InstrucaoLocal_AreaSintetica_Entre8E20Nm()
        {
            var origin = CreateSbmtOrigin();
            var def = MissionCatalog.Shared.Get("instrucao_local")!;

            bool sawAbove15 = false;
            for (int seed = 1; seed <= 50; seed++)
            {
                var mission = MissionGenerator.CreateLocalInstructionMissionSync(
                    origin, def, new Random(seed), DateTime.UtcNow, placesService: null, profile: def.Profiles[0]);

                var wps = OverflyWaypointCodec.Parse(mission.OverflyWaypoints);
                Assert.Single(wps);
                double distNm = MissionGenerator.CalculateDistance(origin.Latitude, origin.Longitude, wps[0].Lat!.Value, wps[0].Lon!.Value);
                Assert.InRange(distNm, 7.9, 20.2);
                if (distNm > 15.0) sawAbove15 = true;
            }

            Assert.True(sawAbove15, "Área sintética de instrução local deve alcançar entre 15 e 20 NM.");

            // Sem areaNm no perfil e na definição: compatibilidade mantém 5-15 NM
            var legacyDef = new MissionDefinition { Id = "instrucao_local", Name = "Instrução Local" };
            var legacyProfile = new MissionProfileDefinition { Weight = 100, RangeNm = new[] { 20, 40 } };
            for (int seed = 1; seed <= 30; seed++)
            {
                var legacyMission = MissionGenerator.CreateLocalInstructionMissionSync(
                    origin, legacyDef, new Random(seed), DateTime.UtcNow, placesService: null, profile: legacyProfile);
                var wps = OverflyWaypointCodec.Parse(legacyMission.OverflyWaypoints);
                double distNm = MissionGenerator.CalculateDistance(origin.Latitude, origin.Longitude, wps[0].Lat!.Value, wps[0].Lon!.Value);
                Assert.InRange(distNm, 4.9, 15.2);
            }
        }

        [Fact]
        public void Catalogo_InstrucaoValoresTabelaRbac61()
        {
            var catalog = MissionCatalog.Shared;

            var local = catalog.Get("instrucao_local")!;
            Assert.Equal(new[] { 8, 20 }, local.Profiles.Single().AreaNm);

            var nav = catalog.Get("navegacao_vfr")!;
            Assert.Equal(new[] { 3, 4 }, nav.Destination.Tiers);
            Assert.Equal(2500, nav.Destination.MinRunwayFtByTier["4"]);

            var tri = nav.Profiles.Single(p => p.Variant == "triangle");
            Assert.Equal(new[] { 28, 75 }, tri.LegNm);
            Assert.Equal(new[] { 150, 200 }, tri.RangeNm);

            var triTgl = nav.Profiles.Single(p => p.Variant == "triangle_tgl");
            Assert.Equal(new[] { 28, 60 }, triTgl.LegNm);
            Assert.Equal(new[] { 90, 180 }, triTgl.RangeNm);

            var navOab = nav.Profiles.Single(p => p.Variant == "out_and_back");
            Assert.Equal(new[] { 30, 60 }, navOab.LegNm);
            Assert.Equal(new[] { 60, 120 }, navOab.RangeNm);

            var triLong = nav.Profiles.Single(p => p.Variant == "triangle_long");
            Assert.Equal(new[] { 100, 150 }, triLong.LegNm);
            Assert.Equal(new[] { 300, 400 }, triLong.RangeNm);
            Assert.Equal(2, triLong.Phase);

            var ida = catalog.Get("navegacao_vfr_ida")!;
            Assert.Equal(new[] { 2, 3, 4 }, ida.Destination.Tiers);
            Assert.Equal(2500, ida.Destination.MinRunwayFtByTier["4"]);
            Assert.Equal(new[] { 28, 100 }, ida.Profiles.Single(p => p.Variant == "iniciante").RangeNm);
            Assert.Equal(new[] { 28, 150 }, ida.Profiles.Single(p => p.Variant == "intermediaria").RangeNm);

            var cheque = catalog.Get("cheque")!;
            Assert.Equal(new[] { 2, 3, 4 }, cheque.Destination.Tiers);
            Assert.Equal(2500, cheque.Destination.MinRunwayFtByTier["4"]);
            Assert.Equal(2, cheque.Profiles.Count);

            var chArea = cheque.Profiles.Single(p => p.Variant == "area");
            Assert.Equal(50.0, chArea.Weight);
            Assert.Equal(new[] { 15, 30 }, chArea.AreaNm);

            var chOab = cheque.Profiles.Single(p => p.Variant == "out_and_back");
            Assert.Equal(50.0, chOab.Weight);
            Assert.Equal(new[] { 15, 30 }, chOab.LegNm);
            Assert.Equal(new[] { 30, 60 }, chOab.RangeNm);

            var texts = MissionTextCatalog.Default;
            Assert.True(texts.Templates.ContainsKey("cheque:out_and_back"));
            Assert.NotEmpty(texts.Templates["cheque:out_and_back"]);
        }
    }
}
