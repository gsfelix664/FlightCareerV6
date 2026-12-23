using System;

namespace FlightCareer.Domain.Entities
{
    public class MarketState
    {
        public int Id { get; set; } = 1;
        public DateTime? LastTickUtc { get; set; }
        public int RulesVersion { get; set; }
    }
}
