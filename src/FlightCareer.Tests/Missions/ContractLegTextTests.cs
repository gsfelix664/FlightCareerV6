using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class ContractLegTextTests
    {
        [Fact]
        public void PartialLeg_Avancou_ComAbastecimento()
        {
            string actual = ContractLegText.PartialLeg("Triângulo VFR", 1, 2, "SBJD", false, true);

            Assert.Equal(
                "Triângulo VFR: escala 1/2 cumprida em SBJD. O contrato continua aceito; o pagamento sai no destino final.\n" +
                "Abasteça no Hangar antes de iniciar a próxima perna (com o voo parado).",
                actual);
        }

        [Fact]
        public void PartialLeg_NaoAvancou_SemReabastecer()
        {
            string actual = ContractLegText.PartialLeg("Pinga-pinga", 1, 2, "SBKP", true, false);

            Assert.Equal(
                "Pinga-pinga: pouso em SBKP fora da próxima escala (1/2 cumpridas). O contrato continua aceito.\n" +
                "Não reabasteça: este contrato proíbe abastecer entre escalas.",
                actual);
        }

        [Fact]
        public void PartialLeg_LimitaContagem()
        {
            string high = ContractLegText.PartialLeg("Triângulo VFR", 5, 2, "SBJD", false, true);
            string low = ContractLegText.PartialLeg("Triângulo VFR", -1, 2, "SBJD", false, false);

            Assert.Contains("escala 2/2 cumprida em SBJD", high);
            Assert.Contains("(0/2 cumpridas)", low);
        }
    }
}
