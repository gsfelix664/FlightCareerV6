using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Components
{
    /// <summary>
    /// Serviços de manutenção sobre os componentes (Hangar): orçamento e reparo por componente,
    /// inspeções (que revelam a saúde exata) e walkaround.
    /// </summary>
    public static class ComponentMaintenance
    {
        /// <summary>Orçamento para levar o componente até targetHealth (padrão 100%).</summary>
        public static double RepairCost(ComponentDefinition def, AircraftComponent component, double aircraftPurchasePrice, double targetHealth = 100.0)
        {
            double deficit = Math.Max(0.0, Math.Min(100.0, targetHealth) - component.Health);
            if (deficit <= 0.05) return 0.0;
            double fullCost = Math.Max(def.MinFullRepairCost, aircraftPurchasePrice * def.RepairCostFactor);
            return Math.Round(fullCost * deficit / 100.0, 2);
        }

        /// <summary>
        /// Repara o componente. Em 100% conta como revisado (horas e ciclos zerados).
        /// O mecânico sempre conhece o resultado: a saúde passa a ser exata.
        /// </summary>
        public static void Repair(AircraftComponent component, double airframeHours, IRandomSource random, VisibilitySettings visibility, double targetHealth = 100.0, DateTime? nowUtc = null)
        {
            component.Health = Math.Clamp(Math.Max(component.Health, targetHealth), 0.0, 100.0);
            if (component.Health >= 99.9)
            {
                component.Health = 100.0;
                component.HoursSinceOverhaul = 0;
                component.CyclesSinceOverhaul = 0;
            }
            component.LastShopServiceAtUtc = nowUtc ?? DateTime.UtcNow; // B-47: quem tem relógio próprio informa a hora
            component.LastShopServiceAirframeHours = airframeHours;
            HealthVisibility.RecordFullInspection(component, airframeHours, random, visibility);
        }

        /// <summary>Inspeção completa dos componentes informados (revela a saúde exata, sem reparar).</summary>
        public static void Inspect(IEnumerable<AircraftComponent> components, double airframeHours, IRandomSource random, VisibilitySettings visibility, DateTime? nowUtc = null)
        {
            var now = nowUtc ?? DateTime.UtcNow; // B-47
            foreach (var c in components)
            {
                c.LastShopServiceAtUtc = now;
                c.LastShopServiceAirframeHours = airframeHours;
                HealthVisibility.RecordFullInspection(c, airframeHours, random, visibility);
            }
        }

        /// <summary>Walkaround do pré-voo: estima os componentes visíveis por fora. Retorna quantos foram estreitados.</summary>
        public static int Walkaround(IEnumerable<AircraftComponent> components, ComponentCatalog catalog, double airframeHours, IRandomSource random)
        {
            int count = 0;
            foreach (var c in components)
            {
                var def = catalog.Components.FirstOrDefault(d => d.Kind == c.Kind);
                if (def != null && HealthVisibility.RecordWalkaround(c, def, airframeHours, random, catalog.Visibility)) count++;
            }
            return count;
        }

        /// <summary>Uso restante até a próxima revisão do componente (horas ou ciclos; negativo = vencido).</summary>
        public static (double Remaining, double Life, bool IsCycles) RemainingLife(ComponentDefinition def, AircraftComponent component, EngineClass engineClass)
        {
            double lifeCycles = def.LifeCyclesFor(engineClass);
            if (lifeCycles > 0) return (lifeCycles - component.CyclesSinceOverhaul, lifeCycles, true);
            double lifeHours = def.LifeHoursFor(engineClass);
            return (lifeHours - component.HoursSinceOverhaul, lifeHours, false);
        }
    }

    /// <summary>
    /// Avaliação de perda total da aeronave (compartilhada entre Hangar e despacho do voo).
    /// </summary>
    public static class AircraftStatusEvaluator
    {
        /// <summary>Perda total: motor e célula zerados (crash). Regra única do Hangar e do despacho do voo.</summary>
        public static bool IsDestroyed(IEnumerable<AircraftComponent> components)
        {
            var list = components as IReadOnlyCollection<AircraftComponent> ?? components.ToList();
            var engine = list.FirstOrDefault(c => c.Kind == ComponentKind.Engine);
            var airframe = list.FirstOrDefault(c => c.Kind == ComponentKind.Airframe);
            return engine != null && airframe != null && engine.Health <= 0 && airframe.Health <= 0;
        }
    }
}
