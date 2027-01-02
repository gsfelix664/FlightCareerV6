using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using FlightCareer.Application.DTOs;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Engine;
using FlightCareer.TestPilot.Scenarios;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    public sealed class ShortFlightIntegrationTests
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
        public async Task ShortFlight_RunsEndToEnd_PaidAndAudited()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            string outDir = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            try
            {
                var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
                var timeline = FlightTimeline.Build(inputs, frames);

                var options = new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    Seed = 7,
                    Start = "auto"
                };

                ReplayResult result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(options, timeline));
                var checks = FlightAuditor.Audit(result);
                ReportWriter.Write(result.RunDirectory, "short-flight", result, checks);

                Assert.True(result.Started, $"Voo bloqueado ao iniciar: {result.StartBlockedReason}");
                Assert.True(result.Finished, "Voo não finalizou.");
                Assert.NotNull(result.Outcome);
                Assert.True(result.Outcome!.Success, $"Outcome sem sucesso: {result.Outcome.Message}");
                Assert.True(result.Outcome.Revenue > 0, $"Receita esperada > 0, obtida {result.Outcome.Revenue}. Msg: {result.Outcome.Message}");

                var failures = checks.Where(c => c.Status == AuditStatus.Falha).ToList();
                Assert.True(
                    failures.Count == 0,
                    "Verificações com FALHA: " + string.Join(" | ", failures.Select(f => $"{f.Id}: esperado={f.Expected}, observado={f.Observed} ({f.Detail})")));

                Assert.Equal("MONITORAMENTO PARADO", result.FinalMonitorStatus); // B-57: o HUD não fica em "FINALIZANDO (5s)"
                Assert.InRange(result.VirtualFlightSeconds, 6 * 60.0, 15 * 60.0);
                Assert.True(result.WallSeconds < 60.0, $"Tempo real excedido: {result.WallSeconds:F2}s");

                Assert.True(File.Exists(Path.Combine(result.RunDirectory, "relatorio.csv")), "relatorio.csv não gerado.");
                Assert.True(File.Exists(Path.Combine(result.RunDirectory, "resumo.md")), "resumo.md não gerado.");
            }
            finally
            {
                if (Directory.Exists(outDir))
                {
                    try { Directory.Delete(outDir, recursive: true); } catch { }
                }
            }
        }

        /// <summary>B-6: o resumo do blackbox traz o pouso final; o pior toque (o da nota) vai em linha própria só quando for outro.</summary>
        [Theory]
        [InlineData(300, "# Pior Toque: 300 fpm")]
        [InlineData(100, null)]
        public async Task TouchAndGo_BlackboxSummary_ShowsFinalLandingAndWorstTouchdown(double touchAndGoFpm, string? expectedWorstLine)
        {
            using var db = await TestCareerDatabase.CreateAsync();
            string outDir = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            try
            {
                var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
                var jsonOptions = new JsonSerializerOptions
                {
                    IncludeFields = true,
                    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
                };

                // Toque e arremetida de 5 s no meio do cruzeiro, bem longe da decolagem e do pouso final (150 fpm)
                DateTime touchUtc = frames[frames.Count / 2].ReceivedUtc;
                var withTouchAndGo = inputs.Select(i =>
                {
                    double sec = (i.Utc - touchUtc).TotalSeconds;
                    if (i.Kind != "tel" || sec < 0 || sec >= 5) return i;
                    var tel = i.Data.Deserialize<SimTelemetry>(jsonOptions);
                    tel.OnGround = 1.0;
                    tel.VerticalSpeed = sec < 1 ? -touchAndGoFpm : 0.0;
                    return i with { Data = JsonSerializer.SerializeToElement(tel, jsonOptions) };
                }).ToList();

                var options = new ReplayOptions { DbPath = db.DbPath, OutDir = outDir, Seed = 7, Start = "auto" };
                ReplayResult result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(options, FlightTimeline.Build(withTouchAndGo, frames)));

                Assert.True(result.Finished, "Voo não finalizou.");
                string[] lines = File.ReadAllLines(result.BlackboxPath!);
                Assert.Equal(2, lines.Count(l => l.Contains("TOQUE_1HZ")));
                Assert.Contains("# Touchdown FPM: 150 fpm", lines);
                Assert.Equal(expectedWorstLine, lines.SingleOrDefault(l => l.StartsWith("# Pior Toque:")));
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
            }
        }

        [Fact]
        public async Task ShortFlight_SameSeed_SameOutcome()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            string outDir1 = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            string outDir2 = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            try
            {
                var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
                var timeline = FlightTimeline.Build(inputs, frames);

                var r1 = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir1,
                    Seed = 42,
                    Start = "auto"
                }, timeline));

                var r2 = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir2,
                    Seed = 42,
                    Start = "auto"
                }, timeline));

                var checks1 = FlightAuditor.Audit(r1);
                var checks2 = FlightAuditor.Audit(r2);

                Assert.NotNull(r1.Outcome);
                Assert.NotNull(r2.Outcome);
                Assert.Equal(r1.Outcome!.Revenue, r2.Outcome!.Revenue);
                Assert.Equal(r1.Outcome.XP, r2.Outcome.XP);
                Assert.Equal(
                    checks1.Select(c => (c.Id, c.Status)).ToList(),
                    checks2.Select(c => (c.Id, c.Status)).ToList());
            }
            finally
            {
                if (Directory.Exists(outDir1)) { try { Directory.Delete(outDir1, recursive: true); } catch { } }
                if (Directory.Exists(outDir2)) { try { Directory.Delete(outDir2, recursive: true); } catch { } }
            }
        }

        [Fact]
        public void Auditor_FlagsBalanceMismatch()
        {
            var result = new ReplayResult
            {
                Started = true,
                Finished = true,
                Outcome = new FlightOutcome
                {
                    Success = true,
                    Revenue = 1000,
                    XP = 100,
                    Message = "OK"
                },
                Before = new CareerSnapshot
                {
                    Balance = 10_000,
                    ExperiencePoints = 0,
                    TotalHours = 1.0,
                    AirframeHours = 1.0,
                    LandingsCount = 1,
                    PilotAirportIcao = "TSTA",
                    AircraftLocationIcao = "TSTA"
                },
                After = new CareerSnapshot
                {
                    Balance = 11_010, // 10 a mais que os 1.000 lançados
                    ExperiencePoints = 100,
                    TotalHours = 1.2,
                    AirframeHours = 1.2,
                    LandingsCount = 2,
                    PilotAirportIcao = "TSTB",
                    AircraftLocationIcao = "TSTB",
                    Transactions = new List<FinancialTransaction>
                    {
                        new()
                        {
                            Id = Guid.NewGuid(),
                            Type = TransactionType.Income,
                            Amount = 1000,
                            Description = "Missão"
                        }
                    }
                }
            };

            var checks = FlightAuditor.Audit(result);
            var saldo = Assert.Single(checks, c => c.Id == "saldo");
            Assert.Equal(AuditStatus.Falha, saldo.Status);
        }
    }
}
