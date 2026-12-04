using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    /// <summary>
    /// Fase 1 (escola, sem passageiro pago): o panorâmico exige fase 2 (mantendo o perfil de 1 pax
    /// e fase 3+ para 4-12 pax) e o traslado de posicionamento acima de 150 NM fica para fases seguintes (2026-12-04).
    /// </summary>
    public class MissionPhaseOneFitTests
    {
        [Fact]
        public void Panoramico_TemPerfilDeUmPassageiro_Fase2()
        {
            var def = MissionCatalog.Shared.Get("panoramico")!;
            Assert.Equal(2, def.Phase);
            Assert.Contains(def.Profiles, p => p.Pax.Length == 2 && p.Pax[0] == 1 && p.Pax[1] == 1 && (p.Phase ?? def.Phase) == 2);
            Assert.All(def.Profiles.Where(p => p.Pax.Length == 2 && p.Pax[1] > 3), p => Assert.True(p.Phase >= 3));
        }

        [Fact]
        public void Fase1_SemContratoComPassageiroPago()
        {
            var geralPermitidos = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "ferry_posicionamento",
                "translado_manutencao"
            };

            var fase1Habilitadas = MissionCatalog.Shared.Missions.Values
                .Where(m => m.Enabled && m.Phase == 1)
                .ToList();

            Assert.NotEmpty(fase1Habilitadas);
            Assert.All(fase1Habilitadas, m =>
            {
                bool permitido = m.Board == MissionBoardKind.Instrucao
                    || (m.Board == MissionBoardKind.Geral && geralPermitidos.Contains(m.Id));
                Assert.True(permitido, $"Missão '{m.Id}' (Board={m.Board}) não deveria estar habilitada na fase 1.");
            });
        }

        [Fact]
        public void TransladoPosicionamento_AcimaDe150Nm_NaoEFase1()
        {
            var def = MissionCatalog.Shared.Get("ferry_posicionamento")!;
            Assert.All(def.Profiles.Where(p => p.RangeNm.Length == 2 && p.RangeNm[1] > 150),
                p => Assert.True(p.Phase >= 2, $"perfil {p.RangeNm[0]}-{p.RangeNm[1]} NM deveria exigir fase 2+"));
            Assert.Contains(def.Profiles, p => p.RangeNm[1] <= 150 && p.Phase is null);
        }
    }
}
