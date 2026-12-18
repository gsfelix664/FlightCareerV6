using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Application.DTOs;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Engine;
using FlightCareer.TestPilot.Scenarios.Chaos;
using FlightCareer.TestPilot.Scenarios.State;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    /// <summary>
    /// Ajustes da revisão da H-4b: falsos positivos achados no primeiro lote de 100 voos.
    /// </summary>
    public sealed class FuzzReviewFixesTests
    {
        private static ReplayResult CreateResult(string missionDest, string landedAt, bool stillAccepted)
        {
            return new ReplayResult
            {
                Started = true,
                Finished = true,
                Outcome = new FlightOutcome { Success = true, Destination = landedAt, Message = "OK" },
                Prepared = new PreparedFlight(
                    Guid.NewGuid(), Guid.NewGuid(), "PT-TST", Guid.NewGuid(), "navegacao_vfr_ida", "Teste",
                    "TSTA", landedAt, new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc), 40.0,
                    Array.Empty<string>(), MissionDestinationIcao: missionDest),
                Before = new CareerSnapshot { MissionExists = true, MissionIsAccepted = true },
                After = new CareerSnapshot { MissionExists = stillAccepted, MissionIsAccepted = stillAccepted }
            };
        }

        [Fact]
        public void Audit_MissaoFechada_LandedElsewhere_ContractFollowsAircraft()
        {
            var ok = Assert.Single(FlightAuditor.Audit(CreateResult("SDLP", "SDAM", stillAccepted: true)), c => c.Id == "missao_fechada");
            Assert.Equal(AuditStatus.Ok, ok.Status);

            var closed = Assert.Single(FlightAuditor.Audit(CreateResult("SDLP", "SDAM", stillAccepted: false)), c => c.Id == "missao_fechada");
            Assert.Equal(AuditStatus.Falha, closed.Status);
        }

        [Fact]
        public void Audit_MissaoFechada_AtDestination_MustClose()
        {
            var open = Assert.Single(FlightAuditor.Audit(CreateResult("SDLP", "SDLP", stillAccepted: true)), c => c.Id == "missao_fechada");
            Assert.Equal(AuditStatus.Falha, open.Status);
            Assert.Equal(AuditClass.Invariante, open.Class);
        }

        [Fact]
        public void Audit_Pause_WithOtherChaos_ChecksOnlyDuration()
        {
            var r = CreateResult("TSTB", "TSTB", stillAccepted: false);
            r.Outcome!.Success = false;
            r.VirtualFlightSeconds = 20 * 60;
            r.PausedSeconds = 300;
            r.After = new CareerSnapshot { Flights = new List<Flight> { new() { DurationHours = 15.0 / 60.0 } } };
            var t0 = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
            r.ActiveChaos.Add(new ResolvedChaosEvent(ChaosKind.Pause, 300, t0.AddSeconds(300), 300, "pause"));
            r.ActiveChaos.Add(new ResolvedChaosEvent(ChaosKind.SlewAir, 400, t0.AddSeconds(400), 30, "slewair"));

            var withOther = Assert.Single(FlightAuditor.Audit(r), c => c.Id == "cenario_pause");
            Assert.Equal(AuditStatus.Ok, withOther.Status);

            r.ActiveChaos.RemoveAt(1);
            var alone = Assert.Single(FlightAuditor.Audit(r), c => c.Id == "cenario_pause");
            Assert.Equal(AuditStatus.Falha, alone.Status);
        }

        [Fact]
        public void Audit_CtdRestartBlockedByOpenDefect_IsWarning()
        {
            var r = CreateResult("TSTB", "TSTB", stillAccepted: true);
            r.ActiveChaos.Add(new ResolvedChaosEvent(ChaosKind.Ctd, 300, new DateTime(2026, 12, 8, 12, 5, 0, DateTimeKind.Utc), 0, "ctd"));
            r.CtdRecovery = new CtdRecoveryInfo(
                300, false,
                new[] { "[CRÍTICO] PANE EM ABERTO: Item inoperante: Inspeção da caixa de redução. Repare na oficina do Hangar." },
                null, true, true, 0);

            var check = Assert.Single(FlightAuditor.Audit(r), c => c.Id == "cenario_ctd_reinicio");
            Assert.Equal(AuditStatus.Aviso, check.Status);
        }

        [Fact]
        public void Audit_MissaoFechada_OffFieldLanding_ContractKeptAtRecoveryAirport()
        {
            // Voo de 08/12 05h42 (C152 PR-NMS): pane do motor, pouso fora de pista a 3,4 NM de SDOI,
            // contrato mantido em SDOI. Antes desta correção dava FALHA/INV.
            var kept = CreateResult("SIVE", "SDOI", stillAccepted: true);
            kept.Outcome!.Success = false;
            kept.Outcome.IsOffFieldLanding = true;
            var ok = Assert.Single(FlightAuditor.Audit(kept), c => c.Id == "missao_fechada");
            Assert.Equal(AuditStatus.Ok, ok.Status);

            var dropped = CreateResult("SIVE", "SDOI", stillAccepted: false);
            dropped.Outcome!.Success = false;
            dropped.Outcome.IsOffFieldLanding = true;
            var lost = Assert.Single(FlightAuditor.Audit(dropped), c => c.Id == "missao_fechada");
            Assert.Equal(AuditStatus.Falha, lost.Status);

            // Transporte até o próprio destino: entrega por terra ou contrato mantido, os dois valem.
            var atDest = CreateResult("SDOI", "SDOI", stillAccepted: false);
            atDest.Outcome!.IsOffFieldLanding = true;
            Assert.Equal(AuditStatus.Ok, Assert.Single(FlightAuditor.Audit(atDest), c => c.Id == "missao_fechada").Status);
        }

        [Fact]
        public void Audit_Duracao_UsesGameTime_WhenSimRateWasAccelerated()
        {
            // Mesmo voo: 17,7 min de relógio com trechos a 16×, 56 min de jogo no logbook.
            var r = CreateResult("SDAM", "SDAM", stillAccepted: false);
            r.VirtualFlightSeconds = 17.7 * 60;
            r.SimFlightSeconds = 55.5 * 60;
            r.After = new CareerSnapshot { Flights = new List<Flight> { new() { DurationHours = 56.0 / 60.0 } } };

            var check = Assert.Single(FlightAuditor.Audit(r), c => c.Id == "duracao");
            Assert.Equal(AuditStatus.Ok, check.Status);

            r.SimFlightSeconds = 0; // resultado sem a soma do runner: volta ao relógio virtual
            Assert.Equal(AuditStatus.Falha, Assert.Single(FlightAuditor.Audit(r), c => c.Id == "duracao").Status);
        }

        [Fact]
        public async Task StateMutator_WornParts_SyncsBars_SoFlightStartDoesNotUndoIt()
        {
            using var db = await TestCareerDatabase.CreateAsync();
            var factory = new WorkDbContextFactory(db.DbPath);
            var catalog = ComponentCatalog.LoadDefault();
            var partCatalog = PartCatalog.LoadDefault();

            await using var ctx = await factory.CreateDbContextAsync();
            var aircraft = await ctx.PilotAircrafts.Include(a => a.AircraftType).FirstAsync(a => a.Id == db.AircraftId);
            var pilot = await ctx.Pilots.FirstAsync(p => p.Id == db.PilotId);
            if (!await ctx.AircraftComponents.AnyAsync(c => c.PilotAircraftId == aircraft.Id))
            {
                ctx.AircraftComponents.AddRange(LegacyComponentMigrator.CreateComponents(
                    aircraft, catalog.ResolveEngineClass(aircraft.AircraftType), catalog, new SystemRandomSource(1)));
                await ctx.SaveChangesAsync();
            }

            await StateMutator.ApplyAsync(ctx, pilot, aircraft, StateSpec.Parse("wornparts=10"), new SystemRandomSource(5), partCatalog);
            await ctx.SaveChangesAsync();

            var comps = await ctx.AircraftComponents.Where(c => c.PilotAircraftId == aircraft.Id).ToListAsync();
            var parts = await ctx.AircraftParts.Where(p => p.PilotAircraftId == aircraft.Id).ToListAsync();
            Assert.Contains(comps, c => c.Health < 99.9);

            // O que o FlightMonitor faz ao iniciar o voo não pode desfazer o estado sorteado.
            Assert.Equal(0, LegacyConditionBridge.ReconcileFromLegacy(aircraft, comps, new SystemRandomSource(1), catalog.Visibility));
            Assert.Equal(0, PartComponentBridge.ReconcilePartsFromComponents(comps, parts, partCatalog));
        }
    }
}
