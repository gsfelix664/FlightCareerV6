using System;
using System.Collections.Generic;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class ManifestScopeTests
    {
        [Fact]
        public void IsAtAircraft_MesmoIcaoCaixaDiferente_True()
        {
            var mission = new Mission { OriginICAO = "sbsj " };
            Assert.True(ManifestScope.IsAtAircraft(mission, "SBSJ"));
        }

        [Fact]
        public void IsAtAircraft_OutroIcao_False()
        {
            var mission = new Mission { OriginICAO = "SBSJ" };
            Assert.False(ManifestScope.IsAtAircraft(mission, "SBTA"));
        }

        [Fact]
        public void IsAtAircraft_LocalVazioOuNulo_True()
        {
            var mission = new Mission { OriginICAO = "SBSJ" };
            Assert.True(ManifestScope.IsAtAircraft(mission, null));
            Assert.True(ManifestScope.IsAtAircraft(mission, ""));
        }

        [Fact]
        public void Split_TrocaDeAviao_SoLevaOsDoLocal()
        {
            var a = new Mission { Id = Guid.NewGuid(), Title = "A", OriginICAO = "SBMT", DestinationICAO = "SBSJ", IsAccepted = true };
            var b = new Mission { Id = Guid.NewGuid(), Title = "B", OriginICAO = "SBSJ", DestinationICAO = "SBTA", IsAccepted = true };
            var c = new Mission { Id = Guid.NewGuid(), Title = "C", OriginICAO = "SBMT", DestinationICAO = "SBTA", IsAccepted = true };

            var split = ManifestScope.Split(new[] { a, b, c }, "SBSJ");

            Assert.Equal(1, split.OnBoard.Count);
            Assert.Same(b, split.OnBoard[0]);

            Assert.Equal(2, split.Elsewhere.Count);
            Assert.Same(a, split.Elsewhere[0]);
            Assert.Same(c, split.Elsewhere[1]);
        }

        [Fact]
        public void Split_IgnoraNaoAceitos()
        {
            var accepted = new Mission { Id = Guid.NewGuid(), Title = "Aceita", OriginICAO = "SBSJ", IsAccepted = true };
            var notAccepted = new Mission { Id = Guid.NewGuid(), Title = "Não aceita", OriginICAO = "SBSJ", IsAccepted = false };
            var notAcceptedOther = new Mission { Id = Guid.NewGuid(), Title = "Não aceita fora", OriginICAO = "SBMT", IsAccepted = false };

            var split = ManifestScope.Split(new[] { notAccepted, accepted, notAcceptedOther }, "SBSJ");

            Assert.Equal(1, split.OnBoard.Count);
            Assert.Same(accepted, split.OnBoard[0]);
            Assert.Empty(split.Elsewhere);
        }

        [Fact]
        public void Split_LocalNulo_TodosABordo()
        {
            var a = new Mission { Id = Guid.NewGuid(), Title = "A", OriginICAO = "SBMT", IsAccepted = true };
            var b = new Mission { Id = Guid.NewGuid(), Title = "B", OriginICAO = "SBSJ", IsAccepted = true };

            var split = ManifestScope.Split(new[] { a, b }, null);

            Assert.Equal(2, split.OnBoard.Count);
            Assert.Same(a, split.OnBoard[0]);
            Assert.Same(b, split.OnBoard[1]);
            Assert.Empty(split.Elsewhere);
        }

        [Fact]
        public void ElsewhereWarning_Vazio_StringVazia()
        {
            string warning = ManifestScope.ElsewhereWarning(Array.Empty<Mission>());
            Assert.Equal(string.Empty, warning);
        }

        [Fact]
        public void ElsewhereWarning_Um_Singular()
        {
            var m = new Mission { Title = "Carga X", OriginICAO = "SBMT" };
            string warning = ManifestScope.ElsewhereWarning(new[] { m });
            Assert.Equal("1 contrato aceito está em outro aeródromo e não vai neste voo: Carga X (SBMT).", warning);
        }

        [Fact]
        public void ElsewhereWarning_Cinco_ListaTresEMais2()
        {
            var list = new List<Mission>
            {
                new() { Title = "T1", OriginICAO = "SBMT" },
                new() { Title = "T2", OriginICAO = "SBSJ" },
                new() { Title = "T3", OriginICAO = "SBTA" },
                new() { Title = "T4", OriginICAO = "SBRJ" },
                new() { Title = "T5", OriginICAO = "SBSP" }
            };

            string warning = ManifestScope.ElsewhereWarning(list);
            Assert.Equal("5 contratos aceitos estão em outros aeródromos e não vão neste voo: T1 (SBMT); T2 (SBSJ); T3 (SBTA) e mais 2.", warning);
        }
    }
}
