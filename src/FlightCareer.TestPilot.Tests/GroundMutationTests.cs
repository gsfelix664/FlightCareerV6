using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Sensors;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Engine;
using FlightCareer.TestPilot.Scenarios;
using FlightCareer.TestPilot.Scenarios.Mutations;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    public sealed class GroundMutationTests
    {
        private static ShortFlightSpec CreateDefaultSpec() => new(
            StartUtc: new DateTime(2026, 12, 8, 14, 0, 0, DateTimeKind.Utc),
            OriginLat: -23.0000,
            OriginLon: -46.0000,
            OriginElevFt: 2000,
            DestLat: -22.8000,
            DestLon: -46.0000,
            DestElevFt: 2100,
            Title: "C172SP G1000 Passengers",
            StartFuelGallons: 40,
            TouchdownFpm: 150);

        private static FlightTimeline BuildShortTimelineWithSteer(out DateTime takeoffUtc)
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var baseTimeline = FlightTimeline.Build(inputs, frames);
            var air = TouchdownWindows.FindFirstAirborneInterval(baseTimeline);
            Assert.NotNull(air);
            takeoffUtc = air!.Value.TakeoffUtc;

            var enrichedFrames = new List<SensorFrame>(frames.Count);
            foreach (var f in frames)
            {
                var dict = new Dictionary<string, double>(f.Values, StringComparer.OrdinalIgnoreCase);
                double gs = dict["ground-velocity"];
                bool onGround = dict["ctx-sim-on-ground"] >= 0.5;
                if (onGround && gs > 1.0 && f.ReceivedUtc < takeoffUtc)
                {
                    dict["gear-steer-angle-pct"] = 40.0;
                }
                else
                {
                    dict["gear-steer-angle-pct"] = 10.0;
                }
                enrichedFrames.Add(new SensorFrame(dict, f.ReceivedUtc, f.SimulationRate));
            }

            return FlightTimeline.Build(inputs, enrichedFrames);
        }

        [Fact]
        public void MutationSpec_ParseGroundTokens()
        {
            var explicitItems = MutationSpec.Parse("taxispeed=2;steer=1.5;brakes=0.8;skid=4");
            Assert.Equal(4, explicitItems.Count);
            Assert.Equal(new MutationItem(MutationKind.TaxiSpeed, 2.0, null), explicitItems[0]);
            Assert.Equal(new MutationItem(MutationKind.Steer, 1.5, null), explicitItems[1]);
            Assert.Equal(new MutationItem(MutationKind.Brakes, 0.8, null), explicitItems[2]);
            Assert.Equal(new MutationItem(MutationKind.Skid, 4.0, null), explicitItems[3]);

            var sampledItems = MutationSpec.Parse("taxispeed;steer;brakes;skid");
            Assert.Equal(4, sampledItems.Count);
            Assert.Equal(new MutationItem(MutationKind.TaxiSpeed, null, null), sampledItems[0]);
            Assert.Equal(new MutationItem(MutationKind.Steer, null, null), sampledItems[1]);
            Assert.Equal(new MutationItem(MutationKind.Brakes, null, null), sampledItems[2]);
            Assert.Equal(new MutationItem(MutationKind.Skid, null, null), sampledItems[3]);
        }

        [Theory]
        [InlineData("taxispeed=0")]
        [InlineData("taxispeed=6")]
        [InlineData("steer=-1")]
        [InlineData("brakes=1.2")]
        [InlineData("skid=0")]
        [InlineData("skid=31")]
        [InlineData("brakes=0.5@1")]
        public void MutationSpec_ParseGroundTokens_Invalid_Throws(string raw)
        {
            Assert.Throws<ArgumentException>(() => MutationSpec.Parse(raw));
        }

        [Fact]
        public void GroundSegments_ShortFlight_FindsTaxiAndRollout()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var firstTel = inputs.First(i => i.Kind == "tel");
            var loading = firstTel.As<SimTelemetry>();
            loading.Latitude = 0.0;
            loading.Longitude = 90.0;
            loading.OnGround = 1.0;
            loading.GroundSpeed = 0.0;

            var opts = new JsonSerializerOptions { IncludeFields = true };
            var fakeLoading = firstTel with
            {
                OffsetSeconds = firstTel.OffsetSeconds - 10.0,
                Data = JsonSerializer.SerializeToElement(loading, opts),
                Utc = firstTel.Utc.AddSeconds(-10)
            };

            var timeline = FlightTimeline.Build(new[] { fakeLoading }.Concat(inputs).ToList(), frames);
            var segments = GroundSegments.Find(timeline);

            var air = TouchdownWindows.FindFirstAirborneInterval(timeline);
            Assert.NotNull(air);
            DateTime takeoffUtc = air!.Value.TakeoffUtc;

            var preTakeoffTaxi = segments.Taxi.Where(s => s.EndUtc < takeoffUtc).ToList();
            Assert.NotEmpty(preTakeoffTaxi);
            Assert.All(segments.Taxi, s => Assert.True(s.StartUtc >= firstTel.Utc, "Trecho de táxi não pode iniciar na tela de carregamento."));
            Assert.All(preTakeoffTaxi, s => Assert.True(s.EndUtc < takeoffUtc.AddSeconds(-45.0)));

            var rollout = Assert.Single(segments.Rollouts);
            var td = Assert.Single(TouchdownWindows.Find(timeline));
            Assert.Equal(td.TouchdownUtc, rollout.StartUtc);
            Assert.True(rollout.DurationSeconds > 20.0);
        }

        [Fact]
        public void TaxiSpeed_ScalesOnlyTaxiAndCaps()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var original = FlightTimeline.Build(inputs, frames);
            var segments = GroundSegments.Find(original);
            var air = TouchdownWindows.FindFirstAirborneInterval(original);
            Assert.NotNull(air);

            var result = TimelineMutator.Apply(original, MutationSpec.Parse("taxispeed=2"), new SystemRandomSource(1));

            var origTels = original.Events
                .Where(e => e.Input is { Kind: "tel" })
                .Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>()))
                .ToList();
            var mutTels = result.Timeline.Events
                .Where(e => e.Input is { Kind: "tel" })
                .Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>()))
                .ToList();

            bool sawTaxiScaled = false;
            bool sawCappedAt38 = false;
            bool sawAirborneUnchanged = false;
            bool sawTakeoffRollUnchanged = false;

            for (int i = 0; i < origTels.Count; i++)
            {
                DateTime utc = origTels[i].Utc;
                double origGs = origTels[i].Tel.GroundSpeed;
                double mutGs = mutTels[i].Tel.GroundSpeed;
                bool inTaxi = segments.Taxi.Any(s => s.Contains(utc));

                if (inTaxi)
                {
                    double expected = Math.Min(38.0, origGs * 2.0);
                    Assert.Equal(expected, mutGs, precision: 4);
                    Assert.True(mutGs <= 38.0 + 1e-6);
                    if (origGs > 1.0 && origGs * 2.0 < 38.0) sawTaxiScaled = true;
                    if (origGs * 2.0 > 38.0) sawCappedAt38 = true;
                }
                else
                {
                    Assert.Equal(origGs, mutGs, precision: 6);
                    if (!origTels[i].Tel.IsOnGround) sawAirborneUnchanged = true;
                    if (origTels[i].Tel.IsOnGround && utc >= air!.Value.TakeoffUtc.AddSeconds(-25) && utc < air.Value.TakeoffUtc)
                    {
                        sawTakeoffRollUnchanged = true;
                    }
                }
            }

            Assert.True(sawTaxiScaled);
            Assert.True(sawCappedAt38);
            Assert.True(sawAirborneUnchanged);
            Assert.True(sawTakeoffRollUnchanged);

            var origFrames = original.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();
            var mutFrames = result.Timeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();
            for (int i = 0; i < origFrames.Count; i++)
            {
                double origGs = origFrames[i].Values["ground-velocity"];
                double mutGs = mutFrames[i].Values["ground-velocity"];
                bool inTaxi = segments.Taxi.Any(s => s.Contains(origFrames[i].ReceivedUtc));
                double expected = inTaxi ? Math.Min(38.0, origGs * 2.0) : origGs;
                Assert.Equal(expected, mutGs, precision: 4);
            }
        }

        [Fact]
        public void Steer_ScalesAndClamps()
        {
            var startUtc = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
            var jsonOpts = new JsonSerializerOptions { IncludeFields = true };
            var inputs = new List<SimInputEntry>();
            var frames = new List<SensorFrame>();

            // 0..4: táxi (GS 10 kt)
            // 5..49: parado antes da corrida (fora dos 45 s finais ou parado)
            // 50..54: corrida de decolagem (dentro dos 45 s pré-decolagem; GS 35 kt)
            // 55..69: no ar (15 s)
            // 70..104: solo parado após toque
            for (int t = 0; t < 80; t++)
            {
                bool onGround = t < 55 || t >= 70;
                double gs = t < 5 ? 10.0 : (t < 50 ? 0.0 : (t < 55 ? 35.0 : (t < 70 ? 80.0 : 0.0)));
                var tel = new SimTelemetry
                {
                    Title = "C172SP",
                    Latitude = -23.0,
                    Longitude = -46.0,
                    OnGround = onGround ? 1.0 : 0.0,
                    GroundSpeed = gs
                };
                DateTime utc = startUtc.AddSeconds(t);
                inputs.Add(new SimInputEntry(t, "tel", JsonSerializer.SerializeToElement(tel, jsonOpts)) { Utc = utc });

                double steer = t switch
                {
                    1 => 40.0,
                    2 => 70.0,
                    3 => -70.0,
                    60 => 60.0, // no ar: não pode mudar
                    _ => 25.0
                };
                frames.Add(new SensorFrame(
                    new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["ctx-sim-on-ground"] = onGround ? 1.0 : 0.0,
                        ["ground-velocity"] = gs,
                        ["gear-steer-angle-pct"] = steer
                    },
                    utc,
                    1.0));
            }

            var timeline = FlightTimeline.Build(inputs, frames);
            var segments = GroundSegments.Find(timeline);
            Assert.NotEmpty(segments.Taxi);

            var result = TimelineMutator.Apply(timeline, MutationSpec.Parse("steer=2"), new SystemRandomSource(1));
            var mutFrames = result.Timeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();

            Assert.Equal(80.0, mutFrames[1].Values["gear-steer-angle-pct"], precision: 4);
            Assert.Equal(100.0, mutFrames[2].Values["gear-steer-angle-pct"], precision: 4);
            Assert.Equal(-100.0, mutFrames[3].Values["gear-steer-angle-pct"], precision: 4);
            Assert.Equal(60.0, mutFrames[60].Values["gear-steer-angle-pct"], precision: 4);

            // Sem gear-steer-angle-pct no REC: avisa uma vez
            var (shortInputs, shortFrames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var shortTimeline = FlightTimeline.Build(shortInputs, shortFrames);
            var noSteerResult = TimelineMutator.Apply(shortTimeline, MutationSpec.Parse("steer=1.5"), new SystemRandomSource(1));
            Assert.Single(noSteerResult.ScenarioLog, l => l == "aviso: steer sem gear-steer-angle-pct no REC");
        }

        [Fact]
        public void Brakes_SetsForceOnRollout()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var original = FlightTimeline.Build(inputs, frames);
            var rollout = Assert.Single(GroundSegments.Find(original).Rollouts);

            Assert.DoesNotContain(frames, f => f.Values.ContainsKey("brake-left-position"));

            var result = TimelineMutator.Apply(original, MutationSpec.Parse("brakes=0.6"), new SystemRandomSource(3));
            const double expectedBrake = 0.6 * 32767.0; // 19660.2

            var rolloutTels = result.Timeline.Events
                .Where(e => e.Input is { Kind: "tel" } && rollout.Contains(e.Utc))
                .Select(e => e.Input!.As<SimTelemetry>())
                .ToList();
            Assert.NotEmpty(rolloutTels);
            Assert.All(rolloutTels, t =>
            {
                Assert.InRange(t.BrakeLeftPosition, expectedBrake - 1.0, expectedBrake + 1.0);
                Assert.InRange(t.BrakeRightPosition, expectedBrake - 1.0, expectedBrake + 1.0);
            });

            var origFrames = original.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();
            var mutFrames = result.Timeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();
            int rolloutFrameCount = 0;
            for (int i = 0; i < mutFrames.Count; i++)
            {
                Assert.Equal(
                    origFrames[i].Values["brake-parking-position"],
                    mutFrames[i].Values["brake-parking-position"],
                    precision: 6);

                if (rollout.Contains(mutFrames[i].ReceivedUtc))
                {
                    rolloutFrameCount++;
                    Assert.True(mutFrames[i].Values.TryGetValue("brake-left-position", out double bl));
                    Assert.True(mutFrames[i].Values.TryGetValue("brake-right-position", out double br));
                    Assert.InRange(bl, expectedBrake - 1.0, expectedBrake + 1.0);
                    Assert.InRange(br, expectedBrake - 1.0, expectedBrake + 1.0);
                }
            }
            Assert.True(rolloutFrameCount > 10);
        }

        [Fact]
        public void Skid_MarksSkiddingAboveTwelveKnots()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var original = FlightTimeline.Build(inputs, frames);
            var rollout = Assert.Single(GroundSegments.Find(original).Rollouts);

            var result = TimelineMutator.Apply(original, MutationSpec.Parse("skid=3"), new SystemRandomSource(1));
            var mutFrames = result.Timeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();

            var skidFrames = mutFrames
                .Where(f => f.Values.TryGetValue("gear-is-skidding", out double sk) && sk >= 0.5)
                .ToList();

            Assert.NotEmpty(skidFrames);
            Assert.All(skidFrames, f =>
            {
                Assert.True(rollout.Contains(f.ReceivedUtc));
                Assert.True(f.Values["ground-velocity"] > 12.0);
                Assert.True(f.Values["brake-left-position"] >= 16383.5 - 1e-6);
                Assert.True(f.Values["brake-right-position"] >= 16383.5 - 1e-6);
            });

            double skidAccumSec = 0.0;
            var mutTels = result.Timeline.Events
                .Where(e => e.Input is { Kind: "tel" })
                .Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>()))
                .ToList();
            var skidTelUtcs = new HashSet<DateTime>(
                skidFrames.Select(f => f.ReceivedUtc));
            DateTime? firstSkidTelUtc = null;
            DateTime? lastSkidTelUtc = null;
            foreach (var (utc, tel) in mutTels)
            {
                if (skidTelUtcs.Contains(utc))
                {
                    firstSkidTelUtc ??= utc;
                    lastSkidTelUtc = utc;
                }
            }
            if (firstSkidTelUtc.HasValue && lastSkidTelUtc.HasValue)
            {
                skidAccumSec = (lastSkidTelUtc.Value - firstSkidTelUtc.Value).TotalSeconds;
            }
            Assert.InRange(skidAccumSec, 2.5, 3.5);

            // Ordem garantida: brakes=0.2 seguido de skid=3 nunca reduz o freio abaixo de 0.5 * 32767 durante o skid
            var combinedLow = TimelineMutator.Apply(original, MutationSpec.Parse("skid=3;brakes=0.2"), new SystemRandomSource(1));
            var lowSkidFrames = combinedLow.Timeline.Events
                .Where(e => e.Frame != null && e.Frame.Values.TryGetValue("gear-is-skidding", out double sk) && sk >= 0.5)
                .Select(e => e.Frame!)
                .ToList();
            Assert.NotEmpty(lowSkidFrames);
            Assert.All(lowSkidFrames, f => Assert.True(f.Values["brake-left-position"] >= 16383.5 - 1e-6));

            // brakes=0.8 mantém força maior (0.8 * 32767 = 26213.6) mesmo durante o skid
            var combinedHigh = TimelineMutator.Apply(original, MutationSpec.Parse("skid=3;brakes=0.8"), new SystemRandomSource(1));
            var highSkidFrames = combinedHigh.Timeline.Events
                .Where(e => e.Frame != null && e.Frame.Values.TryGetValue("gear-is-skidding", out double sk) && sk >= 0.5)
                .Select(e => e.Frame!)
                .ToList();
            Assert.NotEmpty(highSkidFrames);
            Assert.All(highSkidFrames, f => Assert.InRange(f.Values["brake-left-position"], 0.8 * 32767.0 - 1.0, 0.8 * 32767.0 + 1.0));
        }

        [Fact]
        public void Skid_MeasuresCadenceByTelemetryNotFrames()
        {
            var startUtc = new DateTime(2026, 12, 8, 15, 0, 0, DateTimeKind.Utc);
            var jsonOpts = new JsonSerializerOptions { IncludeFields = true };
            var inputs = new List<SimInputEntry>();
            var frames = new List<SensorFrame>();

            // 0..15: no ar (16 s), 16..55: solo rollout (40 s, GS > 12 kt nos primeiros 12 s)
            for (int t = 0; t <= 55; t++)
            {
                bool onGround = t >= 16;
                double gs = !onGround ? 70.0 : (t < 28 ? 35.0 - (t - 16) * 1.5 : 0.0);
                var tel = new SimTelemetry
                {
                    Title = "C152",
                    Latitude = -23.0 + (t * 0.0005),
                    Longitude = -46.0,
                    OnGround = onGround ? 1.0 : 0.0,
                    EngineRunning = 1.0,
                    GroundSpeed = gs,
                    Airspeed = gs,
                    SimulationRate = 1.0
                };
                inputs.Add(new SimInputEntry(t, "tel", JsonSerializer.SerializeToElement(tel, jsonOpts))
                {
                    Utc = startUtc.AddSeconds(t)
                });
            }

            // Frames a 2,5 Hz (a cada 400 ms exatos)
            for (int step = 0; step <= 138; step++)
            {
                double t = step * 0.4;
                bool onGround = step * 400 >= 16000;
                double gs = !onGround ? 70.0 : (t < 28.0 ? 35.0 - (t - 16.0) * 1.5 : 0.0);
                frames.Add(new SensorFrame(
                    new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["ctx-sim-on-ground"] = onGround ? 1.0 : 0.0,
                        ["ground-velocity"] = gs,
                        ["gear-is-skidding"] = 0.0
                    },
                    startUtc.AddMilliseconds(step * 400),
                    1.0));
            }

            var timeline = FlightTimeline.Build(inputs, frames);
            var res = TimelineMutator.Apply(timeline, MutationSpec.Parse("skid=3"), new SystemRandomSource(1));

            var skidTels = res.Timeline.Events
                .Where(e => e.Input is { Kind: "tel" })
                .Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>()))
                .Where(x => x.Tel.BrakeLeftPosition >= 16383.5 - 1e-6)
                .ToList();
            Assert.Equal(4, skidTels.Count);
            Assert.Equal(3.0, (skidTels[^1].Utc - skidTels[0].Utc).TotalSeconds, precision: 6);

            var skidFrames = res.Timeline.Events
                .Where(e => e.Frame != null && e.Frame.Values.TryGetValue("gear-is-skidding", out double sk) && sk >= 0.5)
                .Select(e => e.Frame!)
                .ToList();
            Assert.Equal(8, skidFrames.Count); // 16.0, 16.4, ..., 18.8 (2,8 s em grade 0,4 s)
            Assert.InRange((skidFrames[^1].ReceivedUtc - skidFrames[0].ReceivedUtc).TotalSeconds, 2.7, 3.1);
        }

        [Fact]
        public void GroundMutations_SameSeed_SameTimeline()
        {
            var timeline = BuildShortTimelineWithSteer(out _);
            var spec = MutationSpec.Parse("taxispeed;steer;brakes;skid");

            var r1 = TimelineMutator.Apply(timeline, spec, new SystemRandomSource(11));
            var r2 = TimelineMutator.Apply(timeline, spec, new SystemRandomSource(11));
            var r3 = TimelineMutator.Apply(timeline, spec, new SystemRandomSource(12));

            Assert.Equal(r1.ActiveMutationDescriptions, r2.ActiveMutationDescriptions);
            Assert.Equal(r1.ScenarioLog, r2.ScenarioLog);
            Assert.NotEqual(r1.ActiveMutationDescriptions, r3.ActiveMutationDescriptions);

            var f1 = r1.Timeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();
            var f2 = r2.Timeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();
            Assert.Equal(f1.Count, f2.Count);

            for (int i = 0; i < f1.Count; i++)
            {
                Assert.Equal(f1[i].Values.Count, f2[i].Values.Count);
                foreach (var kv in f1[i].Values)
                {
                    Assert.Equal(kv.Value, f2[i].Values[kv.Key], precision: 6);
                }
            }
        }

        [Fact]
        public async Task Replay_GroundMutations_FinishesWithoutBrokenInvariants()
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
                    Seed = 7,
                    Start = "auto",
                    Mutations = "taxispeed=2.5;brakes=1"
                }, timeline));

                Assert.True(result.Started);
                Assert.True(result.Finished);
                Assert.NotNull(result.Outcome);

                var checks = FlightAuditor.Audit(result);
                var brokenInvariants = checks
                    .Where(c => c.Class == AuditClass.Invariante && c.Status == AuditStatus.Falha)
                    .ToList();
                Assert.Empty(brokenInvariants);
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
            }
        }
    }
}
