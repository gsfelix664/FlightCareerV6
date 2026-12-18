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
using FlightCareer.UI.Services;

namespace FlightCareer.TestPilot.Tests
{
    public sealed class MutationTests
    {
        private static ShortFlightSpec CreateDefaultSpec() => new(
            StartUtc: new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc),
            OriginLat: -23.0000,
            OriginLon: -46.0000,
            OriginElevFt: 2000,
            DestLat: -22.8000,
            DestLon: -46.0000,
            DestElevFt: 2100,
            Title: "C172SP G1000 Passengers",
            StartFuelGallons: 40,
            TouchdownFpm: 150);

        [Fact]
        public void TouchdownWindows_ShortFlight_FindsOneTouchdown()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var timeline = FlightTimeline.Build(inputs, frames);

            var windows = TouchdownWindows.Find(timeline);
            var td = Assert.Single(windows);
            Assert.Equal(1, td.Index);

            var telAtTouchdown = timeline.Events
                .Where(e => e.Utc == td.TouchdownUtc && e.Input is { Kind: "tel" })
                .Select(e => e.Input!.As<SimTelemetry>())
                .First();

            Assert.True(telAtTouchdown.IsOnGround);
            Assert.Equal(-150.0, telAtTouchdown.VerticalSpeed, precision: 3);

            var prevTel = timeline.Events
                .Where(e => e.Utc < td.TouchdownUtc && e.Input is { Kind: "tel" })
                .Select(e => e.Input!.As<SimTelemetry>())
                .Last();

