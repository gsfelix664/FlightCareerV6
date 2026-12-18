using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FlightCareer.Application.Interfaces;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class LineInspectionRealLinesTests
    {
        private static readonly MissionDefinition Def = MissionCatalog.Shared.Get("inspecao_linhas")!;

        private static Airport Origin(double lat = -22.0, double lon = -50.0, int elevationFt = 50) => new()
        {
            ICAO = "SBTT",
            Name = "Teste",
            Country = "Brazil",
            Tier = 3,
            Latitude = lat,
            Longitude = lon,
            ElevationFt = elevationFt
        };

        /// <summary>Traçado em zigue-zague de oeste para leste, 6 NM ao norte da origem.</summary>
        private static InfraLine Line(string kind, int vertices = 41, Func<int, int>? groundFt = null) =>
            new(kind, Enumerable.Range(0, vertices)
                .Select(i => (-21.9 + (i % 2 * 0.03), -51.0 + (i * 0.05), groundFt?.Invoke(i) ?? 1200))
                .ToList());

        private static PlacesDataService Places(params InfraLine[] lines) =>
            PlacesDataService.FromData(null, null, null, infraLines: lines);

        private static Mission? Generate(IPlacesDataService places, int seed, Airport? origin = null, MissionTextCatalog? texts = null) =>
            MissionGenerator.CreateLineInspectionMissionSync(
                origin ?? Origin(), Def, new Random(seed), new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc),
                placesService: places, textCatalog: texts, profile: Def.Profiles[0]);

        private static AerialWorkContractData Contract(Mission mission) =>
            JsonSerializer.Deserialize<AerialWorkContractData>(mission.ContractData!)!;

        /// <summary>Distância (NM) do ponto ao traçado e posição ao longo dele.</summary>
        private static (double OffNm, double AlongNm) Project(InfraLine line, double lat, double lon)
        {
            var best = (Off: double.MaxValue, Along: 0.0);
            for (double along = 0; along <= line.LengthNm; along += 0.05)
            {
                var (pLat, pLon) = line.PointAt(along);
                double off = PlacesDataService.CalculateDistanceNM(lat, lon, pLat, pLon);
                if (off < best.Off) best = (off, along);
            }
            return best;
        }

        [Fact]
        public void PontosFicamSobreOTracadoNaOrdem()
        {
            var line = Line("ferrovia");
            var places = Places(line);
            for (int seed = 1; seed <= 25; seed++)
            {
                var mission = Generate(places, seed);
                Assert.NotNull(mission);
                Assert.InRange(mission!.DistanceNM, 40.0, 200.0);
                Assert.Equal("SBTT", mission.DestinationICAO);
                Assert.DoesNotContain("{", mission.Title + mission.Description);

                var contract = Contract(mission);
                Assert.Equal("route", contract.Mode);
                Assert.Equal(0.5, contract.PointRadiusNm);
                Assert.InRange(contract.Points.Count, 6, 10);
                Assert.Equal(Enumerable.Range(1, contract.Points.Count).Select(i => $"L{i}"), contract.Points.Select(p => p.Ident));

                var projected = contract.Points.Select(p => Project(line, p.Lat, p.Lon)).ToList();
                Assert.All(projected, p => Assert.True(p.OffNm <= 0.05, $"ponto a {p.OffNm:F2} NM do traçado"));
                var steps = projected.Zip(projected.Skip(1), (a, b) => b.AlongNm - a.AlongNm).ToList();
                Assert.True(steps.All(s => s > 0) || steps.All(s => s < 0), "pontos fora de ordem");
                Assert.All(steps, s => Assert.InRange(Math.Abs(s), 2.8, 8.2));
            }
        }

        [Fact]
        public void TipoDoTextoEhOTipoRealDaLinha()
        {
            foreach (string kind in new[] { "ferrovia", "linha de transmissão", "gasoduto", "oleoduto" })
            {
                for (int seed = 1; seed <= 6; seed++)
                {
                    var mission = Generate(Places(Line(kind)), seed);
                    Assert.NotNull(mission);
                    Assert.Contains(kind, mission!.Title);
                    Assert.Contains(kind, mission.Description);
                }
            }
        }

        [Fact]
        public void MesmaSementeDaOMesmoContrato()
        {
            var places = Places(Line("ferrovia"), Line("gasoduto"));
            Assert.Equal(Generate(places, 7)!.ContractData, Generate(places, 7)!.ContractData);
        }

        [Fact]
        public void SemLinhaUtilizavel_NaoOfereceAMissao()
        {
            Assert.Null(Generate(Places(), 1));                                  // nenhuma linha
            Assert.Null(Generate(Places(Line("ferrovia")), 1, Origin(lat: 10))); // linha longe
            Assert.Null(Generate(Places(Line("ferrovia", vertices: 4)), 1));     // traçado curto demais
        }

        [Fact]
        public void TetoUsaOMaiorTerrenoDoTrecho_ENaoAElevacaoDaOrigem()
        {
            var line = Line("ferrovia", groundFt: i => 2000 + (i * 50));
            var emptyTexts = new MissionTextCatalog(new Dictionary<string, List<MissionTextVariant>>());
            for (int seed = 1; seed <= 15; seed++)
            {
                var mission = Generate(Places(line), seed, texts: emptyTexts);
                Assert.NotNull(mission);
                var contract = Contract(mission!);
                double a = Project(line, contract.Points[0].Lat, contract.Points[0].Lon).AlongNm;
                double b = Project(line, contract.Points[^1].Lat, contract.Points[^1].Lon).AlongNm;
                double top = Enumerable.Range(0, line.VertexCount - 1)
                    .Where(i => line.VertexNm(i) < Math.Max(a, b) - 0.1 && line.VertexNm(i + 1) > Math.Min(a, b) + 0.1)
                    .Max(i => 2000 + (i * 50));
                Assert.InRange(contract.RefElevationFt, top, top + 50); // folga do arredondamento na borda do trecho
                Assert.Equal(1000.0, contract.MaxAglFt);
                Assert.Contains((contract.RefElevationFt + 1000).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + " ft MSL", mission!.Description);
            }
        }

        [Fact]
        public void TrechoQueCruzaSerra_NaoEntra()
        {
            // Degrau de 4.000 ft a cada vértice: nenhum trecho tem terreno parecido o bastante para um teto único
            Assert.Null(Generate(Places(Line("ferrovia", groundFt: i => i % 2 * 4000)), 1));
        }

        [Fact]
        public void Decodifica_FormatoDaFerramenta()
        {
            // Gerado por encode() de tools/places/build_lines.py
            var vertices = InfraLineIndex.Decode("tej@npaBe@m@vACkH@j@");
            Assert.Equal(new[] { (-22.123, -50.456, 1900), (-22.1, -50.5, 2100), (-21.95, -50.501, -100) }, vertices);
        }

        [Fact]
        public void Indice_AchaLinhaDoOutroLadoDoAntimeridiano()
        {
            var line = new InfraLine("ferrovia", new[] { (0.0, 179.9, 0), (0.2, 179.95, 0) });
            Assert.NotEmpty(new InfraLineIndex(new[] { line }).Find(0.0, -179.95, 3.0, 25.0));
        }

        [Fact]
        public void ArquivoDoJogo_TemLinhasReaisNoMundoTodo()
        {
            var places = new PlacesDataService();
            foreach (var (lat, lon) in new[] { (-22.19, -49.92), (38.0, -97.6), (48.7, 9.2), (-26.1, 28.2) })
            {
                Assert.NotEmpty(places.FindInfraLines(lat, lon, 3.0, 25.0));
            }
            Assert.Empty(places.FindInfraLines(-30.0, -20.0, 3.0, 25.0)); // meio do Atlântico
        }
    }
}
