using System;

namespace FlightCareer.Domain.Utils
{
    public enum HudDisplayMode
    {
        Compact,
        Expanded,
        Tablet
    }

    public enum HudTabletTab
    {
        Flight,
        Briefing,
        Services
    }

    public readonly record struct HudWindowDimensions(double Width, double? Height, bool AutoHeight);

    /// <summary>
    /// Regras puras de transição de modo, dimensões e posicionamento da janela do HUD.
    /// </summary>
    public static class HudLayoutRules
    {
        public const double CompactExpandedWidth = 340;
        public const double TabletWidth = 920;
        public const double TabletHeight = 560;

        public static HudDisplayMode ToggleCompactExpanded(HudDisplayMode current) => current switch
        {
            HudDisplayMode.Compact => HudDisplayMode.Expanded,
            HudDisplayMode.Expanded => HudDisplayMode.Compact,
            HudDisplayMode.Tablet => HudDisplayMode.Expanded,
            _ => HudDisplayMode.Expanded
        };

        public static HudDisplayMode ToggleTablet(HudDisplayMode current) =>
            current == HudDisplayMode.Tablet ? HudDisplayMode.Expanded : HudDisplayMode.Tablet;

        public static HudWindowDimensions GetDimensions(HudDisplayMode mode) => mode switch
        {
            HudDisplayMode.Compact => new HudWindowDimensions(CompactExpandedWidth, null, AutoHeight: true),
            HudDisplayMode.Expanded => new HudWindowDimensions(CompactExpandedWidth, null, AutoHeight: true),
            HudDisplayMode.Tablet => new HudWindowDimensions(TabletWidth, TabletHeight, AutoHeight: false),
            _ => new HudWindowDimensions(CompactExpandedWidth, null, AutoHeight: true)
        };

        /// <summary>
        /// Mantém o HUD visível na área virtual após mudança de tamanho entre modos.
        /// </summary>
        public static WindowRect ClampAfterResize(double left, double top, HudDisplayMode mode, WindowRect virtualArea)
        {
            var dims = GetDimensions(mode);
            double height = dims.Height ?? (mode == HudDisplayMode.Compact ? 220 : 560);
            var desired = new WindowRect(left, top, dims.Width, height);
            return WindowPlacement.ClampToArea(desired, virtualArea);
        }
    }
}
