using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Missions;

public class RouteOrderPlannerTests
{
    private static Mission MakeMission(
        string origin,
        string dest,
        int? routeOrder = null,
        string category = "Carga",
        int requiredTgl = 0,
        string? contractData = null) => new()
        {
            Id = Guid.NewGuid(),
            OriginICAO = origin,
            DestinationICAO = dest,
            RouteOrder = routeOrder,
            MissionCategoryType = category,
            RequiredTouchAndGoes = requiredTgl,
            ContractData = contractData
        };

    private static Func<string, GeoPoint?> LookupFrom(Dictionary<string, GeoPoint> map)
        => icao => map.TryGetValue(icao, out var pt) ? pt : null;

    [Fact]
    public void Order_TresDestinosForaDeOrdem_VaiDoMaisPertoAoMaisLonge()
    {
        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["ORIG"] = new(0, 0),
            ["PERT"] = new(0, 1),
            ["MEIO"] = new(0, 2),
            ["LONG"] = new(0, 3)
        };

        var longe = MakeMission("ORIG", "LONG");
        var perto = MakeMission("ORIG", "PERT");
        var meio = MakeMission("ORIG", "MEIO");

        var ordered = RouteOrderPlanner.Order(new[] { longe, perto, meio }, "ORIG", LookupFrom(coords));

