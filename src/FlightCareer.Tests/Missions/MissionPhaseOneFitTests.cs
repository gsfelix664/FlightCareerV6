using System.Linq;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    /// <summary>
    /// Fase 1 (escola, C152 com 1 passageiro): o panorâmico precisa de um perfil só com 1 pax e o
    /// traslado de posicionamento acima de 150 NM fica para fases seguintes (2026-12-01).
    /// </summary>
    public class MissionPhaseOneFitTests
    {
        [Fact]
        public void Panoramico_TemPerfilDeUmPassageiroNaFase1()
        {
            var def = MissionCatalog.Shared.Get("panoramico")!;
            Assert.Equal(1, def.Phase);
            Assert.Contains(def.Profiles, p => p.Pax.Length == 2 && p.Pax[0] == 1 && p.Pax[1] == 1 && (p.Phase ?? 1) == 1);
            Assert.All(def.Profiles.Where(p => p.Pax.Length == 2 && p.Pax[1] > 3), p => Assert.True(p.Phase >= 3));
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
