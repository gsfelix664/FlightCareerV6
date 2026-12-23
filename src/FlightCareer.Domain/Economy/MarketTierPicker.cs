using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Economy
{
    /// <summary>
    /// Sorteia o tier do aeroporto de um anúncio NPC pelas proporções de <c>tierShares</c>.
    /// A parte de um tier sem aeroporto adequado é redistribuída entre os demais.
    /// </summary>
    public static class MarketTierPicker
    {
        /// <summary>Devolve <c>null</c> quando nenhum tier disponível tem parte maior que zero.</summary>
        public static int? Pick(IEnumerable<int> availableTiers, MarketTierShares shares, IRandomSource random)
        {
            var options = availableTiers.Distinct().OrderBy(t => t)
                .Select(t => (Tier: t, Share: shares.For(t)))
                .Where(o => double.IsFinite(o.Share) && o.Share > 0.0)
                .ToList();
            if (options.Count == 0) return null;

            double roll = random.NextDouble() * options.Sum(o => o.Share);
            foreach (var (tier, share) in options)
            {
                roll -= share;
                if (roll < 0) return tier;
            }
            return options[^1].Tier;
        }
    }
}
