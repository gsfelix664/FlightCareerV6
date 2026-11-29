using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Parts
{
    public sealed record HangarComponentGroup(
        ComponentKind Primary,
        IReadOnlyList<ComponentKind> Kinds,
        string? Name,
        string? ServiceName);

    /// <summary>
    /// Agrupamento visual dos cards da oficina para aeronaves com peças individuais.
    /// </summary>
    public static class HangarComponentGroups
    {
        public static IReadOnlyList<HangarComponentGroup> All { get; } = new HangarComponentGroup[]
        {
            new(
                ComponentKind.Engine,
                new[] { ComponentKind.Engine, ComponentKind.Oil },
                "Motor e lubrificação",
                "Serviço de motor e lubrificação"),
            new(
                ComponentKind.HotSection,
                new[] { ComponentKind.HotSection },
                null,
                null),
            new(
                ComponentKind.Electrical,
                new[] { ComponentKind.Electrical, ComponentKind.Ignition, ComponentKind.Instruments },
                "Elétrica, ignição e instrumentos",
                "Serviço elétrico, de ignição e instrumentos"),
            new(
                ComponentKind.LandingGear,
                new[] { ComponentKind.LandingGear, ComponentKind.Tires, ComponentKind.Brakes },
                "Trem de pouso, pneus e freios",
                "Serviço de trem, pneus e freios"),
            new(
                ComponentKind.Airframe,
                new[] { ComponentKind.Airframe },
                null,
                null)
        };

        /// <summary>Retorna o grupo da oficina ao qual um <see cref="ComponentKind"/> pertence.</summary>
        public static HangarComponentGroup ForKind(ComponentKind kind)
        {
            foreach (var group in All)
            {
                if (group.Kinds.Contains(kind))
                    return group;
            }
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "ComponentKind sem grupo definido.");
        }
    }
}
