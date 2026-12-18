using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Application.Interfaces;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class VisualRefTests
    {
        private static readonly string[] s_expectedVisualKinds =
        {
            "lago",
            "barragem",
            "ilha",
            "cachoeira",
            "cabo",
            "praia",
            "ponte",
            "farol"
        };

        private static Airport CreateOrigin(string icao = "SBJD", double lat = -23.18, double lon = -46.94, int elev = 2484) => new()
        {
            ICAO = icao,
            Name = icao,
            Country = "Brazil",
            Tier = 2,
            Latitude = lat,
            Longitude = lon,
            ElevationFt = elev
        };

        private sealed class RealPoisWithoutTrainingAreas : IPlacesDataService
        {
            private readonly PlacesDataService _inner = new();

            public bool IsTrainingAerodrome(string icao) => _inner.IsTrainingAerodrome(icao);
            public DropZoneInfo? GetDropZone(string icao) => _inner.GetDropZone(icao);
            public ScenicAerodromeInfo? GetScenicAerodrome(string icao) => _inner.GetScenicAerodrome(icao);

            public IReadOnlyList<TouristPoiInfo> FindPois(double lat, double lon, double minNm, double maxNm, IReadOnlySet<string>? kinds = null) =>
                _inner.FindPois(lat, lon, minNm, maxNm, kinds);

            public IReadOnlyList<TrainingAreaInfo> FindTrainingAreas(double lat, double lon, double maxNm = 25.0, string kind = "instrucao") =>
                Array.Empty<TrainingAreaInfo>();

            public IReadOnlyList<InfraLineHit> FindInfraLines(double lat, double lon, double minNm, double maxNm) =>
                _inner.FindInfraLines(lat, lon, minNm, maxNm);
        }

        [Fact]
        public void VisualRef_SemPoiElegivel_UsaSorteio()
        {
            var origin = CreateOrigin();
            var def = MissionCatalog.Shared.Get("instrucao_local")!;
            var profile = def.Profiles.Single();
            var places = PlacesDataService.FromData(
                dropZones: null,
                trainingAerodromes: null,
                pois: Array.Empty<TouristPoiInfo>(),
                trainingAreas: Array.Empty<TrainingAreaInfo>());

            var customCatalog = new MissionTextCatalog(new Dictionary<string, List<MissionTextVariant>>
            {
                ["instrucao_local"] = new()
                {
                    new MissionTextVariant(
                        "Setor {area_dir}",
                        "Área no setor {area_dir} a {area_nm} NM.")
                }
            });
            var missionCustom = MissionGenerator.CreateLocalInstructionMissionSync(
                origin, def, new Random(42), DateTime.UtcNow,
                textCatalog: customCatalog, placesService: places, profile: profile);

            Assert.StartsWith("Setor ", missionCustom.Title);
            Assert.DoesNotContain("(", missionCustom.Title);
            Assert.DoesNotContain(")", missionCustom.Title);
            var dirToken = missionCustom.Title.Substring("Setor ".Length);
            Assert.Contains(dirToken, new[] { "N", "NE", "E", "SE", "S", "SW", "W", "NW" });

            var missionCatalog = MissionGenerator.CreateLocalInstructionMissionSync(
                origin, def, new Random(42), DateTime.UtcNow,
                placesService: places, profile: profile);
            var wps = OverflyWaypointCodec.Parse(missionCatalog.OverflyWaypoints);
            Assert.Single(wps);
            Assert.StartsWith("Área de instrução ", wps[0].Ident);
            Assert.DoesNotContain("(", wps[0].Ident);
        }

        [Fact]
        public void VisualRef_ComRepresa_AncoraNoPoi()
        {
            var origin = CreateOrigin();
            var poiLat = origin.Latitude + (12.0 / 60.0);
            var poiLon = origin.Longitude;
            var pois = new List<TouristPoiInfo>
            {
                new("poi1", "Represa Teste", poiLat, poiLon, "lago", "BR", 10),
                new("poi2_low", "Lago Duplicado", origin.Latitude + (10.0 / 60.0), origin.Longitude + 0.01, "lago", "BR", 1),
                new("poi2_high", "Lago Duplicado", origin.Latitude + (14.0 / 60.0), origin.Longitude + 0.02, "lago", "BR", 99)
            };

            var onlyRepresaPlaces = PlacesDataService.FromData(
                dropZones: null,
                trainingAerodromes: null,
                pois: new[] { pois[0] },
                trainingAreas: Array.Empty<TrainingAreaInfo>());

            var def = MissionCatalog.Shared.Get("instrucao_local")!;
            var profile = def.Profiles.Single();
            var mission = MissionGenerator.CreateLocalInstructionMissionSync(
                origin, def, new Random(15), DateTime.UtcNow,
                placesService: onlyRepresaPlaces, profile: profile);

            var wps = OverflyWaypointCodec.Parse(mission.OverflyWaypoints);
            Assert.Single(wps);
            Assert.Equal("Área Represa Teste", wps[0].Ident);
            Assert.Contains("N (Represa Teste)", mission.Title + " " + mission.Description);

            double distNm = MissionGenerator.CalculateDistance(origin.Latitude, origin.Longitude, wps[0].Lat!.Value, wps[0].Lon!.Value);
            Assert.InRange(distNm, 11.5, 12.5);

            // Cheque variante area (15-30 NM)
            var chequeDef = MissionCatalog.Shared.Get("cheque")!;
            var chequeAreaProfile = chequeDef.Profiles.Single(p => p.Variant == "area");
            var poi20Places = PlacesDataService.FromData(
                dropZones: null,
                trainingAerodromes: null,
                pois: new[] { new TouristPoiInfo("poi20", "Represa Teste", origin.Latitude + (20.0 / 60.0), origin.Longitude, "barragem", "BR", 15) },
                trainingAreas: Array.Empty<TrainingAreaInfo>());

            var chequeMission = MissionGenerator.CreateCheckrideMissionSync(
                origin, chequeDef, new Random(15), DateTime.UtcNow,
                placesService: poi20Places, profile: chequeAreaProfile);

            var chequeWps = OverflyWaypointCodec.Parse(chequeMission.OverflyWaypoints);
            Assert.Single(chequeWps);
            Assert.Equal("Área Represa Teste", chequeWps[0].Ident);
            Assert.Contains("N (Represa Teste)", chequeMission.Description);
            double chequeDist = MissionGenerator.CalculateDistance(origin.Latitude, origin.Longitude, chequeWps[0].Lat!.Value, chequeWps[0].Lon!.Value);
            Assert.InRange(chequeDist, 19.5, 20.5);

            // Deduplicação por nome mantém o de maior Popularity
            var dupPlaces = PlacesDataService.FromData(
                dropZones: null,
                trainingAerodromes: null,
                pois: new[] { pois[1], pois[2] },
                trainingAreas: Array.Empty<TrainingAreaInfo>());
            var kinds = new HashSet<string>(s_expectedVisualKinds, StringComparer.OrdinalIgnoreCase);
            bool picked = MissionGenerator.TryPickVisualReferenceArea(
                origin, 8, 20, kinds, dupPlaces, nearbyTierAirports: null, new Random(1), out var chosen);
            Assert.True(picked);
            Assert.Equal("poi2_high", chosen.Id);
        }

        [Fact]
        public void VisualRef_IgnoraTipoNaoVisual()
        {
            var origin = CreateOrigin();
            var places = PlacesDataService.FromData(
                dropZones: null,
                trainingAerodromes: null,
                pois: new[] { new TouristPoiInfo("mus1", "Museu Municipal", origin.Latitude + (12.0 / 60.0), origin.Longitude, "museu", "BR", 100) },
                trainingAreas: Array.Empty<TrainingAreaInfo>());

            var def = MissionCatalog.Shared.Get("instrucao_local")!;
            var profile = def.Profiles.Single();
            var kinds = new HashSet<string>(profile.AreaRefKinds!, StringComparer.OrdinalIgnoreCase);

            Assert.False(MissionGenerator.TryPickVisualReferenceArea(
                origin, 8, 20, kinds, places, nearbyTierAirports: null, new Random(10), out _));

            var mission = MissionGenerator.CreateLocalInstructionMissionSync(
                origin, def, new Random(10), DateTime.UtcNow,
                placesService: places, profile: profile);

            Assert.DoesNotContain("Museu Municipal", mission.OverflyWaypoints);
            Assert.DoesNotContain("Museu Municipal", mission.Title + " " + mission.Description);
            Assert.StartsWith("P:Área de instrução ", mission.OverflyWaypoints);
        }

        [Fact]
        public void VisualRef_IgnoraPoiPertoDeAeroporto()
        {
            var origin = CreateOrigin();
            double poiLat = origin.Latitude + (12.0 / 60.0);
            double poiLon = origin.Longitude;
            var nearAirport = CreateOrigin("TIER2", poiLat + (2.0 / 60.0), poiLon);

            var places = PlacesDataService.FromData(
                dropZones: null,
                trainingAerodromes: null,
                pois: new[] { new TouristPoiInfo("lag1", "Lago Proibido", poiLat, poiLon, "lago", "BR", 50) },
                trainingAreas: Array.Empty<TrainingAreaInfo>());

            var def = MissionCatalog.Shared.Get("instrucao_local")!;
            var profile = def.Profiles.Single();
            var kinds = new HashSet<string>(profile.AreaRefKinds!, StringComparer.OrdinalIgnoreCase);

            Assert.False(MissionGenerator.TryPickVisualReferenceArea(
                origin, 8, 20, kinds, places, new[] { nearAirport }, new Random(7), out _));

            var mission = MissionGenerator.CreateLocalInstructionMissionSync(
                origin, def, new Random(7), DateTime.UtcNow,
                nearbyTierAirports: new[] { nearAirport }, placesService: places, profile: profile);

            Assert.DoesNotContain("Lago Proibido", mission.OverflyWaypoints);
            Assert.StartsWith("P:Área de instrução ", mission.OverflyWaypoints);
        }

        [Fact]
        public void VisualRef_ForaDaFaixa_Ignora()
        {
            var origin = CreateOrigin();
            var places = PlacesDataService.FromData(
                dropZones: null,
                trainingAerodromes: null,
                pois: new[] { new TouristPoiInfo("lag25", "Lago Distante", origin.Latitude + (25.0 / 60.0), origin.Longitude, "lago", "BR", 80) },
                trainingAreas: Array.Empty<TrainingAreaInfo>());

            var def = MissionCatalog.Shared.Get("instrucao_local")!;
            var profile = def.Profiles.Single();
            var kinds = new HashSet<string>(profile.AreaRefKinds!, StringComparer.OrdinalIgnoreCase);

            Assert.False(MissionGenerator.TryPickVisualReferenceArea(
                origin, 8, 20, kinds, places, nearbyTierAirports: null, new Random(3), out _));

            var mission = MissionGenerator.CreateLocalInstructionMissionSync(
                origin, def, new Random(3), DateTime.UtcNow,
                placesService: places, profile: profile);

            Assert.DoesNotContain("Lago Distante", mission.OverflyWaypoints);
            Assert.StartsWith("P:Área de instrução ", mission.OverflyWaypoints);
        }

        [Fact]
        public void Catalogo_AreaRefKinds()
        {
            var local = MissionCatalog.Shared.Get("instrucao_local")!;
            var localProfile = local.Profiles.Single();
            Assert.Equal(s_expectedVisualKinds, localProfile.AreaRefKinds);

            var cheque = MissionCatalog.Shared.Get("cheque")!;
            var chequeArea = cheque.Profiles.Single(p => p.Variant == "area");
            var chequeOab = cheque.Profiles.Single(p => p.Variant == "out_and_back");
            Assert.Equal(s_expectedVisualKinds, chequeArea.AreaRefKinds);
            Assert.Null(chequeOab.AreaRefKinds);
        }

        [Fact]
        public void VisualRef_SdcoRealPlaces_EncontraItupararangaOuSaoFrancisco()
        {
            var sdco = CreateOrigin("SDCO", -23.4833, -47.4864, 2077);
            var def = MissionCatalog.Shared.Get("instrucao_local")!;
            var profile = def.Profiles.Single();
            var places = new RealPoisWithoutTrainingAreas();

            bool foundExpectedRef = false;
            for (int seed = 1; seed <= 50; seed++)
            {
                var mission = MissionGenerator.CreateLocalInstructionMissionSync(
                    sdco, def, new Random(seed), DateTime.UtcNow,
                    placesService: places, profile: profile);

                string combined = $"{mission.OverflyWaypoints} {mission.Title} {mission.Description}";
                if (combined.Contains("Itupararanga", StringComparison.OrdinalIgnoreCase)
                    || combined.Contains("São Francisco", StringComparison.OrdinalIgnoreCase))
                {
                    foundExpectedRef = true;
                    break;
                }
            }

            Assert.True(foundExpectedRef, "Esperava encontrar Itupararanga ou São Francisco a partir de SDCO sem área DECEA.");
        }
    }
}
