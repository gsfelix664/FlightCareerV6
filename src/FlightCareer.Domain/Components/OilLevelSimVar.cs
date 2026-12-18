using System;

namespace FlightCareer.Domain.Components
{
    /// <summary>
    /// Conversão de <c>GENERAL ENG OIL LEAKED PERCENT:1</c>. O SDK descreve a SimVar como "percentual vazado", mas no
    /// MSFS 2024 ela é o óleo restante: 100 com motor são e igual a <c>ENG OIL QUANTITY × 100</c> (probes C152
    /// 2026-11-29 e C172SP 2026-11-20). O app guarda internamente o percentual vazado e converte só na fronteira.
    /// </summary>
    public static class OilLevelSimVar
    {
        /// <summary>Valor a gravar na SimVar para um percentual vazado (0 = cheio → grava 100).</summary>
        public static double ToSimValue(double leakedPercent) => 100.0 - Math.Clamp(leakedPercent, 0.0, 100.0);

        /// <summary>Percentual vazado lido da SimVar (99,8 lido = 0,2 % a menos).</summary>
        public static double LeakedFromSim(double simValue) => 100.0 - Math.Clamp(simValue, 0.0, 100.0);
    }
}
