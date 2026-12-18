using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.TestPilot.Scenarios.State
{
    /// <summary>
    /// Aplica mutações de estado inicial da carreira na cópia do banco antes do snapshot inicial (<c>Before</c>).
    /// </summary>
    public static class StateMutator
    {
        private static readonly double[] DefaultBalances = { 0.0, 0.01, 123.456, -5000.0, 1_000_000_000.0 };

        public static async Task<IReadOnlyList<string>> ApplyAsync(
            AppDbContext ctx,
            Pilot pilot,
            PilotAircraft aircraft,
            IReadOnlyList<StateMutationItem> items,
            IRandomSource rng,
            PartCatalog? partCatalog = null)
        {
            ArgumentNullException.ThrowIfNull(ctx);
            ArgumentNullException.ThrowIfNull(pilot);
            ArgumentNullException.ThrowIfNull(aircraft);
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(rng);

            if (items.Count == 0)
            {
                return Array.Empty<string>();
            }

            var logs = new List<string>(items.Count);

            foreach (var item in items)
            {
                switch (item.Kind)
                {
                    case StateMutationKind.WornParts:
                    {
                        var parts = await ctx.AircraftParts
                            .Where(p => p.PilotAircraftId == aircraft.Id)
                            .OrderBy(p => p.PartId)
                            .ThenBy(p => p.EngineIndex)
                            .ToListAsync();

                        int desired = item.Value.HasValue
                            ? (int)Math.Round(item.Value.Value)
                            : 1 + Math.Min(4, (int)(rng.NextDouble() * 5.0));
                        int count = Math.Min(desired, parts.Count);

                        var picked = new List<AircraftPart>(count);
                        for (int i = 0; i < count; i++)
                        {
                            int swapIdx = i + Math.Min(parts.Count - i - 1, (int)(rng.NextDouble() * (parts.Count - i)));
                            (parts[i], parts[swapIdx]) = (parts[swapIdx], parts[i]);
                            var part = parts[i];
                            part.Health = rng.NextDouble() < 0.25
                                ? 0.0
                                : Math.Round(rng.NextDouble() * 5.0, 2);
                            picked.Add(part);
                        }

                        string summary = string.Join(", ", picked.Select(p =>
                            string.Create(CultureInfo.InvariantCulture, $"{p.PartId}#{p.EngineIndex}={p.Health:F2}%")));
                        logs.Add($"estado: wornparts={count} ({summary})");
                        await SyncBarsAsync(ctx, aircraft, partCatalog);
                        break;
                    }
                    case StateMutationKind.FullParts:
                    {
                        var parts = await ctx.AircraftParts
                            .Where(p => p.PilotAircraftId == aircraft.Id)
                            .OrderBy(p => p.PartId)
                            .ThenBy(p => p.EngineIndex)
                            .ToListAsync();

                        foreach (var part in parts)
                        {
                            part.Health = 100.0;
                            part.HoursSinceReplacement = 0.0;
                            part.CyclesSinceReplacement = 0;
                        }

                        logs.Add($"estado: fullparts ({parts.Count} peças restauradas a 100%)");
                        await SyncBarsAsync(ctx, aircraft, partCatalog);
                        break;
                    }
                    case StateMutationKind.Balance:
                    {
                        double val = item.Value ?? DefaultBalances[Math.Min(DefaultBalances.Length - 1, (int)(rng.NextDouble() * DefaultBalances.Length))];
                        pilot.Balance = val;
                        logs.Add(string.Create(CultureInfo.InvariantCulture, $"estado: balance={val:G}"));
                        break;
                    }
                    case StateMutationKind.InspDue:
                    {
                        aircraft.HoursUntilNext50hInspection = 0.05;
                        aircraft.HoursUntilNext100hInspection = 0.05;
                        logs.Add("estado: inspdue (50h=0.05h, 100h=0.05h)");
                        break;
                    }
                    case StateMutationKind.Tbo:
                    {
                        aircraft.EngineTboRemainingHours = 0.1;
                        logs.Add("estado: tbo (TBO=0.1h)");
                        break;
                    }
                }
            }

            return logs;
        }

        /// <summary>
        /// Leva o estado das peças às barras de componente e às colunas antigas, como o app faz depois de mexer
        /// em peças. Sem isso, a reconciliação do início do voo (<c>FlightMonitor</c>) desfaz o estado sorteado.
        /// </summary>
        private static async Task SyncBarsAsync(AppDbContext ctx, PilotAircraft aircraft, PartCatalog? partCatalog)
        {
            if (partCatalog == null) return;
            var parts = await ctx.AircraftParts.Where(p => p.PilotAircraftId == aircraft.Id).ToListAsync();
            var components = await ctx.AircraftComponents.Where(c => c.PilotAircraftId == aircraft.Id).ToListAsync();
            if (parts.Count == 0 || components.Count == 0) return;
            PartComponentBridge.SyncComponentsFromParts(aircraft, components, parts, partCatalog);
            LegacyConditionBridge.WriteToLegacy(aircraft, components);
        }
    }
}
