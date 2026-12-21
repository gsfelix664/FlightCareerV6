using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FlightCareer.Domain.Fuel;
using Xunit;

namespace FlightCareer.Tests.Fuel;

public class PayloadPlannerTests
{
    private sealed class AircraftStationDump
    {
        public string Title { get; set; } = string.Empty;
        public List<StationDump> Stations { get; set; } = new();
    }

    private sealed class StationDump
    {
        public int Index { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private static List<AircraftStationDump> LoadMsfs2024Dump()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Data", "payload-stations-msfs2024.json");
        string json = File.ReadAllText(path);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var data = JsonSerializer.Deserialize<List<AircraftStationDump>>(json, options);
        Assert.NotNull(data);
        return data!;
    }

    private static PayloadStation[] StationsOf(List<AircraftStationDump> dump, string title)
    {
        var acft = dump.FirstOrDefault(a => string.Equals(a.Title, title, StringComparison.Ordinal));
        Assert.NotNull(acft);
        return acft!.Stations.Select(s => new PayloadStation(s.Index, s.Name)).ToArray();
    }

    [Theory]
    [InlineData("Piloto", PayloadStationKind.Pilot)]
    [InlineData("PILOT", PayloadStationKind.Pilot)]
    [InlineData("@asobo-aircraft-cl415,TT:MENU.PAYLOAD.CAPTAIN", PayloadStationKind.Pilot)]
    [InlineData("Comandante", PayloadStationKind.Pilot)]
    [InlineData("Copiloto", PayloadStationKind.Copilot)]
    [InlineData("CoPilot", PayloadStationKind.Copilot)]
    [InlineData("CO_PILOT", PayloadStationKind.Copilot)]
    [InlineData("@asobo-aircraft-cl415,TT:MENU.PAYLOAD.FIRST_OFFICER", PayloadStationKind.Copilot)]
    [InlineData("REAR_BAGGAGE", PayloadStationKind.Cargo)]
    [InlineData("MENU.PAYLOAD.UPPER_CARGO", PayloadStationKind.Cargo)]
    [InlineData("Pod de carga 1", PayloadStationKind.Cargo)]
    [InlineData("Pod 1", PayloadStationKind.Cargo)]
    [InlineData("Cauda 1", PayloadStationKind.Cargo)]
    [InlineData("Luggage", PayloadStationKind.Cargo)]
    [InlineData("Freight bay", PayloadStationKind.Cargo)]
    [InlineData("Tanque de Lastro 1 ( Máx 42 Lbs )", PayloadStationKind.Ballast)]
    [InlineData("BALLAST", PayloadStationKind.Ballast)]
    [InlineData("Classe econômica", PayloadStationKind.Passenger)]
    [InlineData("Passenger_1", PayloadStationKind.Passenger)]
    [InlineData("Tripod", PayloadStationKind.Passenger)]
    public void Classify_NomesConhecidos(string name, PayloadStationKind expected)
    {
        Assert.Equal(expected, PayloadPlanner.Classify(name));
    }

    [Theory]
    [InlineData("", 2, "Espaço 2")]
    [InlineData("   ", 5, "Espaço 5")]
    [InlineData(null, 1, "Espaço 1")]
    [InlineData("MENU.PAYLOAD.UPPER_CARGO", 3, "Upper cargo")]
    [InlineData("REAR_BAGGAGE", 7, "Rear baggage")]
    [InlineData("Passenger_1", 2, "Passenger 1")]
    [InlineData("@asobo-aircraft-cl415,TT:MENU.PAYLOAD.FIRST_OFFICER", 2, "First officer")]
    [InlineData("  Classe econômica  ", 6, "Classe econômica")]
    [InlineData("Tanque de Lastro 1 ( Máx 42 Lbs )", 4, "Tanque de Lastro 1 ( Máx 42 Lbs )")]
    public void DisplayName_FormataChavesENomesNormais(string? raw, int index, string expected)
    {
        Assert.Equal(expected, PayloadPlanner.DisplayName(raw, index));
    }

    [Fact]
    public void Suggest_KingAir_CasosDeReferencia()
    {
        var stations = StationsOf(LoadMsfs2024Dump(), "Beechcraft King Air");

        var caso1 = PayloadPlanner.Suggest(stations, pax: 2, cargoLbs: 22, maxPax: 10);
        Assert.Equal(new[] { 170, 22, 340 }, caso1.Select(s => s.Lbs).ToArray());

        var caso2 = PayloadPlanner.Suggest(stations, pax: 0, cargoLbs: 600, maxPax: 10);
        Assert.Equal(new[] { 170, 0, 600 }, caso2.Select(s => s.Lbs).ToArray());

        var caso3 = PayloadPlanner.Suggest(stations, pax: 2, cargoLbs: 300, maxPax: 10);
        Assert.Equal(new[] { 170, 0, 640 }, caso3.Select(s => s.Lbs).ToArray());
        Assert.Equal("2 passageiros + carga", caso3[2].Note);
    }

