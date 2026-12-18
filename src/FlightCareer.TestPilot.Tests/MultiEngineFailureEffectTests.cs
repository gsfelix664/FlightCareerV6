using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Sensors;
using FlightCareer.Domain.Services;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.UI.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    /// <summary>B-32: efeito da pane no simulador, persistência, reaplicação e detecção nativa atingem o motor da peça (1..4).</summary>
    public class MultiEngineFailureEffectTests
    {
        private sealed class Sequence : IRandomSource
        {
            private readonly Queue<double> _values;
            private double _last;
            public Sequence(params double[] values) => _values = new Queue<double>(values);
            public double NextDouble() => _values.Count > 0 ? _last = _values.Dequeue() : _last;
        }

        private sealed class TestDbContextFactory : IDbContextFactory<AppDbContext>
        {
            private readonly DbContextOptions<AppDbContext> _options;
            public TestDbContextFactory(DbContextOptions<AppDbContext> options) => _options = options;
            public AppDbContext CreateDbContext() => new(_options);
        }

        private static readonly ComponentCatalog Components = ComponentCatalog.LoadDefault();
        private static readonly PartCatalog Catalog = PartCatalog.LoadDefault();

        private static (ComponentFlightSession Session, SimConnectService Sim, List<string> Commands, List<AircraftPart> Copies)
            CreateSession(IRandomSource random, EngineClass engineClass = EngineClass.Piston, int engines = 2)
        {
            var sim = new SimConnectService { DebugMode = true };
            var commands = new List<string>();
            sim.CommandTap += commands.Add;

            var copies = Catalog.Parts.Where(d => !d.MinorPart)
                .SelectMany(d => (d.PerEngine && engines > 1 ? Enumerable.Range(1, engines) : new[] { 0 })
                    .Select(i => new AircraftPart { Id = Guid.NewGuid(), PartId = d.Id, EngineIndex = i, Health = 90.0 }))
                .ToList();
            var parts = new PartFlightSession(Catalog, WearRuleCatalog.LoadDefault(),
                new AircraftLimitResolver(Array.Empty<AircraftLimitProfile>(), new Dictionary<string, IReadOnlyList<AircraftLimit>>()),
                Components, random);
            parts.Begin(copies, null, Array.Empty<string>());

            var type = new AircraftType
            {
                Id = Guid.NewGuid(),
                Model = engineClass == EngineClass.Turboprop ? "TestTwinTurboprop" : "TestAircraft",
                FuelType = engineClass == EngineClass.Piston ? "Avgas" : "Jet A-1",
                Type = engineClass == EngineClass.Turboprop ? "Turboprop" : "Geral"
            };

            var session = new ComponentFlightSession(sim, Components, random, Catalog)
            {
                PartsDriven = true,
                PartDamageSink = parts.DamageGroup,
                PartBreakSink = parts.BreakPart,
                PartEngineCount = parts.EngineCount
            };
            session.Begin(Enum.GetValues<ComponentKind>().Select(k => new AircraftComponent { Kind = k, Health = 100.0 }).ToList(), type);
            return (session, sim, commands, copies);
        }

        private static (PersistentFailureService Service, SimConnectService Sim, SensorFrameReader Reader, VirtualClock Clock,
            List<string> Commands, SqliteConnection Connection, DbContextOptions<AppDbContext> Options, PilotAircraft Aircraft)
            CreatePersistentFixture()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            connection.Open();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var pilotId = Guid.NewGuid();
            var typeId = Guid.NewGuid();
            var aircraftId = Guid.NewGuid();
            var type = new AircraftType { Id = typeId, Model = "BE58", Type = "MultiEngine", FuelType = "Avgas", PurchasePrice = 500000 };
            var aircraft = new PilotAircraft
            {
                Id = aircraftId,
                PilotId = pilotId,
                AircraftTypeId = typeId,
                AircraftType = type,
                Prefix = "PP-TWN",
                CurrentLocationICAO = "SBSP",
                Configuration = "Passageiro"
            };

            using (var db = new AppDbContext(options))
            {
                db.Database.EnsureCreated();
                db.AircraftTypes.Add(type);
                db.Pilots.Add(new Pilot { Id = pilotId, Name = "Piloto Teste", CurrentAirportICAO = "SBSP" });
                db.PilotAircrafts.Add(aircraft);
                db.SaveChanges();
            }

            var sim = new SimConnectService { DebugMode = true };
            var commands = new List<string>();
            sim.CommandTap += commands.Add;
            var clock = new VirtualClock(new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc));
            var reader = new SensorFrameReader(sim, new SensorRegistry());
            var service = new PersistentFailureService(sim, new TestDbContextFactory(options), reader, clock);
            return (service, sim, reader, clock, commands, connection, options, aircraft);
        }

        [Fact]
        public void FalhaDoMotor2_EnviaToggleDoMotor2()
        {
            var (session, _, commands, copies) = CreateSession(new Sequence(0.999999));
            var broken = copies.First(p => p.PartId == "engine.cylinders" && p.EngineIndex == 2);
            var mode = Components.Components.Single(c => c.Kind == ComponentKind.Engine).FailureModes.Single(m => m.Id == "engine.ifsd");
            session.PartFailureSource = (_, _, _) => new[] { new PartFailure(broken, ComponentKind.Engine, mode, broken.Health) };

            session.ProcessTick(default, 1.0 / 3600.0);

            Assert.Contains("EVT:TOGGLE_ENGINE2_FAILURE", commands);
            Assert.DoesNotContain("EVT:TOGGLE_ENGINE1_FAILURE", commands);
            var record = Assert.Single(session.History, r => r.Source == "Desgaste");
            Assert.Equal(2, record.EngineIndex);
        }

        [Fact]
        public void FalhaDoMotor1_EnviaToggleDoMotor1()
        {
            var (session, _, commands, copies) = CreateSession(new Sequence(0.999999));
            var broken = copies.First(p => p.PartId == "engine.cylinders" && p.EngineIndex == 1);
            var mode = Components.Components.Single(c => c.Kind == ComponentKind.Engine).FailureModes.Single(m => m.Id == "engine.ifsd");
            session.PartFailureSource = (_, _, _) => new[] { new PartFailure(broken, ComponentKind.Engine, mode, broken.Health) };

            session.ProcessTick(default, 1.0 / 3600.0);

            Assert.Contains("EVT:TOGGLE_ENGINE1_FAILURE", commands);
            Assert.DoesNotContain("EVT:TOGGLE_ENGINE2_FAILURE", commands);
            var record = Assert.Single(session.History, r => r.Source == "Desgaste");
            Assert.Equal(1, record.EngineIndex);
        }

        [Fact]
        public void PecaSemMotor_UsaMotor1()
        {
            var (session, _, commands, copies) = CreateSession(new Sequence(0.999999), engines: 1);
            var broken = copies.First(p => p.PartId == "engine.cylinders");
            broken.EngineIndex = 0;
            var mode = Components.Components.Single(c => c.Kind == ComponentKind.Engine).FailureModes.Single(m => m.Id == "engine.ifsd");
            session.PartFailureSource = (_, _, _) => new[] { new PartFailure(broken, ComponentKind.Engine, mode, broken.Health) };

            session.ProcessTick(default, 1.0 / 3600.0);

            Assert.Contains("EVT:TOGGLE_ENGINE1_FAILURE", commands);
            Assert.DoesNotContain("EVT:TOGGLE_ENGINE2_FAILURE", commands);
        }

        [Fact]
        public void FogoNoMotor2_ApagaComMisturaDoMotor2Cortada()
        {
            var (session, _, commands, copies) = CreateSession(new Sequence(0.999999));
            var broken = copies.First(p => p.PartId == "engine.fuel_injectors" && p.EngineIndex == 2);
            var mode = Components.Components.Single(c => c.Kind == ComponentKind.Engine).FailureModes.Single(m => m.Id == "engine.fire_fuel_line");
            session.PartFailureSource = (_, _, _) => new[] { new PartFailure(broken, ComponentKind.Engine, mode, broken.Health) };

            // Motor 1 cortado, motor 2 com mistura rica: fogo do motor 2 NÃO apaga
            var data = new SimTelemetry { EngineType = 0, MixturePercent = 0.0, FuelPumpSwitch = 0.0 };
            session.UpdateSensorFrame(new SensorFrame(new Dictionary<string, double>
            {
                ["eng-mixture-lever-position:2"] = 100.0,
                ["fuel-pump-switch:2"] = 0.0,
                ["dmg-eng-on-fire:2"] = 1.0
            }, DateTime.UtcNow, 1.0));

            session.ProcessTick(data, 1.0 / 3600.0);
            session.PartFailureSource = (_, _, _) => Array.Empty<PartFailure>();
            for (int i = 0; i < 30; i++) session.ProcessTick(data, 1.0 / 3600.0);

            Assert.Contains("FIRE:2:1", commands);
            Assert.DoesNotContain("FIRE:2:0", commands);
            Assert.True(session.IsEngineOnFire);

            // Agora motor 1 rico, motor 2 cortado por 25 s: fogo do motor 2 APAGA
            data = new SimTelemetry { EngineType = 0, MixturePercent = 100.0, FuelPumpSwitch = 1.0 };
            session.UpdateSensorFrame(new SensorFrame(new Dictionary<string, double>
            {
                ["eng-mixture-lever-position:2"] = 0.0,
                ["fuel-pump-switch:2"] = 0.0,
                ["dmg-eng-on-fire:2"] = 1.0
            }, DateTime.UtcNow, 1.0));

            for (int i = 0; i < 30; i++) session.ProcessTick(data, 1.0 / 3600.0);

            Assert.Contains("FIRE:2:0", commands);
            Assert.DoesNotContain(commands, c => c.StartsWith("FIRE:1:", StringComparison.Ordinal));
            Assert.False(session.IsEngineOnFire);
        }

        [Fact]
        public void OleoDoMotor2_NaoMexeNoMotor1()
        {
            var (session, _, commands, copies) = CreateSession(new Sequence(0.999999));
            var broken = copies.First(p => p.PartId == "oil.pump" && p.EngineIndex == 2);
            var mode = Components.Components.Single(c => c.Kind == ComponentKind.Oil).FailureModes
                .First(m => m.Effect == FailureEffect.OilLeak);
            session.PartFailureSource = (_, _, _) => new[] { new PartFailure(broken, ComponentKind.Oil, mode, broken.Health) };

            session.UpdateSensorFrame(new SensorFrame(new Dictionary<string, double>
            {
                ["eng-combustion:2"] = 1.0,
                ["oil-leaked-percent:2"] = 95.0
            }, DateTime.UtcNow, 1.0));

            session.ProcessTick(new SimTelemetry { EngineRunning = 1.0, OilLeakedPercent = 100.0 }, 1.0 / 3600.0);

            Assert.Contains(commands, c => c.StartsWith("OIL:2:", StringComparison.Ordinal));
            Assert.DoesNotContain(commands, c => c.StartsWith("OIL:1:", StringComparison.Ordinal));
        }

        [Fact]
        public void AlternadorDoMotor2()
        {
            var (session, _, commands, copies) = CreateSession(new Sequence(0.999999));
            var broken = copies.First(p => p.PartId == "electrical.alternator" && p.EngineIndex == 2);
            var mode = Components.Components.Single(c => c.Kind == ComponentKind.Electrical).FailureModes
                .First(m => m.Effect == FailureEffect.AlternatorOff);
            session.PartFailureSource = (_, _, _) => new[] { new PartFailure(broken, ComponentKind.Electrical, mode, broken.Health) };

            session.ProcessTick(default, 1.0 / 3600.0);

            Assert.Contains("EVT:ELECTRICAL_BUS_TO_ALTERNATOR_CONNECTION_TOGGLE:1:2", commands);
            Assert.DoesNotContain("EVT:ELECTRICAL_BUS_TO_ALTERNATOR_CONNECTION_TOGGLE:1:1", commands);
        }

        [Fact]
        public void MagnetoDoMotor2()
        {
            var sim = new SimConnectService { DebugMode = true };
            var commands = new List<string>();
            sim.CommandTap += commands.Add;
            var actuator = new SimFailureActuator(sim, new Sequence(0.999999));
            actuator.Apply(FailureEffect.MagnetoLeft, 0, default, engineIndex: 2);
            actuator.UpdateSensorFrame(new SensorFrame(new Dictionary<string, double>
            {
                ["eng-combustion:2"] = 1.0,
                ["eng-starter-active:2"] = 0.0,
                ["eng-left-magneto:2"] = 1.0,
                ["eng-right-magneto:2"] = 1.0
            }, DateTime.UtcNow, 1.0));

            // Motor 1 funcionando também: só deve atuar no magneto 2
            actuator.Process(new SimTelemetry { EngineRunning = 1.0, LeftMagneto = 1.0, RightMagneto = 1.0 }, 1.0 / 3600.0, null, null);

            Assert.Contains("EVT:MAGNETO2_RIGHT", commands);
            Assert.DoesNotContain(commands, c => c.StartsWith("EVT:MAGNETO1_", StringComparison.Ordinal));

            // E na vigilância do PersistentFailureService (WriteMagneto para o motor 2)
            var (service, _, reader, _, pCommands, conn, _, aircraft) = CreatePersistentFixture();
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: false);
                service.Record(DefectCatalog.MagnetoLeft, DefectOrigin.Addon, "teste", engineIndex: 2);
                reader.InjectDebugFrame(new SensorFrame(new Dictionary<string, double>
                {
                    ["eng-left-magneto:2"] = 1.0
                }, DateTime.UtcNow, 1.0));

                Assert.Contains("MAG:2:L:0", pCommands);
                Assert.DoesNotContain(pCommands, c => c.StartsWith("MAG:1:", StringComparison.Ordinal));
                service.Stop();
            }
        }

        [Fact]
        public void SetFailure_Motor2_DuasVezes_EnviaUmSo()
        {
            var sim = new SimConnectService { DebugMode = true };
            var commands = new List<string>();
            sim.CommandTap += commands.Add;

            sim.SetFailure("TOGGLE_ENGINE2_FAILURE");
            sim.SetFailure("TOGGLE_ENGINE2_FAILURE");

            Assert.Equal(1, commands.Count(c => c == "EVT:TOGGLE_ENGINE2_FAILURE"));
        }

        [Fact]
        public void ClearSimFailures_Motor2_EnviaUmToggleSo()
        {
            var sim = new SimConnectService { DebugMode = true };
            var commands = new List<string>();
            sim.CommandTap += commands.Add;

            sim.SetFailure("TOGGLE_ENGINE2_FAILURE");
            commands.Clear();

            sim.ClearSimFailures();

            Assert.Equal(1, commands.Count(c => c == "EVT:TOGGLE_ENGINE2_FAILURE"));
        }

        [Fact]
        public void ClearSimFailures_Motor2JaReparado_NaoEnvia()
        {
            var sim = new SimConnectService { DebugMode = true };
            var commands = new List<string>();
            sim.CommandTap += commands.Add;

            sim.SetFailure("TOGGLE_ENGINE2_FAILURE");
            sim.ReportEngineFailed(2, false);
            commands.Clear();

            sim.ClearSimFailures();

            Assert.DoesNotContain("EVT:TOGGLE_ENGINE2_FAILURE", commands);
        }

        [Fact]
        public void DuasFalhasDeMotor_AbremDuasPanes()
        {
            var (service, _, _, _, _, conn, _, aircraft) = CreatePersistentFixture();
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: true);

                var d1 = service.Record(DefectCatalog.EngineFailure, DefectOrigin.Addon, "motor 1", alreadyInjected: true, engineIndex: 1);
                var d2 = service.Record(DefectCatalog.EngineFailure, DefectOrigin.Addon, "motor 2", alreadyInjected: true, engineIndex: 2);

                Assert.NotNull(d1);
                Assert.NotNull(d2);
                Assert.Equal(2, service.OpenDefects.Count);
                Assert.Equal(1, d1!.EngineIndex);
                Assert.Equal(2, d2!.EngineIndex);
                service.Stop();
            }
        }

        [Fact]
        public void MesmaFalhaNoMesmoMotor_AbreUma()
        {
            var (service, _, _, _, _, conn, _, aircraft) = CreatePersistentFixture();
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: true);

                var first = service.Record(DefectCatalog.EngineFailure, DefectOrigin.Addon, "addon", alreadyInjected: true, engineIndex: 2);
                var second = service.Record(DefectCatalog.EngineFailure, DefectOrigin.Native, "nativa", alreadyInjected: true, engineIndex: 2);

                Assert.NotNull(first);
                Assert.Null(second);
                Assert.Single(service.OpenDefects);
                service.Stop();
            }
        }

        [Fact]
        public void DeteccaoNativa_Motor2_PorBorda()
        {
            var (service, _, reader, _, _, conn, _, aircraft) = CreatePersistentFixture();
            using (conn)
            {
                service.Start(aircraft, () => "CRUZEIRO", detectNative: true);

                // Primeira leitura já em 1: serve como referência e NÃO registra
                reader.InjectDebugFrame(new SensorFrame(new Dictionary<string, double>
                {
                    ["dmg-eng-failed:2"] = 1.0,
                    ["dmg-eng-failed:3"] = 0.0
                }, DateTime.UtcNow, 1.0));
                Assert.Empty(service.OpenDefects);

                // Borda 0 -> 1 no motor 3 não confundida; agora testa borda 0 -> 1 no motor 2:
                reader.InjectDebugFrame(new SensorFrame(new Dictionary<string, double>
                {
                    ["dmg-eng-failed:2"] = 0.0,
                    ["dmg-eng-failed:3"] = 0.0
                }, DateTime.UtcNow, 1.0));
                Assert.Empty(service.OpenDefects);

                reader.InjectDebugFrame(new SensorFrame(new Dictionary<string, double>
                {
                    ["dmg-eng-failed:2"] = 1.0,
                    ["dmg-eng-failed:3"] = 0.0
                }, DateTime.UtcNow, 1.0));

                var defect = Assert.Single(service.OpenDefects);
                Assert.Equal(DefectCatalog.EngineFailure, defect.Code);
                Assert.Equal(2, defect.EngineIndex);
                Assert.Contains("ENG FAILED:2", defect.Cause);
                service.Stop();
            }
        }

        [Fact]
        public void PaneDoMotor2_ReaplicadaAoRecarregar_ELiberadaNoReparo()
        {
            var (service, sim, reader, clock, commands, conn, options, aircraft) = CreatePersistentFixture();
            using (conn)
            {
                service.Start(aircraft, () => "SOLO", detectNative: false);
                var defect = service.Record(DefectCatalog.EngineFailure, DefectOrigin.Addon, "teste", alreadyInjected: true, engineIndex: 2);
                Assert.NotNull(defect);
                commands.Clear();

                // Sim recarrega aeronave -> zera falhas -> após 5 s, o serviço reaplica a pane do motor 2
                sim.InjectDebugReload();
                clock.Advance(TimeSpan.FromSeconds(6));
                reader.InjectDebugFrame(new SensorFrame(new Dictionary<string, double>
                {
                    ["dmg-eng-failed:2"] = 0.0
                }, clock.UtcNow, 1.0));

                Assert.Contains("EVT:TOGGLE_ENGINE2_FAILURE", commands);
                Assert.DoesNotContain("EVT:TOGGLE_ENGINE1_FAILURE", commands);

                // Oficina resolve a pane no banco; 3 s depois o modo vigia sincroniza e libera o motor 2
                commands.Clear();
                using (var db = new AppDbContext(options))
                {
                    var dbDefect = db.AircraftDefects.Single(d => d.Id == defect!.Id);
                    dbDefect.IsResolved = true;
                    dbDefect.ResolvedAtUtc = clock.UtcNow;
                    db.SaveChanges();
                }

                // Sim confirma que o motor 2 está falhado no momento da liberação
                clock.Advance(TimeSpan.FromSeconds(4));
                reader.InjectDebugFrame(new SensorFrame(new Dictionary<string, double>
                {
                    ["dmg-eng-failed:2"] = 1.0
                }, clock.UtcNow, 1.0));

                Assert.Equal(1, commands.Count(c => c == "EVT:TOGGLE_ENGINE2_FAILURE"));
                Assert.Empty(service.OpenDefects);
                service.Stop();
            }
        }

        [Fact]
        public void AveComEfeito_VaiParaOMotorSorteado()
        {
            // Bimotor turboprop:
            // 1) chance birdStrike: 0.0 (< p)
            // 2) peso dos outcomes (45 + 5 + 35 + 15 = 100): 0.47 * 100 = 47 -> cai em bird.engine_fire (EngineFire)
            // 3) dano entre 30 e 60: 0.0
            // 4) PickEventEngine para 2 motores: 0.9 -> motor 2
            var (session, _, commands, copies) = CreateSession(
                new Sequence(0.0, 0.47, 0.0, 0.9, 0.999999),
                engineClass: EngineClass.Turboprop,
                engines: 2);

            session.ProcessTick(new SimTelemetry { Altitude = 1000.0, Airspeed = 120.0, EngineType = 5.0 }, 1.0 / 3600.0);

            Assert.Contains("FIRE:2:1", commands);
            Assert.DoesNotContain("FIRE:1:1", commands);
            var record = Assert.Single(session.History, r => r.Source == "Evento externo");
            Assert.Equal(2, record.EngineIndex);
            Assert.All(copies.Where(p => p.EngineIndex == 2 && Catalog.Get(p.PartId)!.Group == "engine"),
                p => Assert.Equal(60.0, p.Health));
            Assert.All(copies.Where(p => p.EngineIndex == 1 && Catalog.Get(p.PartId)!.Group == "engine"),
                p => Assert.Equal(90.0, p.Health));
        }
    }
}
