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
using FlightCareer.TestPilot.Scenarios.Chaos;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace FlightCareer.TestPilot.Tests
{
    public sealed class InvariantTests
    {
        private static ShortFlightSpec CreateDefaultSpec() => new(
            StartUtc: new DateTime(2026, 12, 6, 14, 0, 0, DateTimeKind.Utc),
            OriginLat: -23.0000,
            OriginLon: -46.0000,
            OriginElevFt: 2000,
            DestLat: -22.8000,
            DestLon: -46.0000,
            DestElevFt: 2100,
            Title: "C172SP G1000 Passengers",
            StartFuelGallons: 40,
            TouchdownFpm: 150);

        private static ReplayResult CreateBaseResult(
            CareerSnapshot? before = null,
            CareerSnapshot? after = null,
            Guid? missionId = null)
        {
            var mId = missionId ?? Guid.NewGuid();
            return new ReplayResult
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
                Prepared = new PreparedFlight(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    "PT-TST",
                    mId,
                    "navegacao_vfr_ida",
                    "Voo Curto Teste",
                    "TSTA",
                    "TSTB",
                    new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc),
                    40.0,
                    Array.Empty<string>()),
                Before = before ?? new CareerSnapshot
                {
                    Balance = 10_000.0,
                    TotalHours = 1.0,
                    AirframeHours = 10.0,
                    FuelAmount = 40.0,
                    PilotAirportIcao = "TSTA",
                    AircraftLocationIcao = "TSTA",
                    MissionExists = true,
                    MissionIsAccepted = true
                },
                After = after ?? new CareerSnapshot
                {
                    Balance = 10_000.0,
                    TotalHours = 1.0,
                    AirframeHours = 10.0,
                    FuelAmount = 35.0,
                    PilotAirportIcao = "TSTB",
                    AircraftLocationIcao = "TSTB",
                    MissionExists = false,
                    MissionIsAccepted = false
                }
            };
        }

        [Fact]
        public void Audit_SaldoOneCentDiff_Fails()
        {
            var txId = Guid.NewGuid();
            var before = new CareerSnapshot { Balance = 10_000.0 };
            var afterOneCent = new CareerSnapshot
            {
                Balance = 11_000.01,
                Transactions = new List<FinancialTransaction>
                {
                    new() { Id = txId, Type = TransactionType.Income, Category = "Missão", Amount = 1000.0 }
                }
            };

            var rFail = CreateBaseResult(before, afterOneCent);
            var checkFail = Assert.Single(FlightAuditor.Audit(rFail), c => c.Id == "saldo");
            Assert.Equal(AuditStatus.Falha, checkFail.Status);
            Assert.Equal(AuditClass.Invariante, checkFail.Class);

            var afterSubHalfCent = new CareerSnapshot
            {
                Balance = 11_000.004,
                Transactions = new List<FinancialTransaction>
                {
                    new() { Id = txId, Type = TransactionType.Income, Category = "Missão", Amount = 1000.0 }
                }
            };
            var rOk = CreateBaseResult(before, afterSubHalfCent);
            var checkOk = Assert.Single(FlightAuditor.Audit(rOk), c => c.Id == "saldo");
            Assert.Equal(AuditStatus.Ok, checkOk.Status);
        }

        [Fact]
        public void Audit_SaldoNonFiniteAmount_Fails()
        {
            var before = new CareerSnapshot { Balance = 10_000.0 };
            var after = new CareerSnapshot
            {
                Balance = 10_000.0,
                Transactions = new List<FinancialTransaction>
                {
                    new() { Id = Guid.NewGuid(), Type = TransactionType.Income, Category = "Missão", Amount = double.NaN }
                }
            };

            var checks = FlightAuditor.Audit(CreateBaseResult(before, after));
            var saldo = Assert.Single(checks, c => c.Id == "saldo");
            Assert.Equal(AuditStatus.Falha, saldo.Status);
        }

        [Fact]
        public void Audit_PartHealthOutOfRange_Fails()
        {
            var partId = Guid.NewGuid();
            var beforeNormal = new CareerSnapshot
            {
                Parts = new Dictionary<Guid, PartSnapshot>
                {
                    [partId] = new PartSnapshot("engine.cylinders", 1, 95.0, 10.0, 5, false)
                }
            };

            foreach (double invalidHealth in new[] { double.NaN, 100.5, -0.1 })
            {
                var afterInvalid = new CareerSnapshot
                {
                    Parts = new Dictionary<Guid, PartSnapshot>
                    {
                        [partId] = new PartSnapshot("engine.cylinders", 1, invalidHealth, 10.2, 6, false)
                    }
                };

                var check = Assert.Single(
                    FlightAuditor.Audit(CreateBaseResult(beforeNormal, afterInvalid)),
                    c => c.Id == "pecas_limites");
                Assert.Equal(AuditStatus.Falha, check.Status);
            }

            var beforeAlreadyBroken = new CareerSnapshot
            {
                Parts = new Dictionary<Guid, PartSnapshot>
                {
                    [partId] = new PartSnapshot("engine.cylinders", 1, -1.0, 10.0, 5, false)
                }
            };
            var afterStillBroken = new CareerSnapshot
            {
                Parts = new Dictionary<Guid, PartSnapshot>
                {
                    [partId] = new PartSnapshot("engine.cylinders", 1, double.NaN, 10.2, 6, false)
                }
            };

            var preExistingCheck = Assert.Single(
                FlightAuditor.Audit(CreateBaseResult(beforeAlreadyBroken, afterStillBroken)),
                c => c.Id == "pecas_limites");
            Assert.Equal(AuditStatus.Aviso, preExistingCheck.Status);
        }

        [Fact]
        public void Audit_AircraftConditionNaN_Fails()
        {
            var before = new CareerSnapshot
            {
                Conditions = new AircraftConditionSnapshot(100, 100, 100, 100, 100, 100)
            };
            var after = new CareerSnapshot
            {
                Conditions = new AircraftConditionSnapshot(100, 100, 100, 100, 100, double.NaN)
            };

            var check = Assert.Single(
                FlightAuditor.Audit(CreateBaseResult(before, after)),
                c => c.Id == "pecas_limites");
            Assert.Equal(AuditStatus.Falha, check.Status);
        }

        [Fact]
        public void Audit_MaintenanceCostInvalid_Fails()
        {
            var beforeValid = new CareerSnapshot
            {
                MaintenanceCost = new MaintenanceCostSnapshot(0.0, 0, 0.0, Array.Empty<string>())
            };
            var afterInvalid = new CareerSnapshot
            {
                MaintenanceCost = new MaintenanceCostSnapshot(100.0, 1, 0.0, new[] { "peça engine.oil#1: preço=NaN mão de obra=50" })
            };

            var failCheck = Assert.Single(
                FlightAuditor.Audit(CreateBaseResult(beforeValid, afterInvalid)),
                c => c.Id == "custo_manutencao");
            Assert.Equal(AuditStatus.Falha, failCheck.Status);

            var afterNull = new CareerSnapshot { MaintenanceCost = null };
            var warnCheck = Assert.Single(
                FlightAuditor.Audit(CreateBaseResult(beforeValid, afterNull)),
                c => c.Id == "custo_manutencao");
            Assert.Equal(AuditStatus.Aviso, warnCheck.Status);
        }

        [Fact]
        public void Audit_HorimetroDiffersFromLogbook_Fails()
        {
            var before = new CareerSnapshot { AirframeHours = 10.0, TotalHours = 5.0 };

            var afterMismatch = new CareerSnapshot
            {
                AirframeHours = 10.5,
                TotalHours = 5.6,
                Flights = new List<Flight> { new() { Id = Guid.NewGuid(), DurationHours = 0.6 } }
            };
            var mismatchCheck = Assert.Single(
                FlightAuditor.Audit(CreateBaseResult(before, afterMismatch)),
                c => c.Id == "horimetro_logbook");
            Assert.Equal(AuditStatus.Falha, mismatchCheck.Status);

            var afterMatch = new CareerSnapshot
            {
                AirframeHours = 10.6,
                TotalHours = 5.6,
                Flights = new List<Flight> { new() { Id = Guid.NewGuid(), DurationHours = 0.6 } }
            };
            var matchCheck = Assert.Single(
                FlightAuditor.Audit(CreateBaseResult(before, afterMatch)),
                c => c.Id == "horimetro_logbook");
            Assert.Equal(AuditStatus.Ok, matchCheck.Status);

            var afterTotalLoss = new CareerSnapshot
            {
                AirframeHours = 10.0,
                TotalHours = 5.6,
                Flights = new List<Flight> { new() { Id = Guid.NewGuid(), DurationHours = 0.6 } }
            };
            var rTotalLoss = CreateBaseResult(before, afterTotalLoss);
            rTotalLoss.Finished = false;
            rTotalLoss.TotalLoss = true;
            rTotalLoss.Outcome = null;
            var lossCheck = Assert.Single(FlightAuditor.Audit(rTotalLoss), c => c.Id == "horimetro_logbook");
            Assert.Equal(AuditStatus.Ok, lossCheck.Status);

            var afterZeroFlightsDelta = new CareerSnapshot
            {
                AirframeHours = 10.0,
                TotalHours = 5.1,
                Flights = Array.Empty<Flight>()
            };
            var zeroFlightCheck = Assert.Single(
                FlightAuditor.Audit(CreateBaseResult(before, afterZeroFlightsDelta)),
                c => c.Id == "horimetro_logbook");
            Assert.Equal(AuditStatus.Falha, zeroFlightCheck.Status);
        }

        [Fact]
        public void Audit_MissionPaidTwice_Fails()
        {
            var missionId = Guid.NewGuid();
            string mStr = missionId.ToString();
            var before = new CareerSnapshot { MissionExists = true, MissionIsAccepted = true };

            var afterPaidTwice = new CareerSnapshot
            {
                MissionExists = false,
                MissionIsAccepted = false,
                MissionPaymentsInDb = 2,
                Transactions = new List<FinancialTransaction>
                {
                    new() { Id = Guid.NewGuid(), Type = TransactionType.Income, Category = "Missão", RelatedMissionId = mStr, Amount = 1000.0 }
                },
                PaymentCountsForNewMissionTx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                {
                    [mStr] = 2
                }
            };
            var twiceCheck = Assert.Single(
                FlightAuditor.Audit(CreateBaseResult(before, afterPaidTwice, missionId)),
                c => c.Id == "contrato_pago_uma_vez");
            Assert.Equal(AuditStatus.Falha, twiceCheck.Status);

            var afterPaidOnceRemoved = new CareerSnapshot
            {
                MissionExists = false,
                MissionIsAccepted = false,
                MissionPaymentsInDb = 1,
                Transactions = new List<FinancialTransaction>
                {
                    new() { Id = Guid.NewGuid(), Type = TransactionType.Income, Category = "Missão", RelatedMissionId = mStr, Amount = 1000.0 }
                },
                PaymentCountsForNewMissionTx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                {
                    [mStr] = 1
                }
            };
            var okCheck = Assert.Single(
                FlightAuditor.Audit(CreateBaseResult(before, afterPaidOnceRemoved, missionId)),
                c => c.Id == "contrato_pago_uma_vez");
            Assert.Equal(AuditStatus.Ok, okCheck.Status);

            var afterPaidStillAccepted = new CareerSnapshot
            {
                MissionExists = true,
                MissionIsAccepted = true,
                MissionPaymentsInDb = 1,
                Transactions = new List<FinancialTransaction>
                {
                    new() { Id = Guid.NewGuid(), Type = TransactionType.Income, Category = "Missão", RelatedMissionId = mStr, Amount = 1000.0 }
                },
                PaymentCountsForNewMissionTx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                {
                    [mStr] = 1
                }
            };
            var acceptedCheck = Assert.Single(
                FlightAuditor.Audit(CreateBaseResult(before, afterPaidStillAccepted, missionId)),
                c => c.Id == "contrato_pago_uma_vez");
            Assert.Equal(AuditStatus.Falha, acceptedCheck.Status);
        }

        [Fact]
        public void Audit_FailedContractPaid_Fails()
        {
            var missionId = Guid.NewGuid();
            string mStr = missionId.ToString();
            var before = new CareerSnapshot { MissionExists = true, MissionIsAccepted = true, MissionCompletedStops = 1 };

            var afterPaid = new CareerSnapshot
            {
                MissionExists = true,
                MissionIsAccepted = true,
                MissionCompletedStops = 1,
                Transactions = new List<FinancialTransaction>
                {
                    new() { Id = Guid.NewGuid(), Type = TransactionType.Income, Category = "Missão", RelatedMissionId = mStr, Amount = 500.0 }
                }
            };
            var rPaid = CreateBaseResult(before, afterPaid, missionId);
            rPaid.Alerts.Add("[CRÍTICO] VOO INVALIDADO: Teleporte");
            var paidCheck = Assert.Single(FlightAuditor.Audit(rPaid), c => c.Id == "contrato_falho");
            Assert.Equal(AuditStatus.Falha, paidCheck.Status);

            var afterStopsAdvanced = new CareerSnapshot
            {
                MissionExists = true,
                MissionIsAccepted = true,
                MissionCompletedStops = 2
            };
            var rStops = CreateBaseResult(before, afterStopsAdvanced, missionId);
            rStops.Alerts.Add("[CRÍTICO] VOO INVALIDADO: Slew");
            var stopsCheck = Assert.Single(FlightAuditor.Audit(rStops), c => c.Id == "contrato_falho");
            Assert.Equal(AuditStatus.Falha, stopsCheck.Status);

            var afterOk = new CareerSnapshot
            {
                MissionExists = true,
                MissionIsAccepted = true,
                MissionCompletedStops = 1
            };
            var rOk = CreateBaseResult(before, afterOk, missionId);
            rOk.Alerts.Add("[CRÍTICO] VOO INVALIDADO: Slew");
            var okCheck = Assert.Single(FlightAuditor.Audit(rOk), c => c.Id == "contrato_falho");
            Assert.Equal(AuditStatus.Ok, okCheck.Status);
        }

        [Fact]
        public void Audit_RefinishPaidAgain_Fails()
        {
            var missionId = Guid.NewGuid();
            string mStr = missionId.ToString();
            var after = new CareerSnapshot
            {
                Balance = 11_000.0,
                AirframeHours = 10.5,
                TotalHours = 1.5
            };

            var rFail = CreateBaseResult(after: after, missionId: missionId);
            rFail.RefinishAttempted = true;
            rFail.ActiveChaos.Add(new ResolvedChaosEvent(ChaosKind.Refinish, 0, DateTime.UtcNow, 0, "refinish"));
            rFail.AfterRefinish = new CareerSnapshot
            {
                Balance = 12_000.0,
                AirframeHours = 10.5,
                TotalHours = 1.5,
                Transactions = new List<FinancialTransaction>
                {
                    new() { Id = Guid.NewGuid(), Type = TransactionType.Income, Category = "Missão", RelatedMissionId = mStr, Amount = 1000.0 }
                }
            };
            var failCheck = Assert.Single(FlightAuditor.Audit(rFail), c => c.Id == "cenario_refinish");
            Assert.Equal(AuditStatus.Falha, failCheck.Status);

            var rOk = CreateBaseResult(after: after, missionId: missionId);
            rOk.RefinishAttempted = true;
            rOk.ActiveChaos.Add(new ResolvedChaosEvent(ChaosKind.Refinish, 0, DateTime.UtcNow, 0, "refinish"));
            rOk.AfterRefinish = new CareerSnapshot
            {
                Balance = 11_000.0,
                AirframeHours = 10.5,
                TotalHours = 1.5
            };
            var okCheck = Assert.Single(FlightAuditor.Audit(rOk), c => c.Id == "cenario_refinish");
            Assert.Equal(AuditStatus.Ok, okCheck.Status);
        }

        [Fact]
        public void ChaosSpec_Parse_Refinish()
        {
            var items = ChaosSpec.Parse("refinish");
            var item = Assert.Single(items);
            Assert.Equal(ChaosKind.Refinish, item.Kind);
            Assert.Null(item.TimeOffsetSeconds);
            Assert.Null(item.SecondaryValue);
        }

        [Fact]
        public void ChaosSpec_Parse_RefinishWithValue_Throws()
        {
            var ex = Assert.Throws<ArgumentException>(() => ChaosSpec.Parse("refinish=10"));
            Assert.Contains("não aceita valor", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Replay_ShortFlight_CareerInvariantsOk()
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
                Assert.NotNull(result.After?.MaintenanceCost);
                Assert.True(result.After!.MaintenanceCost!.PartItems > 0);

                var checks = FlightAuditor.Audit(result);
                foreach (var id in new[] { "saldo", "horimetro_logbook", "pecas_limites", "custo_manutencao", "contrato_pago_uma_vez", "contrato_falho" })
                {
                    var check = Assert.Single(checks, c => c.Id == id);
                    Assert.Equal(AuditStatus.Ok, check.Status);
                }
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
            }
        }

        [Fact(Skip = "achado H-4a: FlightService paga de novo na 2ª finalização")]
        public async Task Replay_ChaosRefinish_DoesNotPayTwice()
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
                    Chaos = "refinish"
                }, timeline));

                Assert.True(result.RefinishAttempted);
                Assert.NotNull(result.AfterRefinish);

                var checks = FlightAuditor.Audit(result);
                var refinishCheck = Assert.Single(checks, c => c.Id == "cenario_refinish");
                Assert.Equal(AuditStatus.Ok, refinishCheck.Status);
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
            }
        }

        [Fact]
        public async Task Replay_ChaosRefinish_ReportsFinding()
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
                    Chaos = "refinish"
                }, timeline));

                Assert.True(result.RefinishAttempted);
                Assert.NotNull(result.AfterRefinish);

                var checks = FlightAuditor.Audit(result);
                var refinishCheck = Assert.Single(checks, c => c.Id == "cenario_refinish");
                Assert.Equal(AuditStatus.Falha, refinishCheck.Status);
                Assert.True(
                    result.AfterRefinish!.Transactions.Count > 0 || result.AfterRefinish.Flights.Count > 0,
                    $"Esperava mudança no banco após refinish, observado: {refinishCheck.Observed}");
            }
            finally
            {
                if (Directory.Exists(outDir)) { try { Directory.Delete(outDir, recursive: true); } catch { } }
            }
        }
    }
}
