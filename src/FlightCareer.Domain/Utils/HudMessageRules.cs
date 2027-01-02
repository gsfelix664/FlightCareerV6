using System;

namespace FlightCareer.Domain.Utils
{
    public enum ObjectiveCardAction
    {
        None,
        Show,
        Hide
    }

    /// <summary>
    /// Regras puras para decidir quando o HUD hospeda avisos e objetivos do voo.
    /// </summary>
    public static class HudMessageRules
    {
        public const double AlertMinOpacity = 0.90;

        public static bool HostsMessages(bool hudVisible, bool hudTopmost) =>
            hudVisible && hudTopmost;

        public static ObjectiveCardAction DecideCard(
            bool wasMonitoring,
            bool isMonitoring,
            bool wasHosting,
            bool isHosting)
        {
            if (wasMonitoring && !isMonitoring)
                return ObjectiveCardAction.Hide;

            if (!wasMonitoring && isMonitoring)
                return isHosting ? ObjectiveCardAction.None : ObjectiveCardAction.Show;

            if (wasMonitoring && isMonitoring)
            {
                if (!wasHosting && isHosting)
                    return ObjectiveCardAction.Hide;
                if (wasHosting && !isHosting)
                    return ObjectiveCardAction.Show;
            }

            return ObjectiveCardAction.None;
        }

        public static double EffectiveOpacity(double chosen, bool hasAlerts) =>
            hasAlerts ? Math.Max(chosen, AlertMinOpacity) : chosen;
    }
}
