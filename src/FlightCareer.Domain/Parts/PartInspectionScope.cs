using System;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Parts
{
    public enum HangarInspectionKind
    {
        None = 0,
        Walkaround = 1,
        OilChange = 2,
        Annual = 3,
        Ignition = 4,
        Overhaul = 5
    }

    public static class PartInspectionScope
    {
        public static HangarInspectionKind CheapestRevealingInspection(PartDefinition def, ComponentKind? kind)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));

            if (def.VisibleOnWalkaround)
                return HangarInspectionKind.Walkaround;

            if (kind is ComponentKind.Engine or ComponentKind.Oil)
                return HangarInspectionKind.OilChange;

            return HangarInspectionKind.Annual;
        }

        public static bool IsRevealedBy(PartDefinition def, ComponentKind? kind, HangarInspectionKind inspection)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));

            return inspection switch
            {
                HangarInspectionKind.Walkaround => def.VisibleOnWalkaround,
                HangarInspectionKind.OilChange => kind is ComponentKind.Engine or ComponentKind.Oil,
                HangarInspectionKind.Annual => true,
                HangarInspectionKind.Ignition => kind == ComponentKind.Ignition,
                HangarInspectionKind.Overhaul => kind is ComponentKind.Engine or ComponentKind.HotSection or ComponentKind.Oil,
                HangarInspectionKind.None => false,
                _ => false
            };
        }

        public static string RequiredInspectionLabel(HangarInspectionKind kind) => kind switch
        {
            HangarInspectionKind.Walkaround => "Requer Walkaround",
            HangarInspectionKind.OilChange => "Requer Troca de Óleo",
            HangarInspectionKind.Annual or HangarInspectionKind.Ignition or HangarInspectionKind.Overhaul => "Requer Anual",
            HangarInspectionKind.None => string.Empty,
            _ => string.Empty
        };

        public static string SourceTooltip(HangarInspectionKind kind) => kind switch
        {
            HangarInspectionKind.Walkaround => "Verificável no Walkaround",
            HangarInspectionKind.OilChange => "Verificada na Troca de óleo",
            HangarInspectionKind.Annual or HangarInspectionKind.Ignition or HangarInspectionKind.Overhaul => "Verificada na Inspeção anual",
            HangarInspectionKind.None => string.Empty,
            _ => string.Empty
        };

        public static string ServiceName(HangarInspectionKind kind) => kind switch
        {
            HangarInspectionKind.Walkaround => "Walkaround",
            HangarInspectionKind.OilChange => "Troca de óleo",
            HangarInspectionKind.Annual => "Inspeção anual",
            HangarInspectionKind.Ignition => "Revisão da ignição",
            HangarInspectionKind.Overhaul => "Retífica do motor",
            HangarInspectionKind.None => string.Empty,
            _ => string.Empty
        };

        public static string ServiceReach(HangarInspectionKind kind) => kind switch
        {
            HangarInspectionKind.Walkaround => "peças visíveis por fora",
            HangarInspectionKind.OilChange => "motor e óleo",
            HangarInspectionKind.Annual => "avião inteiro",
            HangarInspectionKind.Ignition => "ignição",
            HangarInspectionKind.Overhaul => "motor",
            HangarInspectionKind.None => string.Empty,
            _ => string.Empty
        };
    }
}
