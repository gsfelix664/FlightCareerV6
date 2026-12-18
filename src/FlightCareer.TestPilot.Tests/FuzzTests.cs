using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Engine;
using FlightCareer.TestPilot.Fuzz;
using FlightCareer.TestPilot.Scenarios;
using FlightCareer.TestPilot.Scenarios.Chaos;
using FlightCareer.TestPilot.Scenarios.Mutations;
using FlightCareer.TestPilot.Scenarios.State;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    public sealed class FuzzTests
    {
        private static ShortFlightSpec CreateDefaultSpec() => new(
            StartUtc: new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc),
            OriginLat: -23.0000,
            OriginLon: -46.0000,
            OriginElevFt: 2000,
            DestLat: -22.8000,
            DestLon: -46.0000,
            DestElevFt: 2100,
            Title: "C172SP G1000 Passengers",
            StartFuelGallons: 40,
            TouchdownFpm: 150);

        private static SeedFlight BuildShortSeed(string name = "voo-curto", string path = "voo-curto-input.jsonl.gz")
        {
            var (inputs, frames) = ShortFlightScenario.Build(CreateDefaultSpec());
            var timeline = FlightTimeline.Build(inputs, frames);
            return new SeedFlight(name, path, timeline);
        }

        [Fact]
        public void CaseSeed_IsStableAndSpread()
        {
            int s10 = FuzzCaseSampler.CaseSeed(1, 0);
            int s11 = FuzzCaseSampler.CaseSeed(1, 1);
            int s20 = FuzzCaseSampler.CaseSeed(2, 0);

            Assert.Equal(151149761, s10);
            Assert.Equal(479680206, s11);
            Assert.Equal(1703865447, s20);

            Assert.True(s10 >= 0 && s11 >= 0 && s20 >= 0);
            Assert.Equal(3, new[] { s10, s11, s20 }.Distinct().Count());
        }

        [Fact]
        public void Sampler_SameMasterSeed_SameCases()
        {
            var seeds = new[]
            {
                BuildShortSeed("voo-a", "a-input.jsonl.gz"),
                BuildShortSeed("voo-b", "b-input.jsonl.gz")
            };
            var hangar = new[]
            {
                new HangarAircraft("PT-TST", "C172SP G1000"),
                new HangarAircraft("PR-ABC", "C172SP G1000")
            };

            var run1 = Enumerable.Range(0, 50)
                .Select(i => FuzzCaseSampler.Sample(42, i, seeds, hangar))
                .ToList();
            var run2 = Enumerable.Range(0, 50)
                .Select(i => FuzzCaseSampler.Sample(42, i, seeds, hangar))
                .ToList();
            var other = Enumerable.Range(0, 50)
                .Select(i => FuzzCaseSampler.Sample(43, i, seeds, hangar))
                .ToList();

            Assert.Equal(run1, run2);
            Assert.NotEqual(run1, other);
        }

        [Fact]
        public void Sampler_RespectsLimitsAndExclusions()
        {
            var seeds = new[]
            {
                BuildShortSeed("voo-a", "a-input.jsonl.gz"),
                BuildShortSeed("voo-b", "b-input.jsonl.gz")
            };
            var hangar = new[]
            {
                new HangarAircraft("PT-TST", "C172SP G1000"),
                new HangarAircraft("PR-ABC", "C172SP G1000")
            };
            var prefixes = hangar.Select(h => h.Prefix).ToArray();

            var seenMutations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenChaos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenState = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < 1000; i++)
            {
                var c = FuzzCaseSampler.Sample(99, i, seeds, hangar);

                Assert.Contains(c.EscolhaMissao, new[] { "melhor", "aleatoria" });
                if (c.Aviao != null)
                {
                    Assert.Contains(c.Aviao, prefixes);
                }

                var muts = SplitTokens(c.Mutacoes);
                var nonRouteMuts = muts.Where(m => !FuzzProfile.RouteMutationTokens.Contains(m, StringComparer.OrdinalIgnoreCase)).ToList();
                var chaos = SplitTokens(c.Caos);
                var states = SplitTokens(c.Estado);

                Assert.InRange(nonRouteMuts.Count, 0, 4);
                Assert.InRange(muts.Count, 0, 6);
                Assert.InRange(chaos.Count, 0, 2);
                Assert.InRange(states.Count, 0, 2);

                Assert.Equal(muts.Count, muts.Distinct(StringComparer.OrdinalIgnoreCase).Count());
                Assert.Equal(chaos.Count, chaos.Distinct(StringComparer.OrdinalIgnoreCase).Count());
                Assert.Equal(states.Count, states.Distinct(StringComparer.OrdinalIgnoreCase).Count());

                AssertNoExclusivePair(muts);
                AssertNoExclusivePair(chaos);
                AssertNoExclusivePair(states);

                MutationSpec.Parse(c.Mutacoes);
                ChaosSpec.Parse(c.Caos);
                StateSpec.Parse(c.Estado);

                foreach (var m in muts) seenMutations.Add(m);
                foreach (var ch in chaos) seenChaos.Add(ch);
                foreach (var st in states) seenState.Add(st);
            }

            foreach (var token in FuzzProfile.MutationTokens) Assert.Contains(token, seenMutations);
            foreach (var token in FuzzProfile.ChaosTokens) Assert.Contains(token, seenChaos);
            foreach (var token in FuzzProfile.StateTokens) Assert.Contains(token, seenState);
        }

        [Theory]
        [InlineData("wornparts=3;balance=-5000", 2)]
        [InlineData("tbo", 1)]
        [InlineData("fullparts;inspdue", 2)]
        [InlineData("balance", 1)]
        public void StateSpec_Parse_Valid(string raw, int expectedCount)
        {
            var items = StateSpec.Parse(raw);
            Assert.Equal(expectedCount, items.Count);
        }

        [Theory]
        [InlineData("wornparts=0")]
        [InlineData("balance=x")]
        [InlineData("foo")]
        [InlineData("wornparts;fullparts")]
        [InlineData("fullparts=1")]
        [InlineData("tbo=2")]
        [InlineData("   ")]
        public void StateSpec_Parse_Invalid_Throws(string raw)
        {
            Assert.Throws<ArgumentException>(() => StateSpec.Parse(raw));
        }

        [Fact]
        public async Task Replay_StateWornParts_AppliesBeforeSnapshot()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            var seedFlight = BuildShortSeed();
            string outDir = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            try
            {
                var result = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    UseOutDirDirectly = true,
                    Seed = 7,
                    Start = "auto",
                    State = "wornparts=3"
                }, seedFlight.Timeline));

                Assert.NotNull(result.Before);
                int wornCount = result.Before!.Parts.Values.Count(p => p.Health <= 5.0);
                Assert.Equal(3, wornCount);
                Assert.Contains(result.Prepared!.Adjustments, a => a.StartsWith("estado: wornparts=3", StringComparison.Ordinal));
                Assert.Contains(result.ScenarioLog, s => s.StartsWith("estado: wornparts=3", StringComparison.Ordinal));
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
            }
        }

        [Fact]
        public async Task Replay_MissionPickRandom_IsDeterministic()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            var cs = new SqliteConnectionStringBuilder { DataSource = db.DbPath, Pooling = false }.ConnectionString;
            await using (var ctx = WorkDbContextFactory.FromConnectionString(cs).CreateDbContext())
            {
                var exp = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
                ctx.Missions.AddRange(
                    new Mission
                    {
                        Id = Guid.NewGuid(),
                        Title = "Voo Carga A",
                        Description = "Teste A",
                        OriginICAO = "TSTA",
                        DestinationICAO = "TSTB",
                        PayloadLbs = 200,
                        PassengerCount = 0,
                        RewardMoney = 1200,
                        ExperienceGain = 110,
                        DistanceNM = 12,
                        ExpirationTime = exp,
                        IsAccepted = false,
                        RequiredPhase = CareerPhase.Phase1_FlightSchool,
                        MissionCategoryType = "Carga",
                        SubId = "carga_a"
                    },
                    new Mission
                    {
                        Id = Guid.NewGuid(),
                        Title = "Voo Carga B",
                        Description = "Teste B",
                        OriginICAO = "TSTA",
                        DestinationICAO = "TSTB",
                        PayloadLbs = 250,
                        PassengerCount = 0,
                        RewardMoney = 1400,
                        ExperienceGain = 120,
                        DistanceNM = 12,
                        ExpirationTime = exp,
                        IsAccepted = false,
                        RequiredPhase = CareerPhase.Phase1_FlightSchool,
                        MissionCategoryType = "Carga",
                        SubId = "carga_b"
                    },
                    new Mission
                    {
                        Id = Guid.NewGuid(),
                        Title = "Voo Local C",
                        Description = "Teste C",
                        OriginICAO = "TSTA",
                        DestinationICAO = "TSTA",
                        PayloadLbs = 170,
                        PassengerCount = 1,
                        RewardMoney = 900,
                        ExperienceGain = 90,
                        DistanceNM = 10,
                        ExpirationTime = exp,
                        IsAccepted = false,
                        RequiredPhase = CareerPhase.Phase1_FlightSchool,
                        MissionCategoryType = "Instrucao",
                        SubId = "instrucao_c"
                    });
                await ctx.SaveChangesAsync();
            }

            var seedFlight = BuildShortSeed();
            string out1 = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            string out2 = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Out", Guid.NewGuid().ToString("N"));
            try
            {
                var r1 = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = out1,
                    UseOutDirDirectly = true,
                    Seed = 123,
                    MissionPick = "aleatoria"
                }, seedFlight.Timeline));

                var r2 = SingleThreadPump.Run(() => ReplayRunner.RunAsync(new ReplayOptions
                {
                    DbPath = db.DbPath,
                    OutDir = out2,
                    UseOutDirDirectly = true,
                    Seed = 123,
                    MissionPick = "aleatoria"
                }, seedFlight.Timeline));

                Assert.Equal(r1.Prepared!.MissionId, r2.Prepared!.MissionId);
                Assert.Equal(r1.Prepared.MissionSubId, r2.Prepared.MissionSubId);
                Assert.Contains(r1.Prepared.Adjustments, a => a.StartsWith("missão sorteada:", StringComparison.Ordinal));
            }
            finally
            {
                if (Directory.Exists(out1)) { try { Directory.Delete(out1, recursive: true); } catch { } }
                if (Directory.Exists(out2)) { try { Directory.Delete(out2, recursive: true); } catch { } }
            }
        }

        [Fact]
        public async Task MemoryDatabase_ClonesAreIsolatedAndReleased()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            using var master = await MemoryDatabaseMaster.LoadAsync(db.DbPath);

            string cloneAConnectionString;
            using (var cloneA = master.Clone())
            using (var cloneB = master.Clone())
            {
                cloneAConnectionString = cloneA.ConnectionString;

                await using (var ctxA = await WorkDbContextFactory.FromConnectionString(cloneA.ConnectionString).CreateDbContextAsync())
                {
                    var pilotA = await ctxA.Pilots.FirstAsync(p => p.Id == db.PilotId);
                    pilotA.Balance = 999_999.0;
                    await ctxA.SaveChangesAsync();
                }

                await using (var ctxB = await WorkDbContextFactory.FromConnectionString(cloneB.ConnectionString).CreateDbContextAsync())
                {
                    var pilotB = await ctxB.Pilots.AsNoTracking().FirstAsync(p => p.Id == db.PilotId);
                    Assert.Equal(100_000.0, pilotB.Balance, precision: 2);
                }
            }

            await using var verifyConn = new SqliteConnection(cloneAConnectionString);
            await verifyConn.OpenAsync();
            await using var cmd = verifyConn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table'";
            long tableCount = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            Assert.Equal(0L, tableCount);
        }

        [Fact]
        public async Task Fuzz_ShortFlight_IsDeterministic()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            var library = new SeedFlightLibrary(new[] { BuildShortSeed() });
            string out1 = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Fuzz", Guid.NewGuid().ToString("N"));
            string out2 = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Fuzz", Guid.NewGuid().ToString("N"));
            try
            {
                var sum1 = await FuzzRunner.RunAsync(new FuzzOptions
                {
                    Runs = 4,
                    MasterSeed = 7,
                    Seeds = library,
                    DbPath = db.DbPath,
                    OutDir = out1,
                    DbMode = FuzzDbMode.Memory,
                    ProgressWriter = _ => { }
                });

                var sum2 = await FuzzRunner.RunAsync(new FuzzOptions
                {
                    Runs = 4,
                    MasterSeed = 7,
                    Seeds = library,
                    DbPath = db.DbPath,
                    OutDir = out2,
                    DbMode = FuzzDbMode.Memory,
                    ProgressWriter = _ => { }
                });

                Assert.Equal(4, sum1.CompletedRuns);
                Assert.Equal(4, sum2.CompletedRuns);
                Assert.True(File.Exists(Path.Combine(out1, "resumo.md")));
                Assert.True(File.Exists(Path.Combine(out2, "resumo.md")));

                var lines1 = ReadCsvWithoutWallSeconds(Path.Combine(out1, "fuzz.csv"));
                var lines2 = ReadCsvWithoutWallSeconds(Path.Combine(out2, "fuzz.csv"));
                Assert.Equal(lines1, lines2);
            }
            finally
            {
                if (Directory.Exists(out1)) { try { Directory.Delete(out1, recursive: true); } catch { } }
                if (Directory.Exists(out2)) { try { Directory.Delete(out2, recursive: true); } catch { } }
            }
        }

        [Fact]
        public async Task Fuzz_FailingCase_ExportsAndReproduces()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            var seedFlight = BuildShortSeed();
            var library = new SeedFlightLibrary(new[] { seedFlight });

            // Encontra uma semente mestre onde iterações 0 e 2 não sorteiam achados conhecidos (refinish, groundfuel, teleport).
            int masterSeed = 1;
            var hangar = new[] { new HangarAircraft("PT-TST", "C172SP G1000") };
            while (true)
            {
                var c0 = FuzzCaseSampler.Sample(masterSeed, 0, library.Flights, hangar);
                var c2 = FuzzCaseSampler.Sample(masterSeed, 2, library.Flights, hangar);
                if (!HasKnownFindingToken(c0) && !HasKnownFindingToken(c2))
                {
                    break;
                }
                masterSeed++;
            }

            int iter1Seed = FuzzCaseSampler.CaseSeed(masterSeed, 1);
            string outDir = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Fuzz", Guid.NewGuid().ToString("N"));
            string reproOutDir = Path.Combine(Path.GetTempPath(), "FlightCareer-TestPilot-Repro", Guid.NewGuid().ToString("N"));
            try
            {
                var summary = await FuzzRunner.RunAsync(new FuzzOptions
                {
                    Runs = 3,
                    MasterSeed = masterSeed,
                    Seeds = library,
                    DbPath = db.DbPath,
                    OutDir = outDir,
                    DbMode = FuzzDbMode.Memory,
                    ProgressWriter = _ => { },
                    ExtraChecks = r => r.Seed == iter1Seed
                        ? new[]
                        {
                            new AuditCheck(
                                "falha_forcada_teste",
                                AuditStatus.Falha,
                                "ok",
                                "falha",
                                "invariante forçada na iteração 1",
                                AuditClass.Invariante)
                        }
                        : Array.Empty<AuditCheck>()
                });

                Assert.Equal(1, summary.ExitCode);
                Assert.Equal(1, summary.FailedCases);

                string expectedCaseDir = Path.Combine(outDir, "casos", $"0001-{iter1Seed}");
                string casoJsonPath = Path.Combine(expectedCaseDir, "caso.json");
                string effectiveInputPath = Path.Combine(expectedCaseDir, "voo-efetivo-input.jsonl.gz");

                Assert.True(File.Exists(casoJsonPath));
                Assert.True(File.Exists(effectiveInputPath));

                var remainingDirs = Directory.GetDirectories(Path.Combine(outDir, "casos"));
                Assert.Single(remainingDirs);
                Assert.Equal(Path.GetFullPath(expectedCaseDir), Path.GetFullPath(remainingDirs[0]));

                var reRead = SimInputLogReader.Read(effectiveInputPath);
                Assert.Equal(0, reRead.SkippedLines);
                Assert.Equal("meta", reRead.Entries[0].Kind);
                Assert.True(reRead.Entries[0].Data.GetProperty("fuzz").GetBoolean());

                var iter1Record = summary.Records[1];
                var (exported, reproResult, reproChecks) = await FuzzRunner.ReproduceAsync(
                    casoJsonPath,
                    overrideOutDir: reproOutDir,
                    timeline: seedFlight.Timeline);

                Assert.Equal(iter1Seed, exported.Caso.SementeCaso);
                Assert.Equal(iter1Seed, reproResult.Seed);

                var originalStatuses = iter1Record.AllChecks
                    .Where(c => c.Id != "falha_forcada_teste")
                    .ToDictionary(c => c.Id, c => c.Status, StringComparer.Ordinal);
                var reproStatuses = reproChecks
                    .ToDictionary(c => c.Id, c => c.Status, StringComparer.Ordinal);

                Assert.Equal(originalStatuses.Keys.OrderBy(k => k), reproStatuses.Keys.OrderBy(k => k));
                foreach (var kv in originalStatuses)
                {
                    Assert.Equal(kv.Value, reproStatuses[kv.Key]);
                }
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
                if (Directory.Exists(reproOutDir)) { try { Directory.Delete(reproOutDir, recursive: true); } catch { } }
            }
        }

        [Fact]
        public void ReproCommand_ParsesBackToSameOptions()
        {
            var c = new FuzzCase(
                Iteracao: 7,
                SementeMestre: 1,
                SementeCaso: 987654,
                Voo: "voo teste",
                ArquivoVoo: @"C:\pasta com espacos\voo-input.jsonl.gz",
                Aviao: "PR-DJJ",
                EscolhaMissao: "aleatoria",
                Mutacoes: "vs;taxispeed;skid",
                Caos: "pause;fuelzero",
                Estado: "wornparts;balance");

            string cmd = FuzzRunner.BuildReproCommand(
                c,
                @"C:\pasta db\flightcareer.db",
                "Piloto Teste");

            var tokens = FuzzRunner.SplitCommandLine(cmd);
            int replayIndex = Array.IndexOf(tokens, "replay");
            Assert.True(replayIndex >= 0);

            string[] replayArgs = tokens.Skip(replayIndex + 1).ToArray();
            bool ok = Program.TryParseReplayArgs(replayArgs, out var parsed, out var error);

            Assert.True(ok, error);
            Assert.Equal(c.ArquivoVoo, parsed.InputPath);
            Assert.Equal(c.SementeCaso, parsed.Seed);
            Assert.Equal(c.Aviao, parsed.Aircraft);
            Assert.Equal(c.EscolhaMissao, parsed.MissionPick);
            Assert.Equal(c.Mutacoes, parsed.Mutations);
            Assert.Equal(c.Caos, parsed.Chaos);
            Assert.Equal(c.Estado, parsed.State);
            Assert.Equal(@"C:\pasta db\flightcareer.db", parsed.DbPath);
            Assert.Equal("Piloto Teste", parsed.Pilot);
        }

        private static bool HasKnownFindingToken(FuzzCase c) =>
            c.Caos.Contains("refinish", StringComparison.OrdinalIgnoreCase) ||
            c.Caos.Contains("teleport", StringComparison.OrdinalIgnoreCase) ||
            c.Mutacoes.Contains("groundfuel", StringComparison.OrdinalIgnoreCase);

        private static List<string> SplitTokens(string raw) =>
            string.IsNullOrWhiteSpace(raw)
                ? new List<string>()
                : raw.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

        private static void AssertNoExclusivePair(IReadOnlyList<string> tokens)
        {
            foreach (var (first, second) in FuzzProfile.ExclusivePairs)
            {
                bool hasFirst = tokens.Any(t => string.Equals(t, first, StringComparison.OrdinalIgnoreCase));
                bool hasSecond = tokens.Any(t => string.Equals(t, second, StringComparison.OrdinalIgnoreCase));
                Assert.False(hasFirst && hasSecond, $"Tokens exclusivos presentes juntos: {first} e {second}");
            }
        }

        private static List<string> ReadCsvWithoutWallSeconds(string path)
        {
            return File.ReadAllLines(path)
                .Select(line =>
                {
                    int lastSep = line.LastIndexOf(';');
                    return lastSep >= 0 ? line[..lastSep] : line;
                })
                .ToList();
        }
    }
}
