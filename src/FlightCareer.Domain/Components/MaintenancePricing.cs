using System;

namespace FlightCareer.Domain.Components
{
    /// <summary>
    /// Valores regulamentares e custos base de serviços periódicos de manutenção (Fase 3 e ECON-SIM).
    /// Centraliza os preços de inspeções e overhaul com lógica pura compartilhada entre UI, simuladores e testes.
    /// </summary>
    public static class MaintenancePricing
    {
        public const double Cost50hInspection = 212.50;
        public const double Cost100hInspection = 625.0;
        public const double Cost500hInspection = 362.50;
        public const double MinOverhaulCost = 6250.0;
        public const double OverhaulRate = 0.05;
        /// <summary>Fator fixo de compressão temporal da carreira: o tempo da vida real é 4× o do jogo (PARADA-REAL).</summary>
        public const double CompressionFactor = 4.0;
        /// <summary>Converte horas de voo do jogo no prazo equivalente da vida real (× 4).</summary>
        public static double RealHours(double gameHours) => gameHours * CompressionFactor;
        /// <summary>Converte ciclos do jogo nos ciclos equivalentes da vida real (× 4).</summary>
        public static double RealCycles(double gameCycles) => gameCycles * CompressionFactor;

        /// <summary>Intervalos e TBO comprimidos ÷ 4 (decisão do usuário 2026-11-17/19).</summary>
        public const double OilChangeIntervalHours = 12.0;
        public const double AnnualInspectionIntervalHours = 25.0;
        public const double IgnitionRevisionIntervalHours = 125.0;
        public const double PistonTboHours = 500.0;
        public const double TurbineTboHours = 900.0;

        /// <summary>TBO do motor pela classe (pistão 500 h; turboélice e jato 900 h).</summary>
        public static double TboHoursFor(EngineClass engineClass) => engineClass == EngineClass.Piston ? PistonTboHours : TurbineTboHours;

        public const double CostToggleConfiguration = 1200.0;

        /// <summary>Preço de referência do fator do avião: até US$ 150 mil o fator é 1.</summary>
        public const double AircraftValueReferencePrice = 150000.0;
        public const double MaxAircraftValueFactor = 25.0;
        /// <summary>Inspeção de ocorrência (pouso duro, sobrecarga...) = 40% da anual: olha só uma parte do avião.</summary>
        public const double EventInspectionShareOfAnnual = 0.40;

        /// <summary>Fator pelo valor do avião (preço ÷ 150 mil, entre 1 e 25): inspeção de jato custa mais que a de um C152.</summary>
        public static double AircraftValueFactor(double purchasePrice)
            => Math.Clamp(purchasePrice / AircraftValueReferencePrice, 1.0, MaxAircraftValueFactor);

        /// <summary>Teto do fator das inspeções (anual e ocorrência).</summary>
        public const double MaxInspectionValueFactor = 5.0;

        /// <summary>
        /// Fator das inspeções: raiz de (preço ÷ 150 mil), entre 1 e 5. Mais suave que o fator das panes porque a anual
        /// se repete a cada 25 h: linear até 25× quebrava as carreiras com jato no simulador (career-stab, 2026-12-05).
        /// </summary>
        public static double InspectionValueFactor(double purchasePrice)
            => Math.Clamp(Math.Sqrt(Math.Max(0.0, purchasePrice) / AircraftValueReferencePrice), 1.0, MaxInspectionValueFactor);

        /// <summary>Inspeção anual (25 h) do avião, antes da dificuldade: US$ 625 × fator das inspeções.</summary>
        public static double AnnualInspectionCost(double purchasePrice)
            => Math.Round(Cost100hInspection * InspectionValueFactor(purchasePrice), 2);

        /// <summary>Uma inspeção de ocorrência, antes da dificuldade: 40% da anual do mesmo avião.</summary>
        public static double EventInspectionCost(double purchasePrice)
            => Math.Round(AnnualInspectionCost(purchasePrice) * EventInspectionShareOfAnnual, 2);

        /// <summary>
        /// Várias inspeções de ocorrência feitas no mesmo serviço: o avião é aberto uma vez só,
        /// então a soma nunca passa do preço da anual (que cobre tudo).
        /// </summary>
        public static double EventInspectionBatchCost(int count, double purchasePrice)
            => count <= 0 ? 0.0 : Math.Min(Math.Round(count * EventInspectionCost(purchasePrice), 2), AnnualInspectionCost(purchasePrice));

        /// <summary>A partir de quantas inspeções pendentes vale sugerir a anual (soma ≥ 75% da anual).</summary>
        public static bool ShouldSuggestAnnual(int pendingInspections)
            => pendingInspections * EventInspectionShareOfAnnual >= 0.75;

        /// <summary>
        /// Calcula o custo da retífica geral (overhaul de TBO do motor):
        /// 5% do preço de compra da aeronave, com piso mínimo de $6.250 (compressão ÷ 4, CALIBRA-F4).
        /// </summary>
        public static double CalculateOverhaulCost(double purchasePrice)
        {
            return Math.Max(MinOverhaulCost, Math.Round(purchasePrice * OverhaulRate, 2));
        }
    }
}
