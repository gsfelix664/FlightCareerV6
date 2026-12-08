using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Sensors;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Engine;
using FlightCareer.TestPilot.Fuzz;
using FlightCareer.TestPilot.Scenarios;
using FlightCareer.TestPilot.Scenarios.Mutations;
using FlightCareer.UI.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    public sealed class RouteMutationTests
    {
        private static readonly JsonSerializerOptions JsonOpts = new() { IncludeFields = true };

        private static ShortFlightSpec CreateDefaultSpec() => new(
            StartUtc: new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc),
            OriginLat: -23.0000,
            OriginLon: -46.0000,
            OriginElevFt: 2000,
            DestLat: -22.8000,
            DestLon: -46.0000,
            DestElevFt: 2100,
            Title: "C172SP G1000 Passengers",
            StartFuelGallons: 35,
            TouchdownFpm: 150);

        private static MutationContext CreateTestContext() => new(
            new[]
            {
                new AirportPoint("TSTA", -23.0000, -46.0000, 2000, 4000, "small_airport"),
                new AirportPoint("TSTB", -22.8000, -46.0000, 2100, 4000, "small_airport"),
                new AirportPoint("TSTC", -22.8000, -45.8000, 2450, 4500, "medium_airport")
            },
            ComponentCatalog.LoadDefault().Landing);

        [Theory]
        [InlineData("divert", MutationKind.Divert, null, null)]
        [InlineData("divert=12", MutationKind.Divert, 12.0, null)]
        [InlineData("offfield", MutationKind.OffField, null, null)]
        [InlineData("stopgo", MutationKind.StopGo, null, null)]
        [InlineData("stopgo=5@1", MutationKind.StopGo, 5.0, 1)]
        [InlineData("stopgo=@2", MutationKind.StopGo, null, 2)]
        [InlineData("stopgo@2", MutationKind.StopGo, null, 2)]
        [InlineData("groundfuel=20", MutationKind.GroundFuel, 20.0, null)]
        [InlineData("groundfuel", MutationKind.GroundFuel, null, null)]
        public void MutationSpec_ParseRouteTokens(
            string raw,
            MutationKind expectedKind,
            double? expectedValue,
            int? expectedIndex)
        {
            var items = MutationSpec.Parse(raw);
            var item = Assert.Single(items);
            Assert.Equal(expectedKind, item.Kind);
            Assert.Equal(expectedValue, item.Value);
            Assert.Equal(expectedIndex, item.TouchdownIndex);
        }

        [Theory]
        [InlineData("divert=1")]
        [InlineData("divert=200")]
        [InlineData("stopgo=0")]
        [InlineData("stopgo=70")]
        [InlineData("groundfuel=0")]
        [InlineData("offfield=3")]
        [InlineData("divert;offfield")]
        public void MutationSpec_ParseRouteTokens_Invalid_Throws(string raw)
        {
            Assert.Throws<ArgumentException>(() => MutationSpec.Parse(raw));
        }

        [Fact]
        public void Divert_TranslatesOnlyFinalSegment()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var original = FlightTimeline.Build(inputs, frames);
            var context = CreateTestContext();

            var result = TimelineMutator.Apply(original, MutationSpec.Parse("divert=11"), new SystemRandomSource(1), context);

            Assert.NotNull(result.Route);
            Assert.Equal("TSTC", result.Route!.DivertIcao);

            var origTels = original.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>())).ToList();
            var mutTels = result.Timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>())).ToList();
            Assert.Equal(origTels.Count, mutTels.Count);

            var takeoff = FlightPhases.FindFirstTakeoffUtc(original)!.Value;
            var rollout = GroundSegments.Find(original).Rollouts[^1];
            DateTime r1 = rollout.StartUtc.AddSeconds(-120.0);

            // Antes de R0 (primeiros 20 s pós-decolagem), posições permanecem iguais
            bool sawBeforeR0 = false;
            bool sawAfterR1 = false;
            double? expectedVLat = null;
            double? expectedVLon = null;
            for (int i = 0; i < origTels.Count; i++)
            {
                if (origTels[i].Utc <= takeoff.AddSeconds(20.0))
                {
                    sawBeforeR0 = true;
                    Assert.Equal(origTels[i].Tel.Latitude, mutTels[i].Tel.Latitude, precision: 6);
                    Assert.Equal(origTels[i].Tel.Longitude, mutTels[i].Tel.Longitude, precision: 6);
                }

                if (origTels[i].Utc >= r1)
                {
                    sawAfterR1 = true;
                    double dLat = mutTels[i].Tel.Latitude - origTels[i].Tel.Latitude;
                    double dLon = mutTels[i].Tel.Longitude - origTels[i].Tel.Longitude;
                    expectedVLat ??= dLat;
                    expectedVLon ??= dLon;
                    Assert.Equal(expectedVLat.Value, dLat, precision: 6);
                    Assert.Equal(expectedVLon.Value, dLon, precision: 6);
                    Assert.Equal(origTels[i].Tel.Altitude + 350.0, mutTels[i].Tel.Altitude, precision: 3);
                }
            }
            Assert.True(sawBeforeR0);
            Assert.True(sawAfterR1);

            // PositionJumpDetector não acusa salto em nenhum passo
            var jumpDetector = new PositionJumpDetector();
            for (int i = 0; i < mutTels.Count; i++)
            {
                double dt = i == 0 ? 0.0 : (mutTels[i].Utc - mutTels[i - 1].Utc).TotalSeconds;
                var verdict = jumpDetector.Update(
                    mutTels[i].Tel.Latitude,
                    mutTels[i].Tel.Longitude,
                    mutTels[i].Tel.GroundSpeed,
                    dt,
                    mutTels[i].Tel.SimulationRate,
                    slewActive: false);
                Assert.False(verdict.Detected, $"Salto indevido em {mutTels[i].Utc:HH:mm:ss}: {verdict.DistanceMeters:F0} m > {verdict.AllowedMeters:F0} m");
            }

            var finalTel = result.Timeline.FinalGroundTel()!.Value;
            var positions = context.Airports.Select(a => new AirportPosition(a.Icao, a.Latitude, a.Longitude, a.LongestRunwayFt)).ToList();
            var resolved = AirportLandingResolver.Resolve(finalTel.Latitude, finalTel.Longitude, positions, context.Landing);
            Assert.NotNull(resolved);
            Assert.Equal("TSTC", resolved!.Icao);
            Assert.False(resolved.IsOffField);
        }

        [Fact]
        public void OffField_FinalPositionOutsideEveryRadius()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var original = FlightTimeline.Build(inputs, frames);
            var context = CreateTestContext();

            var result = TimelineMutator.Apply(original, MutationSpec.Parse("offfield"), new SystemRandomSource(7), context);

            Assert.NotNull(result.Route);
            Assert.True(result.Route!.OffField);

            var finalTel = result.Timeline.FinalGroundTel()!.Value;
            var rolloutUtc = GroundSegments.Find(original).Rollouts[^1].StartUtc;
            var tdTel = result.Timeline.Events
                .First(e => e.Utc >= rolloutUtc && e.Input is { Kind: "tel" })
                .Input!.As<SimTelemetry>();

            var positions = context.Airports.Select(a => new AirportPosition(a.Icao, a.Latitude, a.Longitude, a.LongestRunwayFt)).ToList();
            var resolved = AirportLandingResolver.Resolve(finalTel.Latitude, finalTel.Longitude, positions, context.Landing);
            Assert.NotNull(resolved);
            Assert.True(resolved!.IsOffField);

            foreach (var a in context.Airports)
            {
                double minClear = AirportLandingResolver.RadiusFor(a.LongestRunwayFt, context.Landing) + 1.0;
                Assert.True(LocationUtils.CalculateDistance(finalTel.Latitude, finalTel.Longitude, a.Latitude, a.Longitude) > minClear);
                Assert.True(LocationUtils.CalculateDistance(tdTel.Latitude, tdTel.Longitude, a.Latitude, a.Longitude) > minClear);
            }
        }

        [Fact]
        public void StopGo_InsertsStopAndShifts()
        {
            var original = BuildTglAndFinalTimeline(out DateTime tglStopUtc, out DateTime postTglUtc);
            double origDurationSec = (original.Events[^1].Utc - original.StartUtc).TotalSeconds;

            var result = TimelineMutator.Apply(original, MutationSpec.Parse("stopgo=5@1"), new SystemRandomSource(5));

            Assert.NotNull(result.Route);
            Assert.Equal(5.0, result.Route!.StopMinutes);

            double deltaSec = 300.0;
            double newDurationSec = (result.Timeline.Events[^1].Utc - result.Timeline.StartUtc).TotalSeconds;
            Assert.Equal(origDurationSec + deltaSec, newDurationSec, precision: 3);

            // Eventos após S deslocados exatamente +300 s
            DateTime shiftedPostTglUtc = postTglUtc.AddSeconds(deltaSec);
            Assert.Contains(result.Timeline.Events, e => e.Utc == shiftedPostTglUtc && e.Input is { Kind: "tel" });

            DateTime stopEndUtc = tglStopUtc.AddSeconds(deltaSec);
            var stopTels = result.Timeline.Events
                .Where(e => e.Utc > tglStopUtc && e.Utc <= stopEndUtc && e.Input is { Kind: "tel" })
                .Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>()))
                .ToList();
            Assert.Equal(300, stopTels.Count);

            var pauseDetector = new SimPauseDetector();
            for (int i = 0; i < stopTels.Count; i++)
            {
                var tel = stopTels[i].Tel;
                Assert.Equal(0.0, tel.GroundSpeed, precision: 6);
                Assert.InRange(tel.Airspeed, 0.0, 1.0);
                Assert.True(tel.IsOnGround);
                Assert.True(tel.IsEngineRunning);
                Assert.Equal(0.0, tel.ParkingBrake, precision: 6);
                Assert.InRange(tel.EngineRPM, 690.0, 1110.0);

                if (i > 0)
                {
                    Assert.NotEqual(stopTels[i - 1].Tel.EngineRPM, tel.EngineRPM);
                }

                double dt = i == 0 ? 1.0 : (stopTels[i].Utc - stopTels[i - 1].Utc).TotalSeconds;
                bool paused = pauseDetector.Update(
                    simPausedEvent: false,
                    onGround: tel.IsOnGround,
                    isEngineRunning: tel.IsEngineRunning,
                    engineRpm: tel.EngineRPM,
                    airspeed: tel.Airspeed,
                    groundSpeed: tel.GroundSpeed,
                    latitude: tel.Latitude,
                    longitude: tel.Longitude,
                    altitude: tel.Altitude,
                    wallDtSeconds: dt);
                Assert.False(paused);
                Assert.False(pauseDetector.IsFrozen);
            }

            var stopFast = result.Timeline.Events
                .Where(e => e.Utc > tglStopUtc && e.Utc <= stopEndUtc && e.Input is { Kind: "fast" })
                .ToList();
            Assert.True(stopFast.Count >= 1190);
            Assert.True((stopFast[0].Utc - tglStopUtc).TotalSeconds > 0.25);

            var stopFrames = result.Timeline.Events
                .Where(e => e.Utc > tglStopUtc && e.Utc <= stopEndUtc && e.Frame != null)
                .Select(e => e.Frame!)
                .ToList();
            Assert.Equal(300, stopFrames.Count);
            Assert.All(stopFrames, f => Assert.Equal(0.0, f.Values["ground-velocity"], precision: 6));
        }

        [Fact]
        public void StopGo_FindsTglWithBounce()
        {
            var startUtc = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
            var inputs = new List<SimInputEntry>();
            var frames = new List<SensorFrame>();

            // 0..9: solo origem; 10..29: no ar 1;
            // 30..38: TGL #1 com quique (30..31 solo, 32..33 quique 2 s no ar, 34..38 solo, min GS em t=36);
            // 39..59: no ar 2 (21 s); 60..64: TGL #2 limpo (5 s); 65..84: no ar 3 (20 s); 85..120: pouso final
            for (int t = 0; t <= 120; t++)
            {
                bool onGround = t < 10 || (t >= 30 && t <= 31) || (t >= 34 && t <= 38) || (t >= 60 && t <= 64) || t >= 85;
                double gs = onGround ? (t >= 34 && t <= 38 ? 20.0 + Math.Abs(t - 36) * 5.0 : (t >= 85 ? 0.0 : 30.0)) : 75.0;
                DateTime utc = startUtc.AddSeconds(t);

                var tel = new SimTelemetry
                {
                    Title = "Cessna C152",
                    Latitude = -23.0 + (t * 0.001),
                    Longitude = -46.0,
                    Altitude = onGround ? 2000.0 : 2500.0,
                    GroundSpeed = gs,
                    Airspeed = gs,
                    OnGround = onGround ? 1.0 : 0.0,
                    EngineRunning = 1.0,
                    EngineRPM = onGround ? 900.0 : 2300.0,
                    SimulationRate = 1.0
                };
                inputs.Add(new SimInputEntry(t, "tel", JsonSerializer.SerializeToElement(tel, JsonOpts)) { Utc = utc });
                frames.Add(new SensorFrame(
                    new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["ctx-sim-on-ground"] = onGround ? 1.0 : 0.0,
                        ["ground-velocity"] = gs,
                        ["eng-rpm:1"] = tel.EngineRPM
                    },
                    utc,
                    1.0));
            }

            var timeline = FlightTimeline.Build(inputs, frames);

            // @1 deve achar o TGL #1 (com quique às 12:00:30) e @2 deve achar o TGL #2 (às 12:01:00)
            var r1 = TimelineMutator.Apply(timeline, MutationSpec.Parse("stopgo=2@1"), new SystemRandomSource(1));
            Assert.NotNull(r1.Route);
            Assert.Equal(2.0, r1.Route!.StopMinutes);
            Assert.Contains(r1.ActiveMutationDescriptions, d => d.Contains("stopgo=2min@1 (TGL às 12:00:30)", StringComparison.Ordinal));

            var r2 = TimelineMutator.Apply(timeline, MutationSpec.Parse("stopgo=2@2"), new SystemRandomSource(1));
            Assert.NotNull(r2.Route);
            Assert.Equal(2.0, r2.Route!.StopMinutes);
            Assert.Contains(r2.ActiveMutationDescriptions, d => d.Contains("stopgo=2min@2 (TGL às 12:01:00)", StringComparison.Ordinal));
        }

        [Fact]
        public void GroundFuel_RampsAllFuelFields()
        {
            // Caso 1: sem stopgo (abastece no fim)
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var original = FlightTimeline.Build(inputs, frames);
            var resEnd = TimelineMutator.Apply(original, MutationSpec.Parse("groundfuel=10"), new SystemRandomSource(1));
            Assert.NotNull(resEnd.Route);
            Assert.Equal(10.0, resEnd.Route!.FuelAddedGallons);
            AssertFuelRampedCleanly(original, resEnd.Timeline, addedGallons: 10.0);

            // Caso 2: com stopgo (abastece na escala)
            var tglBase = BuildTglAndFinalTimeline(out DateTime stopUtc, out _);
            var resStop = TimelineMutator.Apply(tglBase, MutationSpec.Parse("stopgo=4@1;groundfuel=8"), new SystemRandomSource(2));
            Assert.NotNull(resStop.Route);
            Assert.Equal(4.0, resStop.Route!.StopMinutes);
            Assert.Equal(8.0, resStop.Route!.FuelAddedGallons);

            var stopTels = resStop.Timeline.Events
                .Where(e => e.Utc > stopUtc && e.Utc <= stopUtc.AddMinutes(4) && e.Input is { Kind: "tel" })
                .Select(e => e.Input!.As<SimTelemetry>())
                .ToList();
            Assert.True(stopTels[^1].FuelTotalGallons - stopTels[0].FuelTotalGallons >= 7.5);

            var lastWeight = resStop.Timeline.Events.Last(e => e.Input is { Kind: "weight" }).Input!.As<SimWeightState>();
            var origLastWeight = tglBase.Events.Last(e => e.Input is { Kind: "weight" }).Input!.As<SimWeightState>();
            Assert.Equal(origLastWeight.FuelTotalGallonsEx1 + 8.0, lastWeight.FuelTotalGallonsEx1, precision: 3);

            var lastFuel = resStop.Timeline.Events.Last(e => e.Input is { Kind: "fuel" }).Input!.As<SimFuelState>();
            var origLastFuel = tglBase.Events.Last(e => e.Input is { Kind: "fuel" }).Input!.As<SimFuelState>();
            Assert.Equal(origLastFuel.FuelUsedSinceStart1, lastFuel.FuelUsedSinceStart1, precision: 6);
            Assert.True(lastFuel.FuelSystemTankQuantity1 <= lastFuel.FuelSystemTankUsableCapacity1 + 1e-6);
            Assert.True(lastFuel.FuelSystemTankQuantity2 <= lastFuel.FuelSystemTankUsableCapacity2 + 1e-6);
        }

        [Fact]
        public void RouteMutations_SameSeed_SameTimeline()
        {
            var baseTimeline = BuildTglAndFinalTimeline(out _, out _);
            var context = CreateTestContext();
            var spec = MutationSpec.Parse("divert;stopgo;groundfuel");

            var r1 = TimelineMutator.Apply(baseTimeline, spec, new SystemRandomSource(31), context);
            var r2 = TimelineMutator.Apply(baseTimeline, spec, new SystemRandomSource(31), context);
            var r3 = TimelineMutator.Apply(baseTimeline, spec, new SystemRandomSource(32), context);

            Assert.Equal(r1.ActiveMutationDescriptions, r2.ActiveMutationDescriptions);
            Assert.Equal(r1.ScenarioLog, r2.ScenarioLog);
            Assert.Equal(r1.Route, r2.Route);
            Assert.NotEqual(r1.ActiveMutationDescriptions, r3.ActiveMutationDescriptions);
        }

        [Fact]
        public async Task Replay_Divert_ContractStaysAndNotPaid()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            // TSTC a ~8,0 NM a leste de TSTB (mais perto de 8 NM que TSTA=12 NM, garantindo escolha determinística de TSTC)
            await AddAirportAsync(db.DbPath, "TSTC", -22.8000, -45.8550, 2450, 4500, "medium_airport");
            string outDir = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            try
            {
                var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
                var timeline = FlightTimeline.Build(inputs, frames);

                var result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    UseOutDirDirectly = true,
                    Seed = 1,
                    Mutations = "divert=8"
                }, timeline));

                Assert.True(result.Finished);
                Assert.NotNull(result.Outcome);
                Assert.Equal("TSTC", result.Outcome!.Destination);
                Assert.False(result.Outcome.IsOffFieldLanding);
                Assert.Equal("TSTC", result.After!.AircraftLocationIcao);
                Assert.True(result.After.MissionIsAccepted);

                var checks = FlightAuditor.Audit(result);
                var divertCheck = Assert.Single(checks, c => c.Id == "cenario_divert");
                Assert.Equal(AuditStatus.Ok, divertCheck.Status);
                var fuelPaid = Assert.Single(checks, c => c.Id == "combustivel_pago");
                Assert.Equal(AuditStatus.Ok, fuelPaid.Status);
                Assert.Empty(checks.Where(c => c.Class == AuditClass.Invariante && c.Status == AuditStatus.Falha));
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
            }
        }

        [Fact]
        public async Task Replay_OffField_IsOffField()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            string outDir = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            try
            {
                var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
                var timeline = FlightTimeline.Build(inputs, frames);

                var result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    UseOutDirDirectly = true,
                    Seed = 1,
                    Mutations = "offfield"
                }, timeline));

                Assert.True(result.Finished);
                Assert.NotNull(result.Outcome);
                Assert.True(result.Outcome!.IsOffFieldLanding);

                var checks = FlightAuditor.Audit(result);
                var offCheck = Assert.Single(checks, c => c.Id == "cenario_offfield");
                Assert.Equal(AuditStatus.Ok, offCheck.Status);
                Assert.Empty(checks.Where(c => c.Class == AuditClass.Invariante && c.Status == AuditStatus.Falha));
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
            }
        }

        [Fact]
        public async Task Replay_GroundFuel_AfterLanding_InvalidatesAndStaysOutOfHangar()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            string outDir = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            try
            {
                var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
                var timeline = FlightTimeline.Build(inputs, frames);

                var result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    UseOutDirDirectly = true,
                    Seed = 1,
                    Mutations = "groundfuel=10"
                }, timeline));

                Assert.True(result.Finished);
                Assert.False(result.Cancelled);
                Assert.InRange(result.UnpaidFuelGallons, 9.0, 10.05);
                Assert.True(result.After!.FuelAmount <= result.Before!.FuelAmount + 1.0);
                Assert.DoesNotContain(result.After.Transactions, t =>
                    t.Type == TransactionType.Expense &&
                    string.Equals(t.Category, "Combustível", StringComparison.OrdinalIgnoreCase));
                Assert.Contains(result.Alerts, a => a.Contains("VOO INVALIDADO", StringComparison.OrdinalIgnoreCase));
                Assert.Contains(result.Alerts, a => a.Contains("COMBUSTÍVEL NÃO PAGO", StringComparison.OrdinalIgnoreCase));

                var checks = FlightAuditor.Audit(result);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "saldo").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "combustivel_pago").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "combustivel_hangar").Status);
                Assert.DoesNotContain(checks, c => c.Class == AuditClass.Invariante && c.Status == AuditStatus.Falha);
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
            }
        }

        [Fact]
        public async Task Replay_StopGoGroundFuel_CancelsMonitoringAtStop()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            string outDir = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            try
            {
                var timeline = BuildTglAndFinalTimeline(out _, out _);

                var result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    UseOutDirDirectly = true,
                    Seed = 2,
                    Mutations = "stopgo=4@1;groundfuel=8"
                }, timeline));

                Assert.True(result.Cancelled);
                Assert.False(result.Finished);
                Assert.InRange(result.UnpaidFuelGallons, 7.0, 8.05);
                Assert.True(result.After!.FuelAmount <= result.Before!.FuelAmount + 1.0);
                Assert.DoesNotContain(result.After.Transactions, t =>
                    t.Type == TransactionType.Expense &&
                    string.Equals(t.Category, "Combustível", StringComparison.OrdinalIgnoreCase));
                Assert.Contains(result.Alerts, a => a.Contains("VOO INVALIDADO", StringComparison.OrdinalIgnoreCase));

                var checks = FlightAuditor.Audit(result);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "saldo").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "combustivel_pago").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "combustivel_hangar").Status);
                Assert.DoesNotContain(checks, c => c.Class == AuditClass.Invariante && c.Status == AuditStatus.Falha);
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
            }
        }

        [Fact]
        public void Fuzz_RouteCombos_Sampled()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var timeline = FlightTimeline.Build(inputs, frames);
            var seeds = new[] { new SeedFlight("curto", "curto-input.jsonl.gz", timeline, "C172SP G1000 Passengers", "C172SP G1000") };
            var hangar = new[] { new HangarAircraft("PT-TST", "C172SP G1000") };

            int routeCases = 0;
            for (int i = 0; i < 40; i++)
            {
                var c = FuzzCaseSampler.Sample(7, i, seeds, hangar);
                var tokens = c.Mutacoes.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (tokens.Any(t => FuzzProfile.RouteMutationTokens.Contains(t, StringComparer.OrdinalIgnoreCase)))
                {
                    routeCases++;
                }
            }

            Assert.InRange(routeCases, 5, 20);
        }

        [Fact]
        public void Fuzz_CompatibleAircraft_NeverSamplesDifferentModel()
        {
            var (c152Inputs, c152Frames) = ShortFlightScenario.Build(CreateDefaultSpec() with { Title = "Cessna C152" });
            var c152Seed = new SeedFlight("c152", "c152-input.jsonl.gz", FlightTimeline.Build(c152Inputs, c152Frames), "Cessna C152");

            var (c172Inputs, c172Frames) = ShortFlightScenario.Build(CreateDefaultSpec() with { Title = "C172SP G1000 Passengers" });
            var c172Seed = new SeedFlight("c172", "c172-input.jsonl.gz", FlightTimeline.Build(c172Inputs, c172Frames), "C172SP G1000 Passengers");

            var hangar = new[]
            {
                new HangarAircraft("PR-NMS", "Cessna C152"),
                new HangarAircraft("PS-CIB", "Beechcraft King Air")
            };

            for (int i = 0; i < 100; i++)
            {
                var c152Case = FuzzCaseSampler.Sample(11, i, new[] { c152Seed }, hangar);
                Assert.True(c152Case.Aviao == null || c152Case.Aviao == "PR-NMS");
                Assert.NotEqual("PS-CIB", c152Case.Aviao);
            }

            for (int i = 0; i < 50; i++)
            {
                var c172Case = FuzzCaseSampler.Sample(11, i, new[] { c172Seed }, hangar);
                Assert.Null(c172Case.Aviao);
            }
        }

        private static void AssertFuelRampedCleanly(FlightTimeline original, FlightTimeline mutated, double addedGallons)
        {
            var origTels = original.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>()).ToList();
            var mutTels = mutated.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>()).ToList();
            Assert.Equal(origTels.Count, mutTels.Count);

            for (int i = 0; i < origTels.Count; i++)
            {
                if (!origTels[i].IsOnGround)
                {
                    Assert.Equal(origTels[i].FuelTotalGallons, mutTels[i].FuelTotalGallons, precision: 6);
                }
            }

            Assert.Equal(origTels[^1].FuelTotalGallons + addedGallons, mutTels[^1].FuelTotalGallons, precision: 3);
            double lbsPerGal = origTels[^1].FuelWeightPerGallon > 0 ? origTels[^1].FuelWeightPerGallon : 6.0;
            Assert.Equal(origTels[^1].FuelWeightLbs + (addedGallons * lbsPerGal), mutTels[^1].FuelWeightLbs, precision: 2);
            Assert.Equal(origTels[^1].TotalWeightLbs + (addedGallons * lbsPerGal), mutTels[^1].TotalWeightLbs, precision: 2);

            var origWeights = original.Events.Where(e => e.Input is { Kind: "weight" }).Select(e => e.Input!.As<SimWeightState>()).ToList();
            var mutWeights = mutated.Events.Where(e => e.Input is { Kind: "weight" }).Select(e => e.Input!.As<SimWeightState>()).ToList();
            Assert.Equal(origWeights[^1].FuelTotalGallonsEx1 + addedGallons, mutWeights[^1].FuelTotalGallonsEx1, precision: 3);
            Assert.Equal(origWeights[^1].FuelTotalWeightEx1 + (addedGallons * lbsPerGal), mutWeights[^1].FuelTotalWeightEx1, precision: 2);

            var origFuels = original.Events.Where(e => e.Input is { Kind: "fuel" }).Select(e => e.Input!.As<SimFuelState>()).ToList();
            var mutFuels = mutated.Events.Where(e => e.Input is { Kind: "fuel" }).Select(e => e.Input!.As<SimFuelState>()).ToList();
            Assert.Equal(origFuels[^1].FuelUsedSinceStart1, mutFuels[^1].FuelUsedSinceStart1, precision: 6);
            Assert.Equal(
                origFuels[^1].FuelSystemTankQuantity1 + origFuels[^1].FuelSystemTankQuantity2 + addedGallons,
                mutFuels[^1].FuelSystemTankQuantity1 + mutFuels[^1].FuelSystemTankQuantity2,
                precision: 3);
            Assert.True(mutFuels[^1].FuelSystemTankQuantity1 <= mutFuels[^1].FuelSystemTankUsableCapacity1 + 1e-6);
            Assert.True(mutFuels[^1].FuelSystemTankQuantity2 <= mutFuels[^1].FuelSystemTankUsableCapacity2 + 1e-6);
        }

        private static FlightTimeline BuildTglAndFinalTimeline(out DateTime tglStopUtc, out DateTime postTglUtc)
        {
            var startUtc = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
            var inputs = new List<SimInputEntry>();
            var frames = new List<SensorFrame>();

            // 0..19: solo origem; 20..169: perna 1 no ar (150 s); 170..181: TGL (12 s, GS cai até 14 kt em t=176);
            // 182..359: perna 2 no ar (178 s); 360..420: pouso final (61 s: 360..390 rollout, 391..410 táxi/parado, 411..420 cortado)
            tglStopUtc = startUtc.AddSeconds(176);
            postTglUtc = startUtc.AddSeconds(182);

            const double usableCap = 50.0;
            const double unusable = 3.0;
            double fuelGal = 32.0;

            for (int t = 0; t <= 420; t++)
            {
                DateTime utc = startUtc.AddSeconds(t);
                bool onGround = t < 20 || (t >= 170 && t <= 181) || t >= 360;
                bool engineRunning = t >= 5 && t <= 410;

                double gs;
                double alt;
                double rpm;
                if (t < 20)
                {
                    gs = t < 10 ? 0.0 : 12.0;
                    alt = 2000.0;
                    rpm = t < 5 ? 0.0 : 1000.0;
                }
                else if (t < 170)
                {
                    gs = 85.0;
                    alt = 2000.0 + Math.Min(1500.0, (t - 20) * 15.0);
                    rpm = 2300.0;
                }
                else if (t <= 181)
                {
                    int k = t - 170;
                    gs = k <= 6 ? 50.0 - (k * 6.0) : 14.0 + ((k - 6) * 8.0);
                    alt = 2050.0;
                    rpm = k <= 6 ? 950.0 : 2300.0;
                }
                else if (t < 360)
                {
                    gs = 90.0;
                    alt = 2100.0 + Math.Min(1500.0, (t - 182) * 15.0);
                    rpm = 2300.0;
                }
                else
                {
                    int k = t - 360;
                    gs = k < 30 ? Math.Max(0.0, 60.0 * (1.0 - (k / 29.0))) : 0.0;
                    alt = 2100.0;
                    rpm = engineRunning ? 850.0 : 0.0;
                }

                if (engineRunning && t > 5)
                {
                    fuelGal = Math.Max(unusable, fuelGal - (9.0 / 3600.0));
                }

                double usableGal = Math.Max(0.0, fuelGal - unusable);
                double frac = t / 420.0;
                double lat = -23.0 + (0.2 * frac);
                double lon = -46.0;

                var tel = new SimTelemetry
                {
                    Title = "C172SP G1000 Passengers",
                    Latitude = lat,
                    Longitude = lon,
                    Altitude = alt,
                    GroundSpeed = gs,
                    Airspeed = gs,
                    OnGround = onGround ? 1.0 : 0.0,
                    EngineRunning = engineRunning ? 1.0 : 0.0,
                    EngineRPM = rpm,
                    FuelTotalGallons = usableGal,
                    FuelTotalCapacity = usableCap,
                    FuelWeightLbs = usableGal * 6.0,
                    TotalWeightLbs = 2000.0 + (fuelGal * 6.0),
                    EmptyWeightLbs = 1650.0,
                    UnusableFuelGallons = unusable,
                    FuelWeightPerGallon = 6.0,
                    GForce = 1.0,
                    SimulationRate = 1.0,
                    LeftMagneto = engineRunning ? 1.0 : 0.0,
                    RightMagneto = engineRunning ? 1.0 : 0.0,
                    MasterAlternator = engineRunning ? 1.0 : 0.0
                };

                var fuel = new SimFuelState
                {
                    NewFuelSystem = 1.0,
                    FuelUsedSinceStart1 = (32.0 - fuelGal) * 6.0,
                    FuelSystemTankUsableCapacity1 = usableCap / 2.0,
                    FuelSystemTankQuantity1 = usableGal / 2.0,
                    FuelSystemTankUsableCapacity2 = usableCap / 2.0,
                    FuelSystemTankQuantity2 = usableGal / 2.0
                };

                var weight = new SimWeightState
                {
                    FuelTotalGallonsEx1 = fuelGal,
                    FuelTotalWeightEx1 = fuelGal * 6.0
                };

                var integrity = new SimIntegrityState();
                var failure = new SimFailureState { FlapsNumHandlePositions = 3.0 };
                var fast = new SimFastFlightState
                {
                    OnGround = onGround ? 1.0 : 0.0,
                    GroundSpeed = gs,
                    Airspeed = gs,
                    GForce = 1.0
                };

                inputs.Add(new SimInputEntry(t, "fuel", JsonSerializer.SerializeToElement(fuel, JsonOpts)) { Utc = utc });
                inputs.Add(new SimInputEntry(t, "weight", JsonSerializer.SerializeToElement(weight, JsonOpts)) { Utc = utc });
                inputs.Add(new SimInputEntry(t, "integrity", JsonSerializer.SerializeToElement(integrity, JsonOpts)) { Utc = utc });
                inputs.Add(new SimInputEntry(t, "failure", JsonSerializer.SerializeToElement(failure, JsonOpts)) { Utc = utc });
                inputs.Add(new SimInputEntry(t, "fast", JsonSerializer.SerializeToElement(fast, JsonOpts)) { Utc = utc });
                inputs.Add(new SimInputEntry(t, "tel", JsonSerializer.SerializeToElement(tel, JsonOpts)) { Utc = utc });

                frames.Add(new SensorFrame(
                    new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["ctx-simulation-rate"] = 1.0,
                        ["ctx-sim-on-ground"] = onGround ? 1.0 : 0.0,
                        ["ground-velocity"] = gs,
                        ["eng-rpm:1"] = rpm,
                        ["eng-combustion:1"] = engineRunning ? 1.0 : 0.0,
                        ["brake-parking-position"] = 0.0,
                        ["fuel-total-quantity"] = fuelGal,
                        ["fuel-total-quantity-weight"] = fuelGal * 6.0
                    },
                    utc,
                    1.0));
            }

            return FlightTimeline.Build(inputs, frames);
        }

        private static async Task AddAirportAsync(
            string dbPath,
            string icao,
            double lat,
            double lon,
            int elevFt,
            int longestRunwayFt,
            string csvType)
        {
            var cs = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ConnectionString;
            await using var ctx = WorkDbContextFactory.FromConnectionString(cs).CreateDbContext();
            ctx.Airports.Add(new Airport
            {
                Id = Guid.NewGuid(),
                ICAO = icao,
                Name = $"Aeroporto {icao}",
                City = icao,
                Country = "BR",
                Latitude = lat,
                Longitude = lon,
                ElevationFt = elevFt,
                Tier = 3,
                LongestRunwayFt = longestRunwayFt,
                LongestRunwayPaved = true,
                CsvType = csvType,
                IsInSimulator = true
            });
            await ctx.SaveChangesAsync();
            SqliteConnection.ClearAllPools();
        }
    }
}
