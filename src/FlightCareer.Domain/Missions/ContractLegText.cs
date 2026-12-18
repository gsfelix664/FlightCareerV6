using System;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Mensagens de orientação ao piloto após pouso em perna intermediária de contrato com escalas.
    /// </summary>
    public static class ContractLegText
    {
        public static string PartialLeg(string title, int completedStops, int totalStops, string landedIcao, bool requireNoRefuel, bool advanced)
        {
            int total = Math.Max(0, totalStops);
            int done = Math.Clamp(completedStops, 0, total);
            string line1 = advanced
                ? $"{title}: escala {done}/{total} cumprida em {landedIcao}. O contrato continua aceito; o pagamento sai no destino final."
                : $"{title}: pouso em {landedIcao} fora da próxima escala ({done}/{total} cumpridas). O contrato continua aceito.";
            string line2 = requireNoRefuel
                ? "Não reabasteça: este contrato proíbe abastecer entre escalas."
                : "Abasteça no Hangar antes de iniciar a próxima perna (com o voo parado).";
            return line1 + "\n" + line2;
        }
    }
}
