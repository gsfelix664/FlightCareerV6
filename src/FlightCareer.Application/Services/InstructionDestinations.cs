using System;
using System.Globalization;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;

namespace FlightCareer.Application.Services
{
    /// <summary>
    /// Regras puras de elegibilidade de destinos/escalas para missões de instrução e cheque.
    /// </summary>
    public static class InstructionDestinations
    {
        public static bool IsInstructionDestinationEligible(
            Airport origin,
            AirportCandidate c,
            MissionDestinationRule? rule)
        {
            if (origin == null || c == null || c.Airport == null || rule == null) return false;
            if (string.Equals(c.Airport.ICAO, origin.ICAO, StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.Equals(c.Airport.Country, origin.Country, StringComparison.OrdinalIgnoreCase)) return false;
            if (rule.Tiers == null || !rule.Tiers.Contains(c.Airport.Tier)) return false;
            if (c.BestRunway == null || c.BestRunway.LengthFt < VfrOneWayDestinations.MinRunwayFt) return false;

            if (rule.MinRunwayFtByTier != null
                && rule.MinRunwayFtByTier.TryGetValue(c.Airport.Tier.ToString(CultureInfo.InvariantCulture), out int minTierRunwayFt)
                && c.BestRunway.LengthFt < minTierRunwayFt)
            {
                return false;
            }

            return true;
        }
    }
}