        Assert.Equal(new[] { perto, meio, longe }, ordered);
    }

    [Fact]
    public void Order_QuatroDestinos_PermutacaoBateVizinhoMaisProximo()
    {
        // ORIG=(0,0), A=(0,1.0), B=(0,-1.2), C=(0,2.8), D=(0,4.0)
        // Vizinho mais próximo: ORIG->A->C->D->B (distância ~9.2°); ótimo exato: ORIG->B->A->C->D (~6.4°).
        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["ORIG"] = new(0, 0),
            ["DESTA"] = new(0, 1.0),
            ["DESTB"] = new(0, -1.2),
            ["DESTC"] = new(0, 2.8),
            ["DESTD"] = new(0, 4.0)
        };

        double Dist(string a, string b) =>
            LocationUtils.CalculateDistance(coords[a].Lat, coords[a].Lon, coords[b].Lat, coords[b].Lon);

        double nnCost = Dist("ORIG", "DESTA") + Dist("DESTA", "DESTC") + Dist("DESTC", "DESTD") + Dist("DESTD", "DESTB");
        double optimalCost = Dist("ORIG", "DESTB") + Dist("DESTB", "DESTA") + Dist("DESTA", "DESTC") + Dist("DESTC", "DESTD");
        Assert.True(optimalCost < nnCost);

        var mA = MakeMission("ORIG", "DESTA");
        var mB = MakeMission("ORIG", "DESTB");
        var mC = MakeMission("ORIG", "DESTC");
        var mD = MakeMission("ORIG", "DESTD");

        var ordered = RouteOrderPlanner.Order(new[] { mA, mC, mD, mB }, "ORIG", LookupFrom(coords));

        Assert.Equal(new[] { mB, mA, mC, mD }, ordered);
    }

    [Fact]
    public void Order_NoveDestinos_UsaVizinhoMaisProximoECadaMissaoUmaVez()
    {
        // Acima de ExactLimit (7), o vizinho mais próximo vai para +1.0 -> +2.8 -> ... -> +12.0 e só no fim volta para -1.2.
        Assert.Equal(7, RouteOrderPlanner.ExactLimit);

        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["ORIG"] = new(0, 0),
            ["D1"] = new(0, 1.0),
            ["D2"] = new(0, -1.2),
            ["D3"] = new(0, 2.8),
            ["D4"] = new(0, 4.0),
            ["D5"] = new(0, 5.5),
            ["D6"] = new(0, 7.0),
            ["D7"] = new(0, 8.5),
            ["D8"] = new(0, 10.0),
            ["D9"] = new(0, 12.0)
        };

        var m1 = MakeMission("ORIG", "D1");
        var m2 = MakeMission("ORIG", "D2");
        var m3 = MakeMission("ORIG", "D3");
        var m4 = MakeMission("ORIG", "D4");
        var m5 = MakeMission("ORIG", "D5");
        var m6 = MakeMission("ORIG", "D6");
        var m7 = MakeMission("ORIG", "D7");
        var m8 = MakeMission("ORIG", "D8");
        var m9 = MakeMission("ORIG", "D9");

        var input = new[] { m9, m2, m5, m1, m8, m3, m7, m4, m6 };
        var ordered = RouteOrderPlanner.Order(input, "ORIG", LookupFrom(coords));

        Assert.Equal(input.Length, ordered.Count);
        Assert.Equal(input.Length, ordered.Distinct(ReferenceEqualityComparer.Instance).Count());
        foreach (var item in input)
        {
            Assert.Contains(item, ordered);
        }

        Assert.Equal(new[] { m1, m3, m4, m5, m6, m7, m8, m9, m2 }, ordered);
    }

    [Fact]
    public void Order_MultiEscala_NaoReordenaEscalasInternas()
    {
        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["ORIG"] = new(0, 0),
            ["S1LG"] = new(0, 5),
            ["S2PT"] = new(0, 1),
            ["DFIN"] = new(0, 6),
            ["SIMP"] = new(0, 0.5)
        };

        var contractData = JsonSerializer.Serialize(new MultiStopContractData
        {
            Stops = new List<StopPoint>
            {
                new() { Icao = "S1LG", Lat = 0, Lon = 5 },
                new() { Icao = "S2PT", Lat = 0, Lon = 1 }
            },
            StopMode = "full_stop"
        });

        var multi = MakeMission("ORIG", "DFIN", contractData: contractData);
        var absorvido = MakeMission("ORIG", "S2PT");
        var simples = MakeMission("ORIG", "SIMP");

        var ordered = RouteOrderPlanner.Order(new[] { multi, absorvido, simples }, "ORIG", LookupFrom(coords));

        // Simples para SIMP (lon 0.5) é visitado primeiro; depois unidade multi-escala (multi seguido do simples absorvido em S2PT).
        Assert.Equal(new[] { simples, multi, absorvido }, ordered);
        var stopsPreserved = BriefingLegPlanner.ReadStops(multi);
        Assert.Equal(new[] { "S1LG", "S2PT" }, stopsPreserved.Select(s => s.Icao).ToArray());
    }

    [Fact]
    public void Order_RouteOrderManual_VemPrimeiroNaOrdemGravada()
    {
        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["ORIG"] = new(0, 0),
            ["DPER"] = new(0, 0.5),
            ["DORD1"] = new(0, 4),
            ["DORD2"] = new(0, 2)
        };

        var ordem2 = MakeMission("ORIG", "DORD2", routeOrder: 2);
        var ordem1 = MakeMission("ORIG", "DORD1", routeOrder: 1);
        var pertoSemOrdem = MakeMission("ORIG", "DPER", routeOrder: null);

        var ordered = RouteOrderPlanner.Order(new[] { pertoSemOrdem, ordem2, ordem1 }, "ORIG", LookupFrom(coords));

        Assert.Equal(new[] { ordem1, ordem2, pertoSemOrdem }, ordered);
    }

    [Fact]
    public void Order_SemCoordenada_VaiAoFimNaOrdemDeEntrada()
    {
        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["ORIG"] = new(0, 0),
            ["D1"] = new(0, 1),
            ["D3"] = new(0, 3)
        };

        var semCoord1 = MakeMission("ORIG", "XXXX");
        var longe = MakeMission("ORIG", "D3");
        var semCoord2 = MakeMission("ORIG", "YYYY");
        var perto = MakeMission("ORIG", "D1");

        var ordered = RouteOrderPlanner.Order(new[] { semCoord1, longe, semCoord2, perto }, "ORIG", LookupFrom(coords));

        Assert.Equal(new[] { perto, longe, semCoord1, semCoord2 }, ordered);
    }

    [Fact]
    public void Order_LocaisNaOrigem_FicamNoInicio()
    {
        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["ORIG"] = new(0, 0),
            ["D1"] = new(0, 1),
            ["D3"] = new(0, 3)
        };

        var longe = MakeMission("ORIG", "D3");
        var local = MakeMission("ORIG", "ORIG", category: "SAE_Foto");
        var perto = MakeMission("ORIG", "D1");
        var tgl = MakeMission("ORIG", "ORIG", category: "Instrucao", requiredTgl: 2);

        var ordered = RouteOrderPlanner.Order(new[] { longe, local, perto, tgl }, "ORIG", LookupFrom(coords));

        Assert.Equal(new[] { local, tgl, perto, longe }, ordered);
    }

    [Fact]
    public void Order_MesmoDestino_AgrupaNaMesmaUnidade()
    {
        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["ORIG"] = new(0, 0),
            ["D1"] = new(0, 1),
            ["D3"] = new(0, 3)
        };

        var mLonge1 = MakeMission("ORIG", "D3");
        var mPerto = MakeMission("ORIG", "D1");
        var mLonge2 = MakeMission("ORIG", "D3");

        var ordered = RouteOrderPlanner.Order(new[] { mLonge1, mPerto, mLonge2 }, "ORIG", LookupFrom(coords));

        Assert.Equal(new[] { mPerto, mLonge1, mLonge2 }, ordered);
    }

    [Fact]
    public void ReturnToBoard_ZeraRouteOrder()
    {
        var mission = MakeMission("SBBB", "SBCC", routeOrder: 2);
        mission.OriginalOriginICAO = "SBAA";
        mission.OriginalDistanceNM = 50;
        mission.IsAccepted = true;
        mission.PilotId = Guid.NewGuid();

        ContractLifecycle.ReturnToBoard(mission, new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), maxExpHours: 24);

        Assert.Null(mission.RouteOrder);
        Assert.False(mission.IsAccepted);
        Assert.Equal("SBAA", mission.OriginICAO);
    }

    [Fact]
    public async Task EnsureSchemaUpdatedAsync_BancoAntigoSemRouteOrder_AdicionaColunaIdempotente()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var missionId = Guid.NewGuid();
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
                CREATE TABLE Missions (
                    Id TEXT PRIMARY KEY COLLATE NOCASE,
                    Title TEXT NOT NULL DEFAULT '',
                    Description TEXT NOT NULL DEFAULT '',
                    OriginICAO TEXT NOT NULL DEFAULT '',
                    DestinationICAO TEXT NOT NULL DEFAULT '',
                    OriginMsfsIdent TEXT NULL,
                    DestinationMsfsIdent TEXT NULL,
                    PayloadLbs REAL NOT NULL DEFAULT 0,
                    PassengerCount INTEGER NOT NULL DEFAULT 0,
                    LuggageWeightLbs REAL NOT NULL DEFAULT 0,
                    CargoWeightLbs REAL NOT NULL DEFAULT 0,
                    Urgency REAL NOT NULL DEFAULT 1,
                    RewardMoney REAL NOT NULL DEFAULT 0,
                    ExperienceGain INTEGER NOT NULL DEFAULT 0,
                    DistanceNM REAL NOT NULL DEFAULT 0,
                    ExpirationTime TEXT NOT NULL DEFAULT '2026-12-01T00:00:00Z',
                    IsAccepted INTEGER NOT NULL DEFAULT 0,
                    PilotId TEXT NULL,
                    RequiredPhase INTEGER NOT NULL DEFAULT 1,
                    RequiredCategory INTEGER NOT NULL DEFAULT 1,
                    MissionCategoryType TEXT NOT NULL DEFAULT 'Instrucao',
                    SubId TEXT NULL,
                    RequiredTouchAndGoes INTEGER NOT NULL DEFAULT 0,
                    OverflyWaypoints TEXT NULL,
                    ContractData TEXT NULL,
                    CargoKind TEXT NULL,
                    CargoName TEXT NULL,
                    ProgressData TEXT NULL,
                    OriginalOriginICAO TEXT NULL,
                    OriginalDistanceNM REAL NULL,
                    OriginalExperienceGain INTEGER NULL
                );
                INSERT INTO Missions (Id, Title, OriginICAO, DestinationICAO)
                VALUES (@id, 'Contrato legado', 'SBAA', 'SBBB');
            ";
            var p = cmd.CreateParameter();
            p.ParameterName = "@id";
            p.Value = missionId.ToString().ToUpperInvariant();
            cmd.Parameters.Add(p);
            await cmd.ExecuteNonQueryAsync();
        }

        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using (var db = new AppDbContext(options))
        {
            await db.EnsureSchemaUpdatedAsync();
            await db.EnsureSchemaUpdatedAsync();
        }

        await using (var db = new AppDbContext(options))
        {
            var m = await db.Missions.FirstOrDefaultAsync(x => x.Id == missionId);
            Assert.NotNull(m);
            Assert.Null(m!.RouteOrder);

            m.RouteOrder = 3;
            await db.SaveChangesAsync();
        }

        await using (var db = new AppDbContext(options))
        {
            var m = await db.Missions.AsNoTracking().FirstAsync(x => x.Id == missionId);
            Assert.Equal(3, m.RouteOrder);
        }
    }

    [Fact]
    public void Plan_SimplesParaEscalaFullStop_EntregueNaEscalaSemPernaRepetida()
    {
        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["SDCO"] = new(0, 0),
            ["SNZG"] = new(0, 1),
            ["SBXX"] = new(0, 2)
        };

        var contractData = JsonSerializer.Serialize(new MultiStopContractData
        {
            Stops = new List<StopPoint>
            {
                new() { Icao = "SNZG", Lat = 0, Lon = 1 }
            },
            StopMode = "full_stop"
        });

        var multi = MakeMission("SDCO", "SBXX", contractData: contractData);
        var carga = MakeMission("SDCO", "SNZG");
        carga.CargoWeightLbs = 200;

        var plans = BriefingLegPlanner.Plan(new[] { multi, carga }, "SDCO", LookupFrom(coords));

        Assert.Equal(2, plans.Count);
        Assert.Equal("SDCO", plans[0].From);
        Assert.Equal("SNZG", plans[0].To);
        Assert.Equal(BriefingLegKind.ContractStop, plans[0].Kind);
        Assert.Equal(new[] { carga }, plans[0].Delivered);
        Assert.Contains(multi, plans[0].Onboard);
        Assert.Contains(carga, plans[0].Onboard);

        Assert.Equal("SNZG", plans[1].From);
        Assert.Equal("SBXX", plans[1].To);
        Assert.Equal(BriefingLegKind.Navigation, plans[1].Kind);
        Assert.Equal(new[] { multi }, plans[1].Delivered);
        Assert.Equal(new[] { multi }, plans[1].Onboard);
    }

    [Fact]
    public void Plan_SimplesParaEscalaTouchAndGo_NaoAbsorve()
    {
        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["SDCO"] = new(0, 0),
            ["SNZG"] = new(0, 1),
            ["SBXX"] = new(0, 2)
        };

        var contractData = JsonSerializer.Serialize(new MultiStopContractData
        {
            Stops = new List<StopPoint>
            {
                new() { Icao = "SNZG", Lat = 0, Lon = 1 }
            },
            StopMode = "touch_and_go"
        });

        // Força multi antes de carga (RouteOrder 1 vs 2) para provar que a escala touch_and_go não entrega nem absorve a carga.
        var multi = MakeMission("SDCO", "SBXX", routeOrder: 1, contractData: contractData);
        var carga = MakeMission("SDCO", "SNZG", routeOrder: 2);
        carga.CargoWeightLbs = 200;

        var plans = BriefingLegPlanner.Plan(new[] { multi, carga }, "SDCO", LookupFrom(coords));

        Assert.Equal(3, plans.Count);
        var tglStop = Assert.Single(plans, p => p.Kind == BriefingLegKind.ContractStop);
        Assert.Equal("SNZG", tglStop.To);
        Assert.Equal("touch_and_go", tglStop.StopMode);
        Assert.Empty(tglStop.Delivered);

        var multiLeg = Assert.Single(plans, p => p.Kind == BriefingLegKind.Navigation && ReferenceEquals(p.Mission, multi));
        Assert.Equal(new[] { multi }, multiLeg.Delivered);

        var cargaLeg = Assert.Single(plans, p => p.Kind == BriefingLegKind.Navigation && ReferenceEquals(p.Mission, carga));
        Assert.Equal("SNZG", cargaLeg.To);
        Assert.Equal(new[] { carga }, cargaLeg.Delivered);
    }

    [Fact]
    public void Plan_ComLookup_RotaDeQuatroDestinosNaOrdemOtima()
    {
        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["ORIG"] = new(0, 0),
            ["DESTA"] = new(0, 1.0),
            ["DESTB"] = new(0, -1.2),
            ["DESTC"] = new(0, 2.8),
            ["DESTD"] = new(0, 4.0)
        };

        var mA = MakeMission("ORIG", "DESTA");
        var mB = MakeMission("ORIG", "DESTB");
        var mC = MakeMission("ORIG", "DESTC");
        var mD = MakeMission("ORIG", "DESTD");

        var plans = BriefingLegPlanner.Plan(new[] { mA, mC, mD, mB }, "ORIG", LookupFrom(coords));

        Assert.Equal(4, plans.Count);
        Assert.Equal(("ORIG", "DESTB"), (plans[0].From, plans[0].To));
        Assert.Equal(("DESTB", "DESTA"), (plans[1].From, plans[1].To));
        Assert.Equal(("DESTA", "DESTC"), (plans[2].From, plans[2].To));
        Assert.Equal(("DESTC", "DESTD"), (plans[3].From, plans[3].To));
    }

    [Fact]
    public void Plan_SemLookup_MantemOrdemDeEntrada()
    {
        var longe = MakeMission("ORIG", "LONG");
        var perto = MakeMission("ORIG", "PERT");
        var meio = MakeMission("ORIG", "MEIO");

        var plans2Args = BriefingLegPlanner.Plan(new[] { longe, perto, meio }, "ORIG");
        var plansNull = BriefingLegPlanner.Plan(new[] { longe, perto, meio }, "ORIG", null);

        Assert.Equal(3, plans2Args.Count);
        Assert.Equal(("ORIG", "LONG"), (plans2Args[0].From, plans2Args[0].To));
        Assert.Equal(("LONG", "PERT"), (plans2Args[1].From, plans2Args[1].To));
        Assert.Equal(("PERT", "MEIO"), (plans2Args[2].From, plans2Args[2].To));

        Assert.Equal(3, plansNull.Count);
        Assert.Equal(("ORIG", "LONG"), (plansNull[0].From, plansNull[0].To));
        Assert.Equal(("LONG", "PERT"), (plansNull[1].From, plansNull[1].To));
        Assert.Equal(("PERT", "MEIO"), (plansNull[2].From, plansNull[2].To));
    }

    [Theory]
    [InlineData("full_stop")]
    [InlineData("touch_and_go")]
    public void Plan_SimplesParaDestinoFinalDoMultiEscala_EntregueNaUltimaPerna(string stopMode)
    {
        var coords = new Dictionary<string, GeoPoint>(StringComparer.OrdinalIgnoreCase)
        {
            ["SDCO"] = new(0, 0),
            ["SNZG"] = new(0, 1),
            ["SBXX"] = new(0, 2),
            ["SBYY"] = new(0, 0.5)
        };

        var contractData = JsonSerializer.Serialize(new MultiStopContractData
        {
            Stops = new List<StopPoint> { new() { Icao = "SNZG", Lat = 0, Lon = 1 } },
            StopMode = stopMode
        });

        var multi = MakeMission("SDCO", "SBXX", contractData: contractData);
        var outro = MakeMission("SDCO", "SBYY");
        var carga = MakeMission("SDCO", "SBXX");

        // Entrada com o simples para o destino final antes do multi e um simples no meio:
        // a carga para SBXX tem de ir junto do multi, sem perna repetida SBXX → SBXX.
        var ordered = RouteOrderPlanner.Order(new[] { carga, outro, multi }, "SDCO", LookupFrom(coords));
        Assert.Equal(new[] { outro, multi, carga }, ordered);

        var plans = BriefingLegPlanner.Plan(new[] { carga, outro, multi }, "SDCO", LookupFrom(coords));

        Assert.Equal(3, plans.Count);
        Assert.Equal(("SDCO", "SBYY"), (plans[0].From, plans[0].To));
        Assert.Equal(("SBYY", "SNZG"), (plans[1].From, plans[1].To));
        Assert.Equal(("SNZG", "SBXX"), (plans[2].From, plans[2].To));
        Assert.Equal(BriefingLegKind.Navigation, plans[2].Kind);
        Assert.Equal(new[] { multi, carga }, plans[2].Delivered);
        Assert.Contains(carga, plans[1].Onboard);
        Assert.Contains(carga, plans[2].Onboard);
    }
}
