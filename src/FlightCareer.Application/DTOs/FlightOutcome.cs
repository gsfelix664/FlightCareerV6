namespace FlightCareer.Application.DTOs
{
    public class FlightOutcome
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string Origin { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public double DistanceNM { get; set; }
        public int FlightTimeMinutes { get; set; }
        public double FuelUsed { get; set; }
        public double Revenue { get; set; }
        public double FuelCost { get; set; }
        public double LandingFee { get; set; }
        public double RecoveryFee { get; set; }
        public bool IsOffFieldLanding { get; set; }
        public double NetProfit => Revenue - FuelCost - LandingFee - RecoveryFee;
        public int XP { get; set; }
        public int CompletedMissions { get; set; }
        public int RemainingMissions { get; set; }
        public System.Collections.Generic.IReadOnlyList<string>? XpBreakdownLines { get; set; }
        /// <summary>Contratos que pousaram no destino sem cumprir a exigência ("título: motivo").</summary>
        public System.Collections.Generic.IReadOnlyList<string> IncompleteReasons { get; set; } = System.Array.Empty<string>();
        /// <summary>Mensagens de progresso em pernas intermediárias de contratos com escalas.</summary>
        public System.Collections.Generic.List<string> PartialLegMessages { get; set; } = new();
    }
}
