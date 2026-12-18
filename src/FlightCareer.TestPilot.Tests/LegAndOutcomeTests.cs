using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using FlightCareer.Application.DTOs;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Sensors;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Engine;
using FlightCareer.TestPilot.Fuzz;
using FlightCareer.TestPilot.Scenarios;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    public sealed class LegAndOutcomeTests
    {
        private static readonly JsonSerializerOptions TelemetryJsonOptions = new()
        {
            IncludeFields = true
        };

        private static string CreateTempDir(string prefix)
        {
            string dir = Path.Combine(Path.GetTempPath(), prefix, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void WriteBlackboxFile(string path, IEnumerable<string> rows, string? finalStatus)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Timestamp;ElapsedSec;Origin;Dest;Latitude;Longitude");
            foreach (var r in rows)
            {
                sb.AppendLine(r);
            }
            if (!string.IsNullOrWhiteSpace(finalStatus))
            {
                sb.AppendLine("# --- RESUMO DE ENCERRAMENTO DA BLACKBOX ---");
                sb.AppendLine($"# Status Final: {finalStatus}");
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        private static ReplayResult CreateLossBaseResult(string blackboxPath, double conditionValue, double txAmount, bool missionAccepted)
        {
            var missionId = Guid.NewGuid();
            return new ReplayResult
            {
                Started = true,
                Finished = false,
                Cancelled = false,
                TotalLoss = true,
                Outcome = null,
                ExpectedOutcome = ExpectedOutcome.Perda,
                ExpectedOutcomeSource = "--expect",
                BlackboxPath = blackboxPath,
                Prepared = new PreparedFlight(
                    Guid.NewGuid(), Guid.NewGuid(), "PT-TST", missionId, "carga_a", "Carga Teste",
                    "TSTA", "TSTA", new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc), 40.0,
                    Array.Empty<string>(), MissionDestinationIcao: "TSTB"),
                Before = new CareerSnapshot
                {
                    Balance = 10_000.0,
                    ExperiencePoints = 200,
                    TotalHours = 5.0,
                    AirframeHours = 10.0,
                    LandingsCount = 3,
                    FuelAmount = 40.0,
                    PilotAirportIcao = "TSTA",
                    AircraftLocationIcao = "TSTA",
                    MissionExists = true,
                    MissionIsAccepted = true
                },
                After = new CareerSnapshot
                {
                    Balance = 10_000.0 + txAmount,
                    ExperiencePoints = 200,
                    TotalHours = 5.2,
                    AirframeHours = 10.0,
                    LandingsCount = 3,
                    FuelAmount = 38.0,
                    PilotAirportIcao = "TSTA",
                    AircraftLocationIcao = "TSTA",
                    Conditions = new AircraftConditionSnapshot(conditionValue, conditionValue, conditionValue, conditionValue, 90.0, 95.0),
                    Flights = new List<Flight>
                    {
                        new() { Id = Guid.NewGuid(), Revenue = 0.0, XP = 0, DurationHours = 0.2 }
                    },
                    Transactions = txAmount > 0.0
                        ? new List<FinancialTransaction>
                        {
                            new() { Id = Guid.NewGuid(), Type = TransactionType.Income, Amount = txAmount, Category = "Missão", RelatedMissionId = missionId.ToString() }
                        }
                        : Array.Empty<FinancialTransaction>(),
                    MissionExists = true,
                    MissionIsAccepted = missionAccepted
                }
            };
        }

        [Fact]
        public void OriginalBlackbox_Read_ParsesFirstRowAndFinalStatus()
        {
            string dir = CreateTempDir("FlightCareer-BB-Read");
            try
            {
                string file = Path.Combine(dir, "flight_20261208_063737_SIVE_SDAM_PR-NMS.csv");
                File.WriteAllLines(file, new[]
                {
                    "Timestamp;ElapsedSec;Origin;Dest",
                    "# [EVENTO 1.0s] CONFIG_SIM: danos de colisão: ligado",
                    "2026-12-08 06:37:38;1.0;SIVE;SDAM",
                    "2026-12-08 06:37:41;4.0;SIVE;SDAM",
                    "2026-12-08 06:37:44;7.0;SIVE;SDAM",
                    "# --- RESUMO DE ENCERRAMENTO DA BLACKBOX ---",
                    "# Status Final: POUSO_FORCADO"
                });

                var info = OriginalBlackbox.Read(file);
                Assert.NotNull(info);
                Assert.Equal(new DateTime(2026, 12, 8, 6, 37, 38, DateTimeKind.Unspecified), info!.FirstDataLocal);
                Assert.Equal("POUSO_FORCADO", info.FinalStatus);
            }
            finally
            {
                try { Directory.Delete(dir, recursive: true); } catch { }
            }
        }

        [Fact]
        public void OriginalBlackbox_Find_PicksMatchingLegInLocalTime()
        {
            string dir = CreateTempDir("FlightCareer-BB-Find");
            try
            {
                var tz = TimeZoneInfo.CreateCustomTimeZone("UTC-03", TimeSpan.FromHours(-3), "UTC-03", "UTC-03");

                WriteBlackboxFile(
                    Path.Combine(dir, "flight_20261208_054424_SDAM_SDAM_PR-NMS.csv"),
                    new[] { "2026-12-08 05:44:25;1.0;SDAM;SDAM;-22.859;-47.108" },
                    "VOO_CONCLUIDO");
                WriteBlackboxFile(
                    Path.Combine(dir, "flight_20261208_060323_SSPZ_SDAM_PR-NMS.csv"),
                    new[] { "2026-12-08 06:03:24;1.0;SSPZ;SDAM;-22.700;-47.000" },
                    "VOO_CONCLUIDO");
                WriteBlackboxFile(
                    Path.Combine(dir, "flight_20261208_063737_SIVE_SDAM_PR-NMS.csv"),
                    new[] { "2026-12-08 06:37:38;1.0;SIVE;SDAM;-23.506;-48.000" },
                    "POUSO_FORCADO");

                // Perna 2: 09:03:00Z .. 09:20:00Z -> local UTC-3 = 06:03:00 .. 06:20:00
                var match = OriginalBlackbox.Find(
                    dir,
                    new DateTime(2026, 12, 8, 9, 3, 0, DateTimeKind.Utc),
                    new DateTime(2026, 12, 8, 9, 20, 0, DateTimeKind.Utc),
                    tz);
                Assert.NotNull(match);
                Assert.Equal("flight_20261208_060323_SSPZ_SDAM_PR-NMS.csv", match!.FileName);

                // Fora da janela (10:00Z .. 10:15Z -> local 07:00 .. 07:15)
                var none = OriginalBlackbox.Find(
                    dir,
                    new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc),
                    new DateTime(2026, 12, 8, 10, 15, 0, DateTimeKind.Utc),
                    tz);
                Assert.Null(none);
            }
            finally
            {
                try { Directory.Delete(dir, recursive: true); } catch { }
            }
        }

        [Fact]
        public void Auditor_ExpectPerda_TotalLossPasses()
        {
            string dir = CreateTempDir("FlightCareer-BB-PerdaOk");
            try
            {
                string bbPath = Path.Combine(dir, "flight_perda.csv");
                WriteBlackboxFile(
                    bbPath,
                    Enumerable.Range(0, 12).Select(i => $"2026-12-08 12:00:{i:D2};1.0;TSTA;TSTA;-23.0;-46.0"),
                    "PERDA_TOTAL_DESTRUIDA");

                var result = CreateLossBaseResult(bbPath, conditionValue: 0.0, txAmount: 0.0, missionAccepted: false);
                var checks = FlightAuditor.Audit(result);

                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "fim").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "resultado").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "xp").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "desfecho").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "acidente").Status);
            }
            finally
            {
                try { Directory.Delete(dir, recursive: true); } catch { }
            }
        }

        [Fact]
        public void Auditor_ExpectPerda_RevenueBreaksAccidentInvariant()
        {
            string dir = CreateTempDir("FlightCareer-BB-PerdaFail");
            try
            {
                string bbPath = Path.Combine(dir, "flight_perda_fail.csv");
                WriteBlackboxFile(
                    bbPath,
                    Enumerable.Range(0, 12).Select(i => $"2026-12-08 12:00:{i:D2};1.0;TSTA;TSTA;-23.0;-46.0"),
                    "PERDA_TOTAL_DESTRUIDA");

                var result = CreateLossBaseResult(bbPath, conditionValue: 0.0, txAmount: 100.0, missionAccepted: false);
                var checks = FlightAuditor.Audit(result);

                var accident = Assert.Single(checks, c => c.Id == "acidente");
                Assert.Equal(AuditClass.Invariante, accident.Class);
                Assert.Equal(AuditStatus.Falha, accident.Status);
            }
            finally
            {
                try { Directory.Delete(dir, recursive: true); } catch { }
            }
        }

        [Fact]
        public void Auditor_ExpectForcado_SuccessFalsePasses()
        {
            string dir = CreateTempDir("FlightCareer-BB-Forcado");
            try
            {
                string bbPath = Path.Combine(dir, "flight_forcado.csv");
                WriteBlackboxFile(
                    bbPath,
                    Enumerable.Range(0, 12).Select(i => $"2026-12-08 12:00:{i:D2};1.0;TSTA;TSTA;-23.0;-46.0"),
                    "POUSO_FORCADO");

                var result = new ReplayResult
                {
                    Started = true,
                    Finished = true,
                    ExpectedOutcome = ExpectedOutcome.Forcado,
                    ExpectedOutcomeSource = "--expect",
                    BlackboxPath = bbPath,
                    Outcome = new FlightOutcome
                    {
                        Success = false,
                        Destination = "TSTA",
                        IsOffFieldLanding = true,
                        Revenue = 0,
                        XP = 25,
                        Message = "Pouso forçado fora de pista"
                    }
                };

                var checks = FlightAuditor.Audit(result);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "fim").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "resultado").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "desfecho").Status);
                Assert.DoesNotContain(checks, c => c.Id == "acidente");
            }
            finally
            {
                try { Directory.Delete(dir, recursive: true); } catch { }
            }
        }

        [Fact]
        public void Auditor_ExpectConcluido_Unchanged()
        {
            string dir = CreateTempDir("FlightCareer-BB-Concluido");
            try
            {
                string bbPath = Path.Combine(dir, "flight_concluido.csv");
                WriteBlackboxFile(
                    bbPath,
                    Enumerable.Range(0, 12).Select(i => $"2026-12-08 12:00:{i:D2};1.0;TSTA;TSTB;-22.8;-46.0"),
                    "VOO_CONCLUIDO");

                var result = new ReplayResult
                {
                    Started = true,
                    Finished = true,
                    ExpectedOutcome = ExpectedOutcome.Concluido,
                    Outcome = new FlightOutcome { Success = true, Destination = "TSTB", Revenue = 1000, XP = 100, Message = "OK" },
                    BlackboxPath = bbPath,
                    Before = new CareerSnapshot { Balance = 1000, ExperiencePoints = 0, TotalHours = 1.0, AirframeHours = 1.0, LandingsCount = 1, FuelAmount = 40, PilotAirportIcao = "TSTA", AircraftLocationIcao = "TSTA", MissionExists = true, MissionIsAccepted = true },
                    After = new CareerSnapshot
                    {
                        Balance = 2000,
                        ExperiencePoints = 100,
                        TotalHours = 1.2,
                        AirframeHours = 1.2,
                        LandingsCount = 2,
                        FuelAmount = 38,
                        PilotAirportIcao = "TSTB",
                        AircraftLocationIcao = "TSTB",
                        Flights = new List<Flight> { new() { Revenue = 1000, XP = 100, DurationHours = 0.2 } },
                        Transactions = new List<FinancialTransaction> { new() { Type = TransactionType.Income, Amount = 1000, Category = "Missão" } },
                        MissionExists = false,
                        MissionIsAccepted = false
                    }
                };

                var checks = FlightAuditor.Audit(result);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "fim").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "resultado").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "xp").Status);
                Assert.Equal(AuditStatus.Ok, Assert.Single(checks, c => c.Id == "desfecho").Status);
                Assert.DoesNotContain(checks, c => c.Id == "acidente");
            }
            finally
            {
                try { Directory.Delete(dir, recursive: true); } catch { }
            }
        }

        [Fact]
        public void SeedFlightLibrary_ParsesAtSuffix()
        {
            var (path1, start1) = SeedFlightLibrary.ParseFlightSpec("x-input.jsonl.gz@1240");
            Assert.Equal("x-input.jsonl.gz", path1);
            Assert.Equal("1240", start1);

            var (path2, start2) = SeedFlightLibrary.ParseFlightSpec(@"C:\a@b\x-input.jsonl.gz");
            Assert.Equal(@"C:\a@b\x-input.jsonl.gz", path2);
            Assert.Equal("auto", start2);

            var (path3, start3) = SeedFlightLibrary.ParseFlightSpec("x-input.jsonl.gz@12,5");
            Assert.Equal("x-input.jsonl.gz", path3);
            Assert.Equal("12,5", start3);

            string dir = CreateTempDir("FlightCareer-SeedDirAt");
            try
            {
                Assert.ThrowsAsync<ArgumentException>(() => SeedFlightLibrary.LoadAsync(new[] { $"{dir}@1240" })).GetAwaiter().GetResult();
            }
            finally
            {
                try { Directory.Delete(dir, recursive: true); } catch { }
            }
        }

        [Fact]
        public async Task Replay_CutAuto_SyntheticTwoLegs_StopsAtLegEnd()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            string outAuto = CreateTempDir("FlightCareer-CutAuto");
            string outOff = CreateTempDir("FlightCareer-CutOff");
            try
            {
                var leg1Start = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
                var (inputs1, frames1) = ShortFlightScenario.Build(new ShortFlightSpec(
                    StartUtc: leg1Start,
                    OriginLat: -23.0000,
                    OriginLon: -46.0000,
                    OriginElevFt: 2000,
                    DestLat: -22.8000,
                    DestLon: -46.0000,
                    DestElevFt: 2100));

                DateTime leg1LastUtc = inputs1[^1].Utc;
                var loadingInputs = Enumerable.Range(1, 3)
                    .Select(s => new SimInputEntry(
                        s,
                        "tel",
                        JsonSerializer.SerializeToElement(new SimTelemetry { Latitude = 0.0, Longitude = 90.0, OnGround = 0.0 }, TelemetryJsonOptions))
                    { Utc = leg1LastUtc.AddSeconds(5 * s) })
                    .ToList();

                DateTime leg2Start = leg1LastUtc.AddSeconds(30);
                var (inputs2, frames2) = ShortFlightScenario.Build(new ShortFlightSpec(
                    StartUtc: leg2Start,
                    OriginLat: -22.8000,
                    OriginLon: -46.0000,
                    OriginElevFt: 2100,
                    DestLat: -23.0000,
                    DestLon: -46.0000,
                    DestElevFt: 2000));

                var allInputs = inputs1.Concat(loadingInputs).Concat(inputs2).ToList();
                var allFrames = frames1.Concat(frames2).ToList();
                var timeline = FlightTimeline.Build(allInputs, allFrames);

                var resAuto = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outAuto,
                    Seed = 7,
                    Start = "auto",
                    Cut = "auto"
                }, timeline));

                Assert.True(resAuto.Started, resAuto.StartBlockedReason);
                Assert.True(resAuto.Finished);
                Assert.NotNull(resAuto.Outcome);
                Assert.True(resAuto.Outcome!.Success);
                Assert.Equal("TSTB", resAuto.Prepared!.ExpectedDestinationIcao);
                Assert.NotNull(resAuto.EffectiveTimeline);
                Assert.True(resAuto.EffectiveTimeline!.Events.Count < timeline.Events.Count);
                Assert.InRange(resAuto.VirtualFlightSeconds, 5 * 60.0, 15 * 60.0);

                var resOff = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outOff,
                    Seed = 7,
                    Start = "auto",
                    Cut = "off"
                }, timeline));

                Assert.True(resOff.Started, resOff.StartBlockedReason);
                Assert.Equal("TSTA", resOff.Prepared!.ExpectedDestinationIcao);
                Assert.Equal(timeline.Events.Count, resOff.EffectiveTimeline!.Events.Count);
            }
            finally
            {
                try { Directory.Delete(outAuto, recursive: true); } catch { }
                try { Directory.Delete(outOff, recursive: true); } catch { }
            }
        }

        [Fact]
        public void FuzzCase_LegacyJsonAndBuildReproCommand_HandlesStartAndExpect()
        {
            const string legacyJson = """
                {
                  "caso": {
                    "iteracao": 0,
                    "sementeMestre": 1,
                    "sementeCaso": 123,
                    "voo": "seed",
                    "arquivoVoo": "seed-input.jsonl.gz",
                    "aviao": null,
                    "escolhaMissao": "melhor",
                    "mutacoes": "",
                    "caos": "",
                    "estado": ""
                  },
                  "db": null,
                  "pilot": null,
                  "comando": "",
                  "resultado": null,
                  "checks": [],
                  "excecao": null
                }
                """;

            var exported = JsonSerializer.Deserialize<FuzzExportedCase>(legacyJson);
            Assert.NotNull(exported);
            Assert.Equal("auto", exported!.Caso.Inicio);
            Assert.Equal("auto", exported.Caso.Desfecho);

            var legCase = exported.Caso with { Inicio = "3290", Desfecho = "forcado" };
            string cmd = FuzzRunner.BuildReproCommand(legCase, null, null);
            var tokens = FuzzRunner.SplitCommandLine(cmd);
            int replayIndex = Array.IndexOf(tokens, "replay");
            Assert.True(Program.TryParseReplayArgs(tokens.Skip(replayIndex + 1).ToArray(), out var parsed, out var err), err);
            Assert.Equal("3290", parsed.Start);
            Assert.Equal("forcado", parsed.Expect);
        }
    }
}
