using System;
using System.Collections.Generic;
using FlightCareer.Domain.Economy;

namespace FlightCareer.Domain.Missions;

public sealed record BriefingContractInput(double RewardMoney, int XpNormal, int XpBest);

public sealed record BriefingLandingInput(int Tier, string Icao, double MtowLbs, int PaxDelivered, bool DeliversMission);

public sealed record BriefingEstimate(double Gross, double Expenses, double Net, int XpNormal, int XpBest);

/// <summary>
/// Estimativa financeira (bruto, taxas aeroportuárias por pouso e líquido) e de XP para o rodapé do briefing.
/// Combustível não entra como despesa de voo (é pago no Hangar).
/// </summary>
public static class BriefingEconomy
{
    public static BriefingEstimate Estimate(
        IEnumerable<BriefingContractInput> contracts,
        IEnumerable<BriefingLandingInput> landings,
        double costMultiplier)
    {
        double gross = 0.0;
        int xpNormal = 0;
        int xpBest = 0;

        if (contracts != null)
        {
            foreach (var c in contracts)
            {
                if (c is null) continue;
                gross += c.RewardMoney;
                xpNormal += c.XpNormal;
                xpBest += c.XpBest;
            }
        }

        double mult = Math.Max(0.0, costMultiplier);
        double expenses = 0.0;

        if (landings != null)
        {
            foreach (var l in landings)
            {
                if (l is null) continue;
                var ctx = new FeeContext(
                    l.Tier,
                    l.Icao ?? string.Empty,
                    l.MtowLbs,
                    l.PaxDelivered,
                    l.DeliversMission,
                    parkedGameHours: 0.0);

                var fees = GroundServiceCalculator.Calculate(ctx);
                foreach (var fee in fees)
                {
                    if (fee.Total <= 0) continue;
                    expenses += Math.Round(fee.Total * mult, 2);
                }
            }
        }

        expenses = Math.Round(expenses, 2);
        double net = Math.Round(gross - expenses, 2);

        return new BriefingEstimate(gross, expenses, net, xpNormal, xpBest);
    }
}
