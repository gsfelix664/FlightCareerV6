using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
