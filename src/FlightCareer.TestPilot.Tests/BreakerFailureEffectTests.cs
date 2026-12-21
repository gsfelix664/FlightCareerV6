using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Services;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using FlightCareer.UI.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    /// <summary>F-3c: pane elétrica do flap por disjuntor (C152 e C172 G1000).</summary>
    public class BreakerFailureEffectTests
    {
        private sealed class Sequence : IRandomSource
        {
            private readonly Queue<double> _values;
            public Sequence(params double[] values) => _values = new Queue<double>(values);
            public double NextDouble() => _values.Dequeue();
        }

        private sealed class TestDbContextFactory : IDbContextFactory<AppDbContext>
        {
            private readonly DbContextOptions<AppDbContext> _options;
            public TestDbContextFactory(DbContextOptions<AppDbContext> options) => _options = options;
            public AppDbContext CreateDbContext() => new(_options);
        }

        private static readonly AircraftLimitResolver Resolver = new AircraftLimitCatalogLoader().CreateResolver();
        private static readonly ElectricalMap C152Map = Resolver.FindById("Cessna C152")!.ElectricalMap!;
        private static readonly ElectricalMap C172Map = Resolver.FindById("C172SP G1000")!.ElectricalMap!;

        private static (PersistentFailureService Service, SimConnectService Sim, VirtualClock Clock,
            List<string> Commands, List<(BreakerFaultEvent Event, AircraftDefect Defect)> Events,
            SqliteConnection Connection, DbContextOptions<AppDbContext> Options, PilotAircraft Aircraft)
            CreateFixture(ElectricalMap? map, IRandomSource? random = null, SqliteConnection? existingConnection = null)
        {
            bool ownsConnection = existingConnection == null;
            var connection = existingConnection ?? new SqliteConnection("Data Source=:memory:");
            if (ownsConnection) connection.Open();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

            PilotAircraft aircraft;
            using (var db = new AppDbContext(options))
            {
                if (ownsConnection)
                {
                    db.Database.EnsureCreated();
                    var pilotId = Guid.NewGuid();
                    var typeId = Guid.NewGuid();
                    var aircraftId = Guid.NewGuid();
                    var type = new AircraftType { Id = typeId, Model = "C172SP G1000", Type = "SingleEngine", FuelType = "Avgas", PurchasePrice = 400000 };
                    aircraft = new PilotAircraft
                    {
                        Id = aircraftId,
                        PilotId = pilotId,
                        AircraftTypeId = typeId,
                        AircraftType = type,
                        Prefix = "PP-BRK",
                        CurrentLocationICAO = "SBSP",
                        Configuration = "Passageiro"
                    };
                    db.AircraftTypes.Add(type);
                    db.Pilots.Add(new Pilot { Id = pilotId, Name = "Piloto Disjuntor", CurrentAirportICAO = "SBSP" });
                    db.PilotAircrafts.Add(aircraft);
                    db.SaveChanges();
                }
                else
                {
                    aircraft = db.PilotAircrafts.Include(a => a.AircraftType).First();
                }
            }

            var sim = new SimConnectService { DebugMode = true };
            sim.SetDebugData(new SimTelemetry { SimulationRate = 1.0 });
            var commands = new List<string>();
            sim.CommandTap += commands.Add;
            var events = new List<(BreakerFaultEvent, AircraftDefect)>();
            var clock = new VirtualClock(new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc));
            var service = new PersistentFailureService(
                sim,
                new TestDbContextFactory(options),
                sensorFrames: null,
                clock: clock,
                random: random ?? new Sequence(),
                breakerSettings: new CircuitBreakerSettings(),
                electricalMap: () => map);
            service.OnBreakerEvent += (ev, d) => events.Add((ev, d));
            return (service, sim, clock, commands, events, connection, options, aircraft);
        }

        private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 2000)
        {
            var start = DateTime.UtcNow;
            while (!condition())
            {
                if ((DateTime.UtcNow - start).TotalMilliseconds > timeoutMs) break;
                await Task.Delay(10);
            }
        }

        [Fact]
        public void C172_PaneDoFlap_AbreCircuito10()
        {
            var (service, _, _, commands, _, conn, _, aircraft) = CreateFixture(C172Map, new Sequence(0.1));
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: true);
                var defect = service.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste");

                Assert.NotNull(defect);
                Assert.False(defect!.IsGrounding);
                Assert.Contains("CB:10:1", commands);
                service.Stop();
            }
        }

        [Fact]
        public void C152_AbreCircuito5()
        {
            var (service, _, _, commands, _, conn, _, aircraft) = CreateFixture(C152Map, new Sequence());
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: true);
                var defect = service.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste");

                Assert.NotNull(defect);
                Assert.Equal(0, defect!.Parameter); // sem rearme: não consome sorteio
                Assert.Contains("CB:5:1", commands);
                service.Stop();
            }
        }

        [Fact]
        public void SemMapa_NaoEnviaComando()
        {
            var (service, _, _, commands, _, conn, _, aircraft) = CreateFixture(null, new Sequence());
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: true);
                var defect = service.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste");

                Assert.NotNull(defect);
                Assert.DoesNotContain(commands, c => c.StartsWith("CB:", StringComparison.Ordinal));
                Assert.Contains(service.OpenDefects, d => d.Id == defect!.Id);
                service.Stop();
            }
        }

        [Fact]
        public async Task C172_Transitoria_RearmeResolveNoBanco()
        {
            var (service, sim, clock, commands, events, conn, options, aircraft) = CreateFixture(C172Map, new Sequence(0.1));
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: true);
                var defect = service.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste");
                Assert.NotNull(defect);
                Assert.Equal(1, defect!.Parameter);

                commands.Clear();
                sim.InjectDebugBreaker(10, open: true);
                clock.Advance(TimeSpan.FromSeconds(1));
                sim.InjectDebugBreaker(10, open: false);

                Assert.Contains(events, e => e.Event == BreakerFaultEvent.Cleared);
                Assert.Empty(service.OpenDefects);
                Assert.DoesNotContain("CB:10:1", commands);

                await WaitUntilAsync(() =>
                {
                    using var db = new AppDbContext(options);
                    return db.AircraftDefects.Single(d => d.Id == defect.Id).IsResolved;
                });

                using (var db = new AppDbContext(options))
                {
                    var dbDefect = db.AircraftDefects.Single(d => d.Id == defect.Id);
                    Assert.True(dbDefect.IsResolved);
                    Assert.NotNull(dbDefect.ResolvedAtUtc);
                }

                // Modo vigia sincronizando com o banco não traz a pane de volta
                service.Start(aircraft, () => "SOLO", detectNative: false);
                clock.Advance(TimeSpan.FromSeconds(5));
                sim.InjectDebugFailure(default);
                Assert.Empty(service.OpenDefects);
                service.Stop();
            }
        }

        [Fact]
        public void C172_Persistente_SaltaDeNovoDepoisDoTempo()
        {
            // 1) 0.9 = persistente; 2) 0.5 -> 2 + 0.5*(8-2) = 5 s simulados
            var (service, sim, clock, commands, events, conn, _, aircraft) = CreateFixture(C172Map, new Sequence(0.9, 0.5));
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: true);
                service.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste");
                sim.InjectDebugBreaker(10, open: true);
                commands.Clear();

                // Piloto rearma
                clock.Advance(TimeSpan.FromSeconds(1));
                sim.InjectDebugBreaker(10, open: false);
                Assert.DoesNotContain("CB:10:1", commands);

                // 1,9 s depois (< 2 s): ainda fechado
                clock.Advance(TimeSpan.FromSeconds(1.9));
                sim.InjectDebugBreaker(10, open: false);
                Assert.DoesNotContain("CB:10:1", commands);

                // A 4x: mais 1 s real = 4 s simulados (total 5,9 s > 5 s): salta!
                sim.SetDebugData(new SimTelemetry { SimulationRate = 4.0 });
                clock.Advance(TimeSpan.FromSeconds(1.0));
                sim.InjectDebugBreaker(10, open: false);
                Assert.Contains("CB:10:1", commands);
                Assert.Contains(events, e => e.Event == BreakerFaultEvent.TrippedAgain);

                // Novo ciclo a 1x garantindo também janela <= 8 s
                var (s2, sim2, clk2, cmd2, _, conn2, _, ac2) = CreateFixture(C172Map, new Sequence(0.9, 1.0));
                using (conn2)
                {
                    s2.Start(ac2, () => "CRUZEIRO", detectNative: true);
                    s2.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste");
                    sim2.InjectDebugBreaker(10, open: true);
                    cmd2.Clear();
                    clk2.Advance(TimeSpan.FromSeconds(1));
                    sim2.InjectDebugBreaker(10, open: false);
                    clk2.Advance(TimeSpan.FromSeconds(7.9));
                    sim2.InjectDebugBreaker(10, open: false);
                    Assert.DoesNotContain("CB:10:1", cmd2);
                    clk2.Advance(TimeSpan.FromSeconds(0.2));
                    sim2.InjectDebugBreaker(10, open: false);
                    Assert.Contains("CB:10:1", cmd2);
                    s2.Stop();
                }

                service.Stop();
            }
        }

        [Fact]
        public void C152_Fechado_ReabreNaHora()
        {
            var (service, sim, clock, commands, events, conn, _, aircraft) = CreateFixture(C152Map, new Sequence());
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: true);
                var defect = service.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste", parameter: 1);
                Assert.NotNull(defect);
                sim.InjectDebugBreaker(5, open: true);
                commands.Clear();

                clock.Advance(TimeSpan.FromSeconds(1));
                sim.InjectDebugBreaker(5, open: false);

                Assert.Contains("CB:5:1", commands);
                Assert.Contains(events, e => e.Event == BreakerFaultEvent.FuseNotResettable);
                Assert.False(defect!.IsResolved);
                Assert.Single(service.OpenDefects);
                service.Stop();
            }
        }

        [Fact]
        public void Recarregar_ReabreSemContarRearme()
        {
            // Causa transitória: se contasse como rearme do piloto, resolveria a pane
            var (service, sim, clock, commands, events, conn, _, aircraft) = CreateFixture(C172Map, new Sequence(0.1));
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: true);
                service.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste");
                sim.InjectDebugBreaker(10, open: true);
                commands.Clear();

                sim.InjectDebugReload();
                clock.Advance(TimeSpan.FromSeconds(4));
                sim.InjectDebugFailure(default);
                sim.InjectDebugBreaker(10, open: false);
                Assert.DoesNotContain("CB:10:1", commands);

                clock.Advance(TimeSpan.FromSeconds(2));
                sim.InjectDebugFailure(default);
                Assert.Equal(1, commands.Count(c => c == "CB:10:1"));
                Assert.DoesNotContain(events, e => e.Event == BreakerFaultEvent.PilotReset);
                Assert.DoesNotContain(events, e => e.Event == BreakerFaultEvent.Cleared);
                Assert.Single(service.OpenDefects);
                service.Stop();
            }
        }

        [Fact]
        public void Reconectar_EsperaOTituloAntesDeComandar()
        {
            // Causa transitória: a leitura fechada depois de reconectar não pode valer como rearme
            var (service, sim, clock, commands, events, conn, _, aircraft) = CreateFixture(C172Map, new Sequence(0.1));
            using (conn)
            {
                service.Start(aircraft, () => "SOLO", detectNative: true);
                service.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste");
                sim.InjectDebugBreaker(10, open: true);
                commands.Clear();

                sim.DebugMode = false; // cai a conexão
                sim.DebugMode = true;  // volta
                sim.InjectDebugFailure(default);
                sim.InjectDebugBreaker(10, open: false);
                Assert.DoesNotContain(commands, c => c.StartsWith("CB:", StringComparison.Ordinal));
                Assert.Empty(events);

                clock.Advance(TimeSpan.FromSeconds(6));
                sim.InjectDebugFailure(default);
                Assert.Equal(1, commands.Count(c => c == "CB:10:1"));
                Assert.Single(service.OpenDefects);
                service.Stop();
            }
        }

        [Fact]
        public async Task NovoVoo_MantemACausaGravada()
        {
            var (s1, _, _, _, _, conn, options, aircraft) = CreateFixture(C172Map, new Sequence(0.1));
            using (conn)
            {
                s1.Start(aircraft, () => "CRUZEIRO", detectNative: true);
                var recorded = s1.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste");
                Assert.NotNull(recorded);
                Assert.Equal(1, recorded!.Parameter);

                await WaitUntilAsync(() =>
                {
                    using var db = new AppDbContext(options);
                    return db.AircraftDefects.Any(d => d.Id == recorded.Id);
                });
                s1.Stop();

                // Novo serviço (novo voo) com fila VAZIA de sorteio: não pode sortear de novo
                var (s2, sim2, clk2, cmd2, events2, _, _, ac2) = CreateFixture(C172Map, new Sequence(), conn);
                s2.Start(ac2, () => "SOLO", detectNative: true);
                Assert.Contains("CB:10:1", cmd2);
                sim2.InjectDebugBreaker(10, open: true);
                clk2.Advance(TimeSpan.FromSeconds(1));
                sim2.InjectDebugBreaker(10, open: false);

                Assert.Contains(events2, e => e.Event == BreakerFaultEvent.Cleared);
                s2.Stop();
            }
        }

        [Fact]
        public async Task ReparoNoHangar_FechaODisjuntor()
        {
            var (service, sim, clock, commands, _, conn, options, aircraft) = CreateFixture(C172Map, new Sequence(0.9));
            using (conn)
            {
                service.Start(aircraft, () => "SOLO", detectNative: false);
                var defect = service.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste");
                Assert.NotNull(defect);
                Assert.Contains("CB:10:1", commands);

                await WaitUntilAsync(() =>
                {
                    using var db = new AppDbContext(options);
                    return db.AircraftDefects.Any(d => d.Id == defect!.Id);
                });

                using (var db = new AppDbContext(options))
                {
                    var dbDefect = db.AircraftDefects.Single(d => d.Id == defect!.Id);
                    dbDefect.IsResolved = true;
                    dbDefect.ResolvedAtUtc = clock.UtcNow;
                    db.SaveChanges();
                }

                commands.Clear();
                clock.Advance(TimeSpan.FromSeconds(4));
                sim.InjectDebugFailure(default);

                Assert.Contains("CB:10:0", commands);
                Assert.Empty(service.OpenDefects);
                service.Stop();
            }
        }

        [Fact]
        public void InsistirNoRearme_DanificaOChicote()
        {
            // 0.9 = persistente; 0.0 = retrip mínimo (2 s); 0.0 = dano no chicote no 2º rearme
            var (service, sim, clock, commands, events, conn, _, aircraft) = CreateFixture(C172Map, new Sequence(0.9, 0.0, 0.0));
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: true);
                service.Record(DefectCatalog.FlapCircuit, DefectOrigin.Addon, "teste");
                sim.InjectDebugBreaker(10, open: true);

                // 1º rearme: sem dano
                clock.Advance(TimeSpan.FromSeconds(1));
                sim.InjectDebugBreaker(10, open: false);
                Assert.DoesNotContain(events, e => e.Event == BreakerFaultEvent.HarnessDamaged);

                // Salta de novo após 2 s
                clock.Advance(TimeSpan.FromSeconds(2.1));
                sim.InjectDebugBreaker(10, open: false);
                sim.InjectDebugBreaker(10, open: true);
                commands.Clear();

                // 2º rearme: danifica o chicote e abre na hora
                clock.Advance(TimeSpan.FromSeconds(1));
                sim.InjectDebugBreaker(10, open: false);

                Assert.Contains(events, e => e.Event == BreakerFaultEvent.HarnessDamaged);
                Assert.Contains("CB:10:1", commands);
                service.Stop();
            }
        }
    }
}
