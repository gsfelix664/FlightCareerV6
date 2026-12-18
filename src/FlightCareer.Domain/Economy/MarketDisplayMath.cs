namespace FlightCareer.Domain.Economy
{
    /// <summary>
    /// Cálculos puros de exibição para a tela do mercado de aeronaves.
    /// </summary>
    public static class MarketDisplayMath
    {
        /// <summary>
        /// Converte a condição percentual (0–100) em um nível discreto de 1 a 4 barras,
        /// alinhado às faixas de <c>MarketConditionHelper.ConditionColor</c>.
        /// </summary>
        public static int ConditionLevel(double condition)
        {
            if (condition < 20.0) return 1;
            if (condition < 40.0) return 2;
            if (condition < 80.0) return 3;
            return 4;
        }

        /// <summary>
        /// Margem relativa entre o valor justo Bluebook e o preço pedido:
        /// positiva quando o anúncio está abaixo do Bluebook, negativa quando acima.
        /// </summary>
        public static double MarginVsBluebook(double bluebook, double price)
        {
            if (bluebook <= 0.0) return 0.0;
            return (bluebook - price) / bluebook;
        }
    }
}
