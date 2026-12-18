using FlightCareer.Domain.Utils;
using Xunit;

namespace FlightCareer.Tests.Utils
{
    public class MojibakeRepairTests
    {
        [Theory]
        [InlineData("Aeroporto da Fazenda Santa Helena do PindÃ³", "Aeroporto da Fazenda Santa Helena do Pindó")]
        [InlineData("Fazenda SÃ£o JosÃ©", "Fazenda São José")]
        [InlineData("Pista ÄŒerÃ­n-ÄŒaÄ\u008DÃ­n", "Pista Čerín-Čačín")]
        [InlineData("Aeroporto Internacional ÃƒÂ\u0081stor Piazzolla", "Aeroporto Internacional Ástor Piazzolla")]
        [InlineData("JPR â€žBarytâ€\u009D", "JPR „Baryt”")]
        public void Fix_Corrompido_Corrige(string broken, string expected)
        {
            Assert.Equal(expected, MojibakeRepair.Fix(broken));
            Assert.Equal(expected, MojibakeRepair.Fix(MojibakeRepair.Fix(broken)));
        }

        [Theory]
        [InlineData("")]
        [InlineData("Heathrow")]
        [InlineData("São Paulo")]
        [InlineData("SÃO JOSÉ")]
        [InlineData("Jūrmala")]
        [InlineData("Pozo Cañada")]
        [InlineData("Kraków – Łódź")]
        public void Fix_Correto_NaoMuda(string text) => Assert.Equal(text, MojibakeRepair.Fix(text));

        [Fact]
        public void Fix_Nulo_DevolveVazio() => Assert.Equal(string.Empty, MojibakeRepair.Fix(null));
    }
}