            Assert.False(prevTel.IsOnGround);
        }

        [Fact]
        public void TouchdownWindows_LoadingScreenPacket_IsNotTouchdown()
        {
            // Gravações reais começam com 'tel' da tela de carregamento: posição 0/90 e OnGround = 0.
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var first = inputs.First(i => i.Kind == "tel");
            var loading = first.As<SimTelemetry>();
            loading.Latitude = 0.0;
            loading.Longitude = 90.0;
            loading.OnGround = 0.0;
            var opts = new JsonSerializerOptions { IncludeFields = true };
            var fake = first with
            {
                OffsetSeconds = first.OffsetSeconds - 15.0,
                Data = JsonSerializer.SerializeToElement(loading, opts),
                Utc = first.Utc.AddSeconds(-15)
            };
            var timeline = FlightTimeline.Build(new[] { fake }.Concat(inputs).ToList(), frames);

            var td = Assert.Single(TouchdownWindows.Find(timeline));
            Assert.Equal(1, td.Index);
            var air = TouchdownWindows.FindFirstAirborneInterval(timeline);
            Assert.NotNull(air);
            Assert.True(air!.Value.TakeoffUtc > first.Utc, "O pacote de carregamento não pode abrir o intervalo no ar.");
        }

        [Fact]
        public void Mutate_Vs_ScalesOnlyInsideWindow()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var original = FlightTimeline.Build(inputs, frames);
            var windows = TouchdownWindows.Find(original);
            var td = Assert.Single(windows);

            var mutations = MutationSpec.Parse("vs=3");
            var mutated = TimelineMutator.Apply(original, mutations, new SystemRandomSource(1));

            Assert.Equal(original.Events.Count, mutated.Timeline.Events.Count);

            var origTels = original.Events
                .Where(e => e.Input is { Kind: "tel" })
                .Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>()))
                .ToList();
            var mutTels = mutated.Timeline.Events
                .Where(e => e.Input is { Kind: "tel" })
                .Select(e => (e.Utc, Tel: e.Input!.As<SimTelemetry>()))
                .ToList();

            Assert.Equal(origTels.Count, mutTels.Count);

            bool sawTouchdown = false;
            for (int i = 0; i < origTels.Count; i++)
            {
                Assert.Equal(origTels[i].Utc, mutTels[i].Utc);
                if (td.Contains(origTels[i].Utc))
                {
                    if (Math.Abs(origTels[i].Tel.VerticalSpeed) > 1.0)
                    {
                        sawTouchdown = true;
                    }
                    Assert.Equal(origTels[i].Tel.VerticalSpeed * 3.0, mutTels[i].Tel.VerticalSpeed, precision: 4);
                    Assert.Equal(origTels[i].Tel.VelocityBodyY * 3.0, mutTels[i].Tel.VelocityBodyY, precision: 4);
                }
                else
                {
                    Assert.Equal(origTels[i].Tel.VerticalSpeed, mutTels[i].Tel.VerticalSpeed, precision: 6);
                    Assert.Equal(origTels[i].Tel.VelocityBodyY, mutTels[i].Tel.VelocityBodyY, precision: 6);
                }
            }

            Assert.True(sawTouchdown);
        }

        /// <summary>B-46: o quique entra na janela do pouso, venha da telemetria de 1 s ou só da leitura rápida.</summary>
        [Theory]
        [InlineData("tel")]
        [InlineData("fast")]
        public void Mutate_Vs_CoversBounceButNotLaterContact(string bounceKind)
        {
            var jsonOpts = new JsonSerializerOptions { IncludeFields = true };
            var startUtc = new DateTime(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc);
            var inputs = new List<SimInputEntry>();

            void Add(double t, string kind, bool onGround)
            {
                object state = kind == "tel"
                    ? new SimTelemetry { Title = "C152", Latitude = -23.0, Longitude = -46.0, OnGround = onGround ? 1.0 : 0.0, VerticalSpeed = -100.0 }
                    : new SimFastFlightState { OnGround = onGround ? 1.0 : 0.0, VerticalSpeed = -100.0, TouchdownNormalVelocity = 3.0 };
                inputs.Add(new SimInputEntry(t, kind, JsonSerializer.SerializeToElement(state, state.GetType(), jsonOpts))
                {
                    Utc = startUtc.AddSeconds(t)
                });
            }

            // Toque em t=15; no ar de 15,5 a 18 (quique em t=18); salto de 1 s com contato em t=40, fora da sequência.
            for (int t = 0; t <= 50; t++)
            {
                bool inBounce = t is 16 or 17;
                Add(t, "tel", t == 0 || (t >= 15 && t != 39 && !(inBounce && bounceKind == "tel")));
                if (bounceKind == "fast")
                {
                    Add(t + 0.01, "fast", t == 0 || (t >= 15 && t != 39 && !inBounce));
                }
            }

            var timeline = FlightTimeline.Build(inputs, Array.Empty<SensorFrame>());
            var td = Assert.Single(TouchdownWindows.Find(timeline));
            Assert.Equal(startUtc.AddSeconds(15), td.TouchdownUtc);

            var mutated = TimelineMutator.Apply(timeline, MutationSpec.Parse("vs=0.5"), new SystemRandomSource(1)).Timeline;
            double VsAt(double t)
            {
                var input = mutated.Events.Single(e => e.Input is { } i && i.Kind == bounceKind && e.Utc == startUtc.AddSeconds(t)).Input!;
                return bounceKind == "tel" ? input.As<SimTelemetry>().VerticalSpeed : input.As<SimFastFlightState>().VerticalSpeed;
            }

            double offset = bounceKind == "fast" ? 0.01 : 0.0;
            Assert.Equal(-50.0, VsAt(15 + offset), precision: 4);
            Assert.Equal(-50.0, VsAt(18 + offset), precision: 4);
            Assert.Equal(-100.0, VsAt(20 + offset), precision: 4);
            Assert.Equal(-100.0, VsAt(40 + offset), precision: 4);
        }

        [Fact]
        public void Mutate_Bank_AddsWithSign()
        {
            var jsonOpts = new JsonSerializerOptions { IncludeFields = true };
            var startUtc = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
            var inputs = new List<SimInputEntry>();
            for (int t = 0; t < 20; t++)
            {
                bool onGround = t == 0 || t >= 15;
                double bank = t == 15 ? -2.0 : 0.0;
                var tel = new SimTelemetry
                {
                    Title = "C172SP",
                    Latitude = -23.0,
                    Longitude = -46.0,
                    OnGround = onGround ? 1.0 : 0.0,
                    PlaneBank = bank
                };
                inputs.Add(new SimInputEntry(t, "tel", JsonSerializer.SerializeToElement(tel, jsonOpts))
                {
                    Utc = startUtc.AddSeconds(t)
                });
            }

            var timeline = FlightTimeline.Build(inputs, Array.Empty<SensorFrame>());
            var result = TimelineMutator.Apply(timeline, MutationSpec.Parse("bank=20"), new SystemRandomSource(1));

            var tdTel = result.Timeline.Events
                .Where(e => e.Utc == startUtc.AddSeconds(15) && e.Input is { Kind: "tel" })
                .Select(e => e.Input!.As<SimTelemetry>())
                .Single();

            Assert.Equal(-22.0, tdTel.PlaneBank, precision: 4);

            var postTel = result.Timeline.Events
                .Where(e => e.Utc == startUtc.AddSeconds(16) && e.Input is { Kind: "tel" })
                .Select(e => e.Input!.As<SimTelemetry>())
                .Single();

            Assert.Equal(20.0, postTel.PlaneBank, precision: 4);
        }

        [Fact]
        public void Mutate_SameSeed_SameTimeline()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var timeline = FlightTimeline.Build(inputs, frames);
            var spec = MutationSpec.Parse("vs");

            var r1 = TimelineMutator.Apply(timeline, spec, new SystemRandomSource(5));
            var r2 = TimelineMutator.Apply(timeline, spec, new SystemRandomSource(5));

            Assert.Equal(r1.ScenarioLog, r2.ScenarioLog);
            var td = Assert.Single(TouchdownWindows.Find(timeline));

            double vs1 = r1.Timeline.Events
                .First(e => e.Utc == td.TouchdownUtc && e.Input is { Kind: "tel" })
                .Input!.As<SimTelemetry>().VerticalSpeed;
            double vs2 = r2.Timeline.Events
                .First(e => e.Utc == td.TouchdownUtc && e.Input is { Kind: "tel" })
                .Input!.As<SimTelemetry>().VerticalSpeed;

            Assert.Equal(vs1, vs2, precision: 6);
        }

        [Fact]
        public void Mutate_DifferentSeed_DifferentValue()
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var timeline = FlightTimeline.Build(inputs, frames);
            var spec = MutationSpec.Parse("vs");

            var r1 = TimelineMutator.Apply(timeline, spec, new SystemRandomSource(5));
            var r2 = TimelineMutator.Apply(timeline, spec, new SystemRandomSource(99));

            Assert.NotEqual(r1.ScenarioLog, r2.ScenarioLog);

            var td = Assert.Single(TouchdownWindows.Find(timeline));
            double vs1 = r1.Timeline.Events
                .First(e => e.Utc == td.TouchdownUtc && e.Input is { Kind: "tel" })
                .Input!.As<SimTelemetry>().VerticalSpeed;
            double vs2 = r2.Timeline.Events
                .First(e => e.Utc == td.TouchdownUtc && e.Input is { Kind: "tel" })
                .Input!.As<SimTelemetry>().VerticalSpeed;

            Assert.NotEqual(vs1, vs2);
        }

        [Theory]
        [InlineData("vs=abc")]
        [InlineData("xyz")]
        [InlineData("vs=0")]
        [InlineData("vs=3@0")]
        [InlineData("noflaps=1")]
        [InlineData("engcut=@1")]
        [InlineData(";")]
        public void MutationSpec_Parse_Invalid_Throws(string raw)
        {
            Assert.Throws<ArgumentException>(() => MutationSpec.Parse(raw));
        }

        [Fact]
        public async Task Replay_MutateVs4_FinishesAndRecordsHardLanding()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            string outNormal = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            string outMut = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            try
            {
                var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
                var timeline = FlightTimeline.Build(inputs, frames);

                var normal = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outNormal,
                    Seed = 7,
                    Start = "auto"
                }, timeline));

                var mutated = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outMut,
                    Seed = 7,
                    Start = "auto",
                    Mutations = "vs=4"
                }, timeline));

                Assert.True(mutated.Started);
                Assert.True(mutated.Finished);

                var checks = FlightAuditor.Audit(mutated);
                var brokenInvariants = checks
                    .Where(c => c.Class == AuditClass.Invariante && c.Status == AuditStatus.Falha)
                    .ToList();
                Assert.Empty(brokenInvariants);

                bool lowerPartHealth = mutated.After!.Parts.Any(kv =>
                    normal.After!.Parts.TryGetValue(kv.Key, out var nPart) &&
                    kv.Value.Health < nPart.Health - 1e-4);
                bool hasHardLandingAlert = mutated.Alerts.Count > normal.Alerts.Count;
                string bbText = File.ReadAllText(mutated.BlackboxPath!);
                bool hasHardLandingEvent = bbText.Contains("POUSO DURO", StringComparison.OrdinalIgnoreCase) ||
                                           bbText.Contains("TOQUE:", StringComparison.OrdinalIgnoreCase);

                Assert.True(lowerPartHealth || hasHardLandingAlert || hasHardLandingEvent);
                Assert.True(lowerPartHealth || hasHardLandingAlert, "Esperado alerta adicional ou peça com saúde menor que no voo normal.");
            }
            finally
            {
                if (Directory.Exists(outNormal)) { try { Directory.Delete(outNormal, recursive: true); } catch { } }
                if (Directory.Exists(outMut)) { try { Directory.Delete(outMut, recursive: true); } catch { } }
            }
        }

        [Fact]
        public async Task Replay_NoScenario_SameChecksAsBefore()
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
                    Start = "auto"
                }, timeline));

                Assert.False(result.HasScenario);
                var checks = FlightAuditor.Audit(result);
                Assert.Equal(26, checks.Count);
                Assert.All(checks, c => Assert.Equal(AuditStatus.Ok, c.Status));

                var expectedIds = new[]
                {
                    "inicio", "fim", "resultado", "invalidacao", "saldo", "voo_gravado",
                    "receita", "duracao", "missao_fechada", "contrato_pago_uma_vez", "contrato_falho",
                    "xp", "horimetro_logbook", "pousos",
                    "pecas_saude", "pecas_horas", "pecas_contagem", "pecas_limites", "custo_manutencao",
                    "local", "combustivel_hangar", "combustivel_pago", "blackbox", "desfecho", "erros_app", "alertas_erro"
                };
                Assert.Equal(expectedIds, checks.Select(c => c.Id).ToArray());
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
            }
        }
    }
}
