using System;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Xp;

namespace FlightCareer.Domain.Career
{
    /// <summary>
    /// Representa um requisito individual (XP/nível, horas ou taxa) para uma fase da carreira.
    /// </summary>
    public sealed record PhaseRequirement(double Current, double Required)
    {
        public bool IsMet => Current >= Required;
        public double Missing => Math.Max(0.0, Required - Current);
        public double Percent => ComputePercent(Current, Required);

        private static double ComputePercent(double current, double required)
        {
            if (double.IsNaN(required) || required <= 0.0)
                return 100.0;

            if (double.IsNaN(current) || current <= 0.0)
                return 0.0;

            double pct = 100.0 * (current / required);
            if (double.IsNaN(pct) || double.IsInfinity(pct))
                return current >= required ? 100.0 : 0.0;

            return Math.Clamp(pct, 0.0, 100.0);
        }
    }

    /// <summary>
    /// Requisitos calculados para alcançar uma fase-alvo específica.
    /// </summary>
    public sealed record PhaseTargetRequirements(
        CareerPhase TargetPhase,
        int CurrentLevel,
        int RequiredLevel,
        PhaseRequirement Level,
        PhaseRequirement Hours,
        PhaseRequirement Fee)
    {
        public bool AllMet => Level.IsMet && Hours.IsMet && Fee.IsMet;
    }

    /// <summary>
    /// Progresso atual da carreira em relação à próxima fase e elegibilidade para homologação.
    /// </summary>
    public sealed record PhaseProgress(
        CareerPhase CurrentPhase,
        CareerPhase? NextPhase,
        int CurrentLevel,
        int? RequiredLevel,
        PhaseRequirement? Level,
        PhaseRequirement? Hours,
        PhaseRequirement? Fee)
    {
        public bool IsMaxPhase => NextPhase is null;

        public bool CanPromote =>
            NextPhase is not null
            && Level is { IsMet: true }
            && Hours is { IsMet: true }
            && Fee is { IsMet: true };

        public static PhaseTargetRequirements ForTarget(
            CareerPhase target,
            long xp,
            double hours,
            double balance,
            CareerPhaseCatalog? catalog = null)
        {
            var cat = catalog ?? CareerPhaseCatalog.Instance;
            var def = cat.GetPhase(target);
            int currentLevel = PilotLevel.ForXp(xp);
            int requiredLevel = def.EntryLevel;
            long requiredXp = PilotLevel.XpForLevel(requiredLevel);

            return new PhaseTargetRequirements(
                target,
                currentLevel,
                requiredLevel,
                new PhaseRequirement(xp, requiredXp),
                new PhaseRequirement(hours, def.MinHours),
                new PhaseRequirement(balance, def.PromotionCost));
        }

        public static PhaseProgress Compute(
            CareerPhase current,
            long xp,
            double hours,
            double balance,
            CareerPhaseCatalog? catalog = null)
        {
            var cat = catalog ?? CareerPhaseCatalog.Instance;
            int nextValue = (int)current + 1;

            if (!Enum.IsDefined(typeof(CareerPhase), nextValue))
            {
                return new PhaseProgress(
                    current,
                    null,
                    PilotLevel.ForXp(xp),
                    null,
                    null,
                    null,
                    null);
            }

            var nextPhase = (CareerPhase)nextValue;
            var target = ForTarget(nextPhase, xp, hours, balance, cat);

            return new PhaseProgress(
                current,
                nextPhase,
                target.CurrentLevel,
                target.RequiredLevel,
                target.Level,
                target.Hours,
                target.Fee);
        }
    }
}