    [Fact]
    public void Suggest_C172Passengers_CasosDeReferencia()
    {
        var stations = StationsOf(LoadMsfs2024Dump(), "C172SP G1000 Passengers");

        var caso1 = PayloadPlanner.Suggest(stations, pax: 1, cargoLbs: 40, maxPax: 3);
        Assert.Equal(new[] { 170, 170, 0, 0, 20, 20 }, caso1.Select(s => s.Lbs).ToArray());

        var caso2 = PayloadPlanner.Suggest(stations, pax: 3, cargoLbs: 0, maxPax: 3);
        Assert.Equal(new[] { 170, 170, 170, 170, 0, 0 }, caso2.Select(s => s.Lbs).ToArray());
    }

    [Fact]
    public void Suggest_C152_CasoDeReferencia()
    {
        var stations = StationsOf(LoadMsfs2024Dump(), "Cessna C152");

        var result = PayloadPlanner.Suggest(stations, pax: 1, cargoLbs: 15, maxPax: 1);
        Assert.Equal(new[] { 170, 170, 8, 7 }, result.Select(s => s.Lbs).ToArray());
    }

    [Fact]
    public void Suggest_C208BCargo_DivideEntreAsDezDeCarga()
    {
        var stations = StationsOf(LoadMsfs2024Dump(), "C208B Cargo");

        var result = PayloadPlanner.Suggest(stations, pax: 0, cargoLbs: 1000, maxPax: 0);
        Assert.Equal(12, result.Count);
        Assert.Equal(170, result[0].Lbs);
        Assert.Equal(0, result[1].Lbs);
        Assert.Equal(string.Empty, result[1].Note);
        for (int i = 2; i < 12; i++)
        {
            Assert.Equal(100, result[i].Lbs);
            Assert.Equal("carga", result[i].Note);
        }
    }

    [Fact]
    public void Suggest_Goose_LastroSempreZero()
    {
        var stations = StationsOf(LoadMsfs2024Dump(), "Grumman Goose G21A");

        foreach (int pax in new[] { 0, 1, 3 })
        {
            foreach (double cargo in new[] { 0.0, 50.0, 400.0 })
            {
                var result = PayloadPlanner.Suggest(stations, pax, cargo, maxPax: 4);
                Assert.Equal(3, result.Count);
                Assert.Equal(PayloadStationKind.Ballast, result[2].Kind);
                Assert.Equal(0, result[2].Lbs);
                Assert.Equal(string.Empty, result[2].Note);
            }
        }
    }

    [Fact]
    public void Suggest_AT802_SoPiloto()
    {
        var stations = StationsOf(LoadMsfs2024Dump(), "AT802 Aerial Application Sprayer");

        var comCarga = PayloadPlanner.Suggest(stations, pax: 0, cargoLbs: 100, maxPax: 0);
        Assert.Empty(comCarga);

        var semCarga = PayloadPlanner.Suggest(stations, pax: 0, cargoLbs: 0, maxPax: 0);
        var only = Assert.Single(semCarga);
        Assert.Equal(170, only.Lbs);
        Assert.Equal("piloto", only.Note);
    }

    [Fact]
    public void Suggest_TodosOs76AvioesMsfs2024_InvariantesExatas()
    {
        var dump = LoadMsfs2024Dump();
        Assert.Equal(76, dump.Count);

        int[] paxValues = { 0, 1, 3 };
        double[] cargoValues = { 0.0, 37.5, 400.0 };
        int[] maxPaxValues = { 1, 3, 10 };

        foreach (var acft in dump)
        {
            var stations = acft.Stations.Select(s => new PayloadStation(s.Index, s.Name)).ToArray();
            var kinds = stations.Select(s => PayloadPlanner.Classify(s.Name)).ToArray();
            int nonBallastCount = kinds.Count(k => k != PayloadStationKind.Ballast);

            foreach (int pax in paxValues)
            {
                foreach (double cargo in cargoValues)
                {
                    foreach (int maxPax in maxPaxValues)
                    {
                        var result = PayloadPlanner.Suggest(stations, pax, cargo, maxPax);
                        bool onlyPilotWithLoad = nonBallastCount <= 1 && (pax > 0 || cargo > 0);

                        if (onlyPilotWithLoad)
                        {
                            Assert.Empty(result);
                            continue;
                        }

                        Assert.Equal(stations.Length, result.Count);
                        int expectedSum = PayloadPlanner.PersonLbs
                            + PayloadPlanner.PersonLbs * pax
                            + (int)Math.Round(cargo, MidpointRounding.AwayFromZero);

                        int actualSum = 0;
                        for (int i = 0; i < stations.Length; i++)
                        {
                            Assert.Equal(stations[i].Index, result[i].Index);
                            Assert.True(result[i].Lbs >= 0, $"{acft.Title} estação {stations[i].Index} negativa.");
                            actualSum += result[i].Lbs;

                            if (result[i].Kind == PayloadStationKind.Ballast)
                                Assert.Equal(0, result[i].Lbs);

                            if (result[i].Lbs == 0)
                                Assert.Equal(string.Empty, result[i].Note);
                            else
                                Assert.False(string.IsNullOrWhiteSpace(result[i].Note));
                        }

                        Assert.Equal(expectedSum, actualSum);
                    }
                }
            }
        }
    }
}
