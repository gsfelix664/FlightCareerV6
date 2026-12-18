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
using FlightCareer.UI.Services;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    public sealed class EnvironmentMutationTests
    {
        private static readonly JsonSerializerOptions JsonOpts = new() { IncludeFields = true };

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

        [Theory]
        [InlineData("lights=PTBSN", MutationKind.Lights, null, "PTBSN")]
        [InlineData("lights=0", MutationKind.Lights, null, "0")]
        [InlineData("toflaps=2", MutationKind.TakeoffFlaps, 2.0, null)]
        [InlineData("ldgflaps=0", MutationKind.LandingFlaps, 0.0, null)]
        [InlineData("carbheat=need", MutationKind.CarbHeat, null, "need")]
        [InlineData("carbice=-5", MutationKind.CarbIce, -5.0, null)]
        [InlineData("weather=neve", MutationKind.Weather, null, "neve")]
        [InlineData("lights", MutationKind.Lights, null, null)]
        [InlineData("toflaps", MutationKind.TakeoffFlaps, null, null)]
        [InlineData("ldgflaps", MutationKind.LandingFlaps, null, null)]
        [InlineData("carbheat", MutationKind.CarbHeat, null, null)]
        [InlineData("carbice", MutationKind.CarbIce, null, null)]
        [InlineData("weather", MutationKind.Weather, null, null)]
        public void MutationSpec_ParseEnvironmentTokens(
            string raw,
            MutationKind expectedKind,
            double? expectedValue,
            string? expectedText)
        {
            var items = MutationSpec.Parse(raw);
            var item = Assert.Single(items);
            Assert.Equal(expectedKind, item.Kind);
            Assert.Equal(expectedValue, item.Value);
            Assert.Null(item.TouchdownIndex);
            Assert.Equal(expectedText, item.TextValue);
        }

        [Theory]
        [InlineData("lights=X")]
        [InlineData("lights=")]
        [InlineData("toflaps=-1")]
        [InlineData("toflaps=1.5")]
        [InlineData("carbheat=talvez")]
        [InlineData("carbice=50")]
        [InlineData("weather=tornado")]
        [InlineData("lights=BN;nolights")]
        [InlineData("toflaps=1;noflaps")]
        [InlineData("ldgflaps=1;noflaps")]
        public void MutationSpec_ParseEnvironmentTokens_Invalid_Throws(string raw)
        {
            Assert.Throws<ArgumentException>(() => MutationSpec.Parse(raw));
        }

        [Fact]
        public void Lights_SetsEachLight()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var firstTel = inputs.First(i => i.Kind == "tel");
            var loadingTel = firstTel.As<SimTelemetry>();
            loadingTel.Latitude = 0.0;
            loadingTel.Longitude = 90.0;
            loadingTel.LightLanding = 1.0;
            loadingTel.LightTaxi = 1.0;

            var loadingInput = firstTel with
            {
                OffsetSeconds = firstTel.OffsetSeconds - 5.0,
                Data = JsonSerializer.SerializeToElement(loadingTel, JsonOpts),
                Utc = firstTel.Utc.AddSeconds(-5)
            };

            var loadingFrame = new SensorFrame(
                new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                {
                    ["light-landing-on"] = 1.0,
                    ["light-taxi-on"] = 1.0,
                    ["light-beacon-on"] = 0.0,
                    ["light-strobe-on"] = 1.0,
                    ["light-nav-on"] = 0.0
                },
                loadingInput.Utc,
                1.0);

            var enrichedFrames = new List<SensorFrame>(frames.Count + 1) { loadingFrame };
            foreach (var f in frames)
            {
                var dict = new Dictionary<string, double>(f.Values, StringComparer.OrdinalIgnoreCase)
                {
                    ["light-landing-on"] = 1.0,
                    ["light-taxi-on"] = 1.0,
                    ["light-beacon-on"] = 0.0,
                    ["light-strobe-on"] = 1.0,
                    ["light-nav-on"] = 0.0
                };
                enrichedFrames.Add(new SensorFrame(dict, f.ReceivedUtc, f.SimulationRate));
            }

            var timeline = FlightTimeline.Build(new[] { loadingInput }.Concat(inputs).ToList(), enrichedFrames);
            var result = TimelineMutator.Apply(timeline, MutationSpec.Parse("lights=BN"), new SystemRandomSource(1));

            var mutTels = result.Timeline.Events
                .Where(e => e.Input is { Kind: "tel" })
                .Select(e => e.Input!.As<SimTelemetry>())
                .ToList();

            // Pacote da tela de carregamento preservado
            Assert.Equal(1.0, mutTels[0].LightLanding, precision: 6);
            Assert.Equal(1.0, mutTels[0].LightTaxi, precision: 6);

            // Pacotes válidos alterados
            Assert.All(mutTels.Skip(1), t =>
            {
                Assert.Equal(0.0, t.LightLanding, precision: 6);
                Assert.Equal(0.0, t.LightTaxi, precision: 6);
            });

            var mutFrames = result.Timeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();
            Assert.Equal(1.0, mutFrames[0].Values["light-landing-on"], precision: 6);
            Assert.Equal(0.0, mutFrames[0].Values["light-beacon-on"], precision: 6);

            Assert.All(mutFrames.Skip(1), f =>
            {
                Assert.Equal(0.0, f.Values["light-landing-on"], precision: 6);
                Assert.Equal(0.0, f.Values["light-taxi-on"], precision: 6);
                Assert.Equal(1.0, f.Values["light-beacon-on"], precision: 6);
                Assert.Equal(0.0, f.Values["light-strobe-on"], precision: 6);
                Assert.Equal(1.0, f.Values["light-nav-on"], precision: 6);
            });
        }

        [Fact]
        public void TakeoffFlaps_OnlyInTakeoffWindow()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var original = FlightTimeline.Build(inputs, frames);
            var window = FlightPhases.FindTakeoffFlapsWindow(original);
            Assert.NotNull(window);

            var result = TimelineMutator.Apply(original, MutationSpec.Parse("toflaps=3"), new SystemRandomSource(1));
            var origTels = original.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>())).ToList();
            var mutTels = result.Timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>())).ToList();

            bool sawInWindow = false;
            bool sawAfterWindow = false;
            for (int i = 0; i < origTels.Count; i++)
            {
                if (window!.Contains(origTels[i].Utc))
                {
                    sawInWindow = true;
                    Assert.Equal(1.0, mutTels[i].Tel.FlapsHandlePercent, precision: 6);
                }
                else
                {
                    sawAfterWindow = true;
                    Assert.Equal(origTels[i].Tel.FlapsHandlePercent, mutTels[i].Tel.FlapsHandlePercent, precision: 6);
                }
            }
            Assert.True(sawInWindow);
            Assert.True(sawAfterWindow);

            // Timeline com gravação que recolhe o flap após decolagem + chaves de flap no SensorFrame + limite n > N
            var custom = BuildFlapTimeline(out DateTime retractUtc, out DateTime extendApproachUtc);
            var customWindow = FlightPhases.FindTakeoffFlapsWindow(custom);
            Assert.NotNull(customWindow);
            Assert.False(customWindow!.Contains(retractUtc));
            Assert.True(customWindow.Contains(retractUtc.AddSeconds(-1)));
            Assert.True(extendApproachUtc > retractUtc);

            var customRes = TimelineMutator.Apply(custom, MutationSpec.Parse("toflaps=5"), new SystemRandomSource(1));
            Assert.Contains(customRes.ScenarioLog, l => l.Contains("excede o máximo da gravação (3); limitado a 3"));
            var framesAtStart = customRes.Timeline.Events.First(e => e.Frame != null && customWindow.Contains(e.Utc)).Frame!;
            Assert.Equal(3.0, framesAtStart.Values["af-flaps-handle-index"], precision: 6);
            Assert.Equal(100.0, framesAtStart.Values["af-flaps-handle-percent"], precision: 6);
            Assert.Equal(0.95, framesAtStart.Values["af-trailing-edge-flaps-left-percent"], precision: 4);
            Assert.Equal(0.95, framesAtStart.Values["af-trailing-edge-flaps-right-percent"], precision: 4);
        }

        [Fact]
        public void LandingFlaps_OnlyInApproachAndRollout()
        {
            var timeline = BuildFlapTimeline(out _, out DateTime extendApproachUtc);
            var ground = GroundSegments.Find(timeline);
            var rollout = Assert.Single(ground.Rollouts);
            var window = FlightPhases.FindLandingFlapsWindow(timeline, ground);
            Assert.NotNull(window);
            Assert.Equal(extendApproachUtc, window!.StartUtc);
            Assert.Equal(rollout.EndUtc, window.EndUtc);

            var result = TimelineMutator.Apply(timeline, MutationSpec.Parse("ldgflaps=0"), new SystemRandomSource(1));
            var origTels = timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>())).ToList();
            var mutTels = result.Timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>())).ToList();

            bool sawBefore = false;
            bool sawInside = false;
            for (int i = 0; i < origTels.Count; i++)
            {
                if (window.Contains(origTels[i].Utc))
                {
                    sawInside = true;
                    Assert.Equal(0.0, mutTels[i].Tel.FlapsHandlePercent, precision: 6);
                }
                else
                {
                    if (origTels[i].Utc < window.StartUtc && origTels[i].Tel.FlapsHandlePercent > 0.1)
                    {
                        sawBefore = true;
                    }
                    Assert.Equal(origTels[i].Tel.FlapsHandlePercent, mutTels[i].Tel.FlapsHandlePercent, precision: 6);
                }
            }
            Assert.True(sawBefore);
            Assert.True(sawInside);

            var mutFrames = result.Timeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();
            Assert.All(mutFrames.Where(f => window.Contains(f.ReceivedUtc)), f =>
            {
                Assert.Equal(0.0, f.Values["af-flaps-handle-index"], precision: 6);
                Assert.Equal(0.0, f.Values["af-flaps-handle-percent"], precision: 6);
            });
        }

        [Fact]
        public void CarbHeat_Modes()
        {
            var timeline = BuildCarbTimeline(carbHeatAvailable: 1.0);

            var resOn = TimelineMutator.Apply(timeline, MutationSpec.Parse("carbheat=on"), new SystemRandomSource(1));
            Assert.All(resOn.Timeline.Events.Where(e => e.Input is { Kind: "tel" }), e =>
                Assert.Equal(1.0, e.Input!.As<SimTelemetry>().EngAntiIce, precision: 6));
            Assert.All(resOn.Timeline.Events.Where(e => e.Frame != null), e =>
            {
                Assert.Equal(1.0, e.Frame!.Values["inst-eng-anti-ice:1"], precision: 6);
                Assert.Equal(1.0, e.Frame!.Values["inst-general-eng-anti-ice-position:1"], precision: 6);
            });

            var resOff = TimelineMutator.Apply(timeline, MutationSpec.Parse("carbheat=off"), new SystemRandomSource(1));
            Assert.All(resOff.Timeline.Events.Where(e => e.Input is { Kind: "tel" }), e =>
                Assert.Equal(0.0, e.Input!.As<SimTelemetry>().EngAntiIce, precision: 6));
            Assert.All(resOff.Timeline.Events.Where(e => e.Frame != null), e =>
                Assert.Equal(0.0, e.Frame!.Values["inst-eng-anti-ice:1"], precision: 6));

            // need: liga somente no ar, com Throttle < 45 e CarbTemperature <= 5 (MaxCarbTemperature + 5)
            var resNeed = TimelineMutator.Apply(timeline, MutationSpec.Parse("carbheat=need"), new SystemRandomSource(1));
            foreach (var evt in resNeed.Timeline.Events)
            {
                if (evt.Input is { Kind: "tel" })
                {
                    var t = evt.Input.As<SimTelemetry>();
                    bool expected = !t.IsOnGround && t.ThrottlePercent < 45.0 && t.CarbTemperature <= 5.0;
                    Assert.Equal(expected ? 1.0 : 0.0, t.EngAntiIce, precision: 6);
                }
            }

            // random: determinístico pela semente e só liga com motor ligado
            var rand1 = TimelineMutator.Apply(timeline, MutationSpec.Parse("carbheat=random"), new SystemRandomSource(42));
            var rand2 = TimelineMutator.Apply(timeline, MutationSpec.Parse("carbheat=random"), new SystemRandomSource(42));
            var r1Flags = rand1.Timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>().EngAntiIce).ToList();
            var r2Flags = rand2.Timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>().EngAntiIce).ToList();
            Assert.Equal(r1Flags, r2Flags);
            Assert.Contains(1.0, r1Flags);
            foreach (var evt in rand1.Timeline.Events.Where(e => e.Input is { Kind: "tel" }))
            {
                var t = evt.Input!.As<SimTelemetry>();
                if (!t.IsEngineRunning)
                {
                    Assert.Equal(0.0, t.EngAntiIce, precision: 6);
                }
            }

            // Avião sem carb heat: aplica e registra aviso
            var noCarbTimeline = BuildCarbTimeline(carbHeatAvailable: 0.0);
            var noCarbRes = TimelineMutator.Apply(noCarbTimeline, MutationSpec.Parse("carbheat=on"), new SystemRandomSource(1));
            Assert.Contains("aviso: avião sem carb heat", noCarbRes.ScenarioLog);
            Assert.All(noCarbRes.Timeline.Events.Where(e => e.Input is { Kind: "tel" }), e =>
                Assert.Equal(1.0, e.Input!.As<SimTelemetry>().EngAntiIce, precision: 6));
        }

        [Fact]
        public void CarbIce_OnlyLowPowerAirborne()
        {
            var timeline = BuildCarbTimeline(carbHeatAvailable: 1.0);
            var origTels = timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>()).ToList();

            var res = TimelineMutator.Apply(timeline, MutationSpec.Parse("carbice=-5"), new SystemRandomSource(1));
            var mutTels = res.Timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>()).ToList();

            bool sawLowPower = false;
            bool sawHighPowerAir = false;
            bool sawGround = false;

            for (int i = 0; i < origTels.Count; i++)
            {
                bool lowPowerAir = !origTels[i].IsOnGround && origTels[i].ThrottlePercent < 45.0;
                if (lowPowerAir)
                {
                    sawLowPower = true;
                    Assert.Equal(-5.0, mutTels[i].CarbTemperature, precision: 6);
                }
                else
                {
                    if (!origTels[i].IsOnGround) sawHighPowerAir = true;
                    else sawGround = true;
                    Assert.Equal(origTels[i].CarbTemperature, mutTels[i].CarbTemperature, precision: 6);
                }
            }

            Assert.True(sawLowPower);
            Assert.True(sawHighPowerAir);
            Assert.True(sawGround);

            // Combinado com weather=neve: carbice vence na baixa potência no ar
            var combined = TimelineMutator.Apply(timeline, MutationSpec.Parse("weather=neve;carbice=-5"), new SystemRandomSource(1));
            var combTels = combined.Timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>()).ToList();
            for (int i = 0; i < origTels.Count; i++)
            {
                if (!origTels[i].IsOnGround && origTels[i].ThrottlePercent < 45.0)
                {
                    Assert.Equal(-5.0, combTels[i].CarbTemperature, precision: 6);
                }
            }
        }

        [Theory]
        [InlineData("claro", 0.0, 6.0, 2.0, 0.0, 20000.0, 60000.0, null, null)]
        [InlineData("vento", 8.0, 45.0, 2.0, 0.0, null, null, null, null)]
        [InlineData("chuva", 8.0, 20.0, 4.0, 1.0, 2000.0, 8000.0, null, null)]
        [InlineData("neve", 5.0, 15.0, 8.0, 3.0, 800.0, 4000.0, -15.0, -2.0)]
        [InlineData("gelo", 5.0, 15.0, 2.0, 2.0, 3000.0, 10000.0, -8.0, 0.0)]
        [InlineData("nevoeiro", 0.0, 6.0, 2.0, 1.0, 200.0, 1500.0, null, null)]
        public void Weather_Presets_InRange(
            string preset,
            double windMin,
            double windMax,
            double expectedPrecip,
            double expectedGroundSurface,
            double? visMin,
            double? visMax,
            double? tempMin,
            double? tempMax)
        {
            var timeline = BuildCarbTimeline(carbHeatAvailable: 1.0);
            var origTels = timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>()).ToList();
            var origFrames = timeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();

            var res = TimelineMutator.Apply(timeline, MutationSpec.Parse($"weather={preset}"), new SystemRandomSource(7));
            var mutTels = res.Timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>()).ToList();
            var mutFrames = res.Timeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();

            for (int i = 0; i < mutTels.Count; i++)
            {
                var t = mutTels[i];
                Assert.InRange(t.AmbientWindVelocity, windMin, windMax);
                Assert.InRange(t.AmbientWindDirection, 0.0, 359.999);
                Assert.Equal(expectedPrecip, t.AmbientPrecipState, precision: 6);
                Assert.Equal(t.IsOnGround ? expectedGroundSurface : 0.0, t.SurfaceCondition, precision: 6);

                if (visMin.HasValue && visMax.HasValue)
                {
                    Assert.InRange(t.AmbientVisibility, visMin.Value, visMax.Value);
                }
                else
                {
                    Assert.Equal(origTels[i].AmbientVisibility, t.AmbientVisibility, precision: 6);
                }

                if (tempMin.HasValue && tempMax.HasValue)
                {
                    Assert.InRange(t.AmbientTemperature, tempMin.Value, tempMax.Value);
                    double expectedDelta = t.AmbientTemperature - origTels[i].AmbientTemperature;
                    Assert.Equal(origTels[i].CarbTemperature + expectedDelta, t.CarbTemperature, precision: 5);
                }

                if (preset == "claro")
                {
                    Assert.Equal(0.0, t.AmbientInCloud, precision: 6);
                }

                if (preset != "gelo")
                {
                    Assert.Equal(0.0, t.StructuralIcePct, precision: 6);
                    Assert.Equal(0.0, t.PitotIcePct, precision: 6);
                }
            }

            if (tempMin.HasValue)
            {
                for (int i = 0; i < mutFrames.Count; i++)
                {
                    double delta = mutTels[i].AmbientTemperature - origTels[i].AmbientTemperature;
                    Assert.Equal(origFrames[i].Values["eng-carb-temperature:1"] + delta, mutFrames[i].Values["eng-carb-temperature:1"], precision: 4);
                }
            }
        }

        [Fact]
        public void Weather_Gelo_IceRampsInCloud()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var timeline = FlightTimeline.Build(inputs, frames);

            var res = TimelineMutator.Apply(timeline, MutationSpec.Parse("weather=gelo"), new SystemRandomSource(5));
            var tels = res.Timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>()).ToList();
            var mutFrames = res.Timeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();

            double maxIce = tels.Max(t => t.StructuralIcePct);
            Assert.True(maxIce > 0.0, "Esperado acúmulo de gelo estrutural dentro das nuvens.");
            Assert.True(maxIce <= WeatherPresets.IceCeilingMaxPct + 1e-6);

            bool sawClimbInCloud = false;
            bool sawMeltOutOfCloud = false;
            for (int i = 1; i < tels.Count; i++)
            {
                Assert.InRange(tels[i].StructuralIcePct, 0.0, WeatherPresets.IceCeilingMaxPct + 1e-6);
                Assert.Equal(tels[i].StructuralIcePct, tels[i].PitotIcePct, precision: 6);

                if (tels[i].IsInCloud && tels[i].StructuralIcePct > tels[i - 1].StructuralIcePct)
                {
                    sawClimbInCloud = true;
                }
                if (!tels[i].IsInCloud && tels[i].StructuralIcePct < tels[i - 1].StructuralIcePct)
                {
                    sawMeltOutOfCloud = true;
                }
            }

            Assert.True(sawClimbInCloud);
            Assert.True(sawMeltOutOfCloud);
            Assert.All(mutFrames, f =>
            {
                Assert.InRange(f.Values["inst-structural-ice-pct"], 0.0, WeatherPresets.IceCeilingMaxPct + 1e-6);
                Assert.InRange(f.Values["inst-pitot-ice-pct"], 0.0, WeatherPresets.IceCeilingMaxPct + 1e-6);
            });
        }

        [Fact]
        public void EnvironmentMutations_SameSeed_SameTimeline()
        {
            var timeline = BuildFlapTimeline(out _, out _);
            var spec = MutationSpec.Parse("lights;toflaps;ldgflaps;carbheat;carbice;weather");

            var r1 = TimelineMutator.Apply(timeline, spec, new SystemRandomSource(21));
            var r2 = TimelineMutator.Apply(timeline, spec, new SystemRandomSource(21));
            var r3 = TimelineMutator.Apply(timeline, spec, new SystemRandomSource(22));

            Assert.Equal(r1.ActiveMutationDescriptions, r2.ActiveMutationDescriptions);
            Assert.Equal(r1.ScenarioLog, r2.ScenarioLog);
            Assert.NotEqual(r1.ActiveMutationDescriptions, r3.ActiveMutationDescriptions);

            var t1 = r1.Timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>()).ToList();
            var t2 = r2.Timeline.Events.Where(e => e.Input is { Kind: "tel" }).Select(e => e.Input!.As<SimTelemetry>()).ToList();
            Assert.Equal(t1.Count, t2.Count);
            for (int i = 0; i < t1.Count; i++)
            {
                Assert.Equal(t1[i].LightLanding, t2[i].LightLanding, precision: 6);
                Assert.Equal(t1[i].FlapsHandlePercent, t2[i].FlapsHandlePercent, precision: 6);
                Assert.Equal(t1[i].EngAntiIce, t2[i].EngAntiIce, precision: 6);
                Assert.Equal(t1[i].CarbTemperature, t2[i].CarbTemperature, precision: 6);
                Assert.Equal(t1[i].AmbientWindVelocity, t2[i].AmbientWindVelocity, precision: 6);
                Assert.Equal(t1[i].AmbientVisibility, t2[i].AmbientVisibility, precision: 6);
            }
        }

        [Fact]
        public async Task Replay_EnvironmentMutations_FinishesWithoutBrokenInvariants()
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
                    Mutations = "weather=chuva;lights=BN;toflaps=3;carbheat=off;carbice=-5"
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

        [Fact]
        public void Flaps_AlsoUpdateFailurePacket()
        {
            var baseTimeline = BuildFlapTimeline(out _, out _);
            var windowTo = FlightPhases.FindTakeoffFlapsWindow(baseTimeline)!;
            var windowLdg = FlightPhases.FindLandingFlapsWindow(baseTimeline, GroundSegments.Find(baseTimeline))!;

            var failureInputs = new List<SimInputEntry>();
            foreach (var e in baseTimeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var f = new SimFailureState
                {
                    FlapsHandleIndex = 1.0,
                    TrailingEdgeFlapsLeftPercent = 0.30,
                    FlapsNumHandlePositions = 3.0
                };
                failureInputs.Add(new SimInputEntry(e.Input.OffsetSeconds, "failure", JsonSerializer.SerializeToElement(f, JsonOpts))
                {
                    Utc = e.Utc
                });
            }

            var allInputs = baseTimeline.Events.Where(e => e.Input != null).Select(e => e.Input!).Concat(failureInputs).ToList();
            var allFrames = baseTimeline.Events.Where(e => e.Frame != null).Select(e => e.Frame!).ToList();
            var timeline = FlightTimeline.Build(allInputs, allFrames);

            var res = TimelineMutator.Apply(timeline, MutationSpec.Parse("toflaps=3;ldgflaps=2"), new SystemRandomSource(1));
            var failures = res.Timeline.Events
                .Where(e => e.Input is { Kind: "failure" })
                .Select(e => (e.Utc, Failure: e.Input!.As<SimFailureState>()))
                .ToList();

            Assert.NotEmpty(failures);
            foreach (var (utc, f) in failures)
            {
                if (windowTo.Contains(utc))
                {
                    Assert.Equal(3.0, f.FlapsHandleIndex, precision: 6);
                    Assert.Equal(0.95, f.TrailingEdgeFlapsLeftPercent, precision: 4);
                }
                else if (windowLdg.Contains(utc))
                {
                    Assert.Equal(2.0, f.FlapsHandleIndex, precision: 6);
                    Assert.Equal(0.65, f.TrailingEdgeFlapsLeftPercent, precision: 4);
                }
                else
                {
                    Assert.Equal(1.0, f.FlapsHandleIndex, precision: 6);
                    Assert.Equal(0.30, f.TrailingEdgeFlapsLeftPercent, precision: 4);
                }
            }
        }

        private static FlightTimeline BuildFlapTimeline(out DateTime retractUtc, out DateTime extendApproachUtc)
        {
            var startUtc = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
            var inputs = new List<SimInputEntry>();
            var frames = new List<SensorFrame>();

            // 0..14: solo pré-decolagem com flap 1 (0.333, trailing 0.30)
            // 15..29: no ar subida; recolhe em t=25 (flap 0)
            // 30..44: cruzeiro sem flap (flap 0)
            // 45..64: aproximação com flap 2 (0.667, trailing 0.65) e depois flap 3 (1.0, trailing 0.95)
            // 65..99: toque e rollout no solo (35 s)
            retractUtc = startUtc.AddSeconds(25);
            extendApproachUtc = startUtc.AddSeconds(45);

            for (int t = 0; t < 100; t++)
            {
                bool onGround = t < 15 || t >= 65;
                double gs = t < 15 ? 10.0 : (t < 65 ? 80.0 : (t < 85 ? 25.0 : 0.0));
                int flapIdx = t < 25 ? 1 : (t < 45 ? 0 : (t < 55 ? 2 : 3));
                double flapPct = flapIdx / 3.0;
                double trailing = flapIdx switch { 1 => 0.30, 2 => 0.65, 3 => 0.95, _ => 0.0 };

                var tel = new SimTelemetry
                {
                    Title = "C152",
                    Latitude = -23.0 + (t * 0.001),
                    Longitude = -46.0,
                    OnGround = onGround ? 1.0 : 0.0,
                    EngineRunning = 1.0,
                    GroundSpeed = gs,
                    Airspeed = gs,
                    FlapsHandlePercent = flapPct,
                    ThrottlePercent = onGround ? 20.0 : 75.0,
                    CarbHeatAvailable = 1.0,
                    CarbTemperature = 8.0,
                    AmbientTemperature = 19.0,
                    SimulationRate = 1.0
                };

                DateTime utc = startUtc.AddSeconds(t);
                inputs.Add(new SimInputEntry(t, "tel", JsonSerializer.SerializeToElement(tel, JsonOpts)) { Utc = utc });
                frames.Add(new SensorFrame(
                    new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["ctx-sim-on-ground"] = onGround ? 1.0 : 0.0,
                        ["ground-velocity"] = gs,
                        ["af-flaps-handle-index"] = flapIdx,
                        ["af-flaps-handle-percent"] = flapPct * 100.0,
                        ["af-trailing-edge-flaps-left-percent"] = trailing,
                        ["af-trailing-edge-flaps-right-percent"] = trailing,
                        ["eng-carb-temperature:1"] = 8.0,
                        ["inst-eng-anti-ice:1"] = 0.0,
                        ["inst-general-eng-anti-ice-position:1"] = 0.0
                    },
                    utc,
                    1.0));
            }

            return FlightTimeline.Build(inputs, frames);
        }

        private static FlightTimeline BuildCarbTimeline(double carbHeatAvailable)
        {
            var startUtc = new DateTime(2026, 12, 8, 13, 0, 0, DateTimeKind.Utc);
            var inputs = new List<SimInputEntry>();
            var frames = new List<SensorFrame>();

            // 0..19: solo (0..9 motor desligado, 10..19 motor ligado)
            // 20..59: ar alta potência (Throttle 80 %, CarbTemp 12 °C)
            // 60..99: ar baixa potência (Throttle 20 %, CarbTemp 2 °C -> fria para 'need')
            // 100..139: ar baixa potência (Throttle 20 %, CarbTemp 12 °C -> quente para 'need')
            // 140..174: solo após pouso
            for (int t = 0; t < 175; t++)
            {
                bool onGround = t < 20 || t >= 140;
                bool engineRunning = t >= 10 && t < 165;
                double throttle = !engineRunning ? 0.0 : (onGround ? 20.0 : (t < 60 ? 80.0 : 20.0));
                double carbTemp = (t >= 60 && t < 100) ? 2.0 : 12.0;

                var tel = new SimTelemetry
                {
                    Title = carbHeatAvailable > 0.5 ? "C152" : "C172SP",
                    Latitude = -23.0 + (t * 0.001),
                    Longitude = -46.0,
                    OnGround = onGround ? 1.0 : 0.0,
                    EngineRunning = engineRunning ? 1.0 : 0.0,
                    GroundSpeed = onGround ? 5.0 : 80.0,
                    Airspeed = onGround ? 5.0 : 80.0,
                    ThrottlePercent = throttle,
                    CarbHeatAvailable = carbHeatAvailable,
                    CarbTemperature = carbTemp,
                    AmbientTemperature = 18.0,
                    AmbientVisibility = 12000.0,
                    SimulationRate = 1.0
                };

                DateTime utc = startUtc.AddSeconds(t);
                inputs.Add(new SimInputEntry(t, "tel", JsonSerializer.SerializeToElement(tel, JsonOpts)) { Utc = utc });
                frames.Add(new SensorFrame(
                    new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["ctx-sim-on-ground"] = onGround ? 1.0 : 0.0,
                        ["eng-carb-temperature:1"] = carbTemp,
                        ["inst-eng-anti-ice:1"] = 0.0,
                        ["inst-general-eng-anti-ice-position:1"] = 0.0
                    },
                    utc,
                    1.0));
            }

            return FlightTimeline.Build(inputs, frames);
        }
    }
}
