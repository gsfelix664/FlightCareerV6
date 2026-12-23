using System;
using System.Globalization;

namespace FlightCareer.Domain.Components
{
    /// <summary>Estado visual de uma barra de revisão ou TBO no Hangar.</summary>
    public enum MaintenanceBarStatus
    {
        Ok = 0,
        Attention = 1,
        Overdue = 2
    }

    /// <summary>Dados prontos para exibição de uma barra de revisão clicável no Hangar.</summary>
    public sealed record MaintenanceBarInfo(
        string Title,
        string ValueText,
        string BadgeText,
        MaintenanceBarStatus Status,
        double Fraction);

    /// <summary>
    /// Regras puras de cálculo (título, valor, selo, estado e fração) das barras de revisão e TBO.
    /// Usa os intervalos de <see cref="MaintenancePricing"/> e os mesmos limiares de atenção/vencido do Hangar.
    /// </summary>
    public static class MaintenanceBar
    {
        public const double OilWarnHours = 1.2;
        public const double AnnualWarnHours = 2.5;
        public const double IgnitionWarnHours = 12.5;
        public const double TboWarnHours = 12.5;

        public static MaintenanceBarInfo Oil(double remainingHours)
        {
            double interval = MaintenancePricing.OilChangeIntervalHours;
            return BuildRemaining("Óleo e filtros", remainingHours, interval, OilWarnHours, "F1", overdueText: "vencido");
        }

        public static MaintenanceBarInfo Annual(double remainingHours)
        {
            double interval = MaintenancePricing.AnnualInspectionIntervalHours;
            return BuildRemaining("Inspeção anual", remainingHours, interval, AnnualWarnHours, "F1");
        }

        public static MaintenanceBarInfo Ignition(double remainingHours)
        {
            double interval = MaintenancePricing.IgnitionRevisionIntervalHours;
            return BuildRemaining("Ignição", remainingHours, interval, IgnitionWarnHours, "F1");
        }

        public static MaintenanceBarInfo Tbo(double remainingHours, EngineClass engineClass)
        {
            double interval = MaintenancePricing.TboHoursFor(engineClass);
            return BuildRemaining("Retífica do motor", remainingHours, interval, TboWarnHours, "F0");
        }

        private static MaintenanceBarInfo BuildRemaining(
            string title,
            double remainingHours,
            double interval,
            double warnHours,
            string numberFormat,
            string overdueText = "vencida")
        {
            double rem = Math.Round(remainingHours, 1);
            var status = ResolveStatus(rem, warnHours);
            double fraction = interval > 0.0 ? Math.Clamp(rem / interval, 0.0, 1.0) : 0.0;
            string badge = status switch
            {
                MaintenanceBarStatus.Overdue => "VENCIDO",
                MaintenanceBarStatus.Attention => "ATENÇÃO",
                _ => "EM DIA"
            };
            string valueText = rem <= 0.0
                ? overdueText
                : $"faltam {rem.ToString(numberFormat, CultureInfo.InvariantCulture)} h";
            return new MaintenanceBarInfo(title, valueText, badge, status, fraction);
        }

        private static MaintenanceBarStatus ResolveStatus(double remainingHours, double warnHours)
        {
            if (remainingHours <= 0.0) return MaintenanceBarStatus.Overdue;
            if (remainingHours <= warnHours) return MaintenanceBarStatus.Attention;
            return MaintenanceBarStatus.Ok;
        }
    }
}
