using System;
using System.Collections.Generic;
using FlightCareer.Domain.Components;

namespace FlightCareer.Domain.Services
{
    /// <summary>
    /// Como a pane é mantida no simulador enquanto estiver aberta.
    /// </summary>
    public enum DefectEnforcement
    {
        /// <summary>Sem efeito no simulador (apenas registro/interdição).</summary>
        None,
        /// <summary>Evento TOGGLE_* nativo (ou toggle de conexão de barramento), reaplicado a cada carregamento de aeronave.</summary>
        NativeToggle,
        /// <summary>Vigilância contínua de SimVar/superfície com correção imediata (+ bloqueio de comandos quando aplicável).</summary>
        Watchdog
    }

    public sealed record DefectSpec(
        string Code,
        string Title,
        bool IsGrounding,
        double BaseRepairCost,
        DefectEnforcement Enforcement,
        string? ToggleEvent = null);

    /// <summary>
    /// Catálogo único de panes persistentes (addon e nativas). As duas origens usam os mesmos códigos,
    /// o que evita registrar duas vezes a mesma pane (ex.: falha de motor injetada pelo addon e lida de volta do sim).
    /// </summary>
    public static class DefectCatalog
    {
        public const string MagnetoLeft = "MAGNETO_LEFT";
        public const string MagnetoRight = "MAGNETO_RIGHT";
        public const string FlapLock = "FLAP_LOCK";
        public const string FlapDamage = "FLAP_DAMAGE";
        public const string FlapCircuit = "FLAP_CIRCUIT";
        public const string Alternator = "ALTERNATOR";
        public const string Vacuum = "VACUUM";
        public const string Pitot = "PITOT";
        public const string StaticPort = "STATIC_PORT";
        public const string EngineFailure = "ENGINE_FAILURE";
        public const string EngineFire = "ENGINE_FIRE";
        public const string EngineDamage = "ENGINE_DAMAGE";
        public const string GearDamage = "GEAR_DAMAGE";
        public const string GearCollapse = "GEAR_COLLAPSE";
        public const string TireBlowout = "TIRE_BLOWOUT";
        public const string BrakesWorn = "BRAKES_WORN";
        public const string Pressurization = "PRESSURIZATION";
        public const string OilLeak = "OIL_LEAK";
        public const string Electrical = "ELECTRICAL";
        public const string BrakeFailure = "BRAKE_FAILURE";
        public const string Hydraulic = "HYDRAULIC";
        public const string Structural = "STRUCTURAL";
        // Panes que só o wear and tear nativo gera hoje (native-wear-mapping.md, Tabela 2)
        public const string Battery = "BATTERY";
        public const string TireFlat = "TIRE_FLAT";
        public const string FlightControl = "FLIGHT_CONTROL";
        public const string FuelSystem = "FUEL_SYSTEM";
        public const string Autopilot = "AUTOPILOT";

        private static readonly Dictionary<string, DefectSpec> Specs = new()
        {
            [MagnetoLeft] = new(MagnetoLeft, "Magneto esquerdo inoperante", true, 1200, DefectEnforcement.Watchdog),
            [MagnetoRight] = new(MagnetoRight, "Magneto direito inoperante", true, 1200, DefectEnforcement.Watchdog),
            [FlapLock] = new(FlapLock, "Flaps travados", false, 1500, DefectEnforcement.Watchdog),
            [FlapDamage] = new(FlapDamage, "Flaps danificados por velocidade", false, 2500, DefectEnforcement.Watchdog),
            [FlapCircuit] = new(FlapCircuit, "Flap sem energia (disjuntor do motor)", false, 300, DefectEnforcement.Watchdog),
            [Alternator] = new(Alternator, "Alternador inoperante", true, 900, DefectEnforcement.NativeToggle, "ELECTRICAL_BUS_TO_ALTERNATOR_CONNECTION_TOGGLE"),
            [Vacuum] = new(Vacuum, "Bomba de vácuo inoperante", false, 750, DefectEnforcement.NativeToggle, "TOGGLE_VACUUM_FAILURE"),
            [Pitot] = new(Pitot, "Tubo de pitot obstruído", false, 250, DefectEnforcement.NativeToggle, "TOGGLE_PITOT_BLOCKAGE"),
            [StaticPort] = new(StaticPort, "Tomada estática obstruída", false, 200, DefectEnforcement.NativeToggle, "TOGGLE_STATIC_PORT_BLOCKAGE"),
            [EngineFailure] = new(EngineFailure, "Motor #1 inoperante", true, 8000, DefectEnforcement.NativeToggle, "TOGGLE_ENGINE1_FAILURE"),
            [EngineFire] = new(EngineFire, "Fogo no motor #1", true, 15000, DefectEnforcement.None),
            [EngineDamage] = new(EngineDamage, "Dano interno no motor #1", true, 5000, DefectEnforcement.None),
            [GearDamage] = new(GearDamage, "Trem de pouso danificado por velocidade", true, 4000, DefectEnforcement.None),
            [GearCollapse] = new(GearCollapse, "Colapso de trem de pouso", true, 12000, DefectEnforcement.None),
            [TireBlowout] = new(TireBlowout, "Pneu estourado", true, 350, DefectEnforcement.None),
            [BrakesWorn] = new(BrakesWorn, "Freios gastos abaixo do limite", true, 600, DefectEnforcement.None),
            [Pressurization] = new(Pressurization, "Sistema de pressurização inoperante", true, 3500, DefectEnforcement.None),
            [OilLeak] = new(OilLeak, "Vazamento de óleo do motor", true, 900, DefectEnforcement.None),
            [Electrical] = new(Electrical, "Pane elétrica (curto no chicote)", true, 1500, DefectEnforcement.NativeToggle, "TOGGLE_ELECTRICAL_FAILURE"),
            [BrakeFailure] = new(BrakeFailure, "Sistema de freios inoperante", true, 800, DefectEnforcement.None),
            [Hydraulic] = new(Hydraulic, "Vazamento hidráulico", true, 2500, DefectEnforcement.None),
            [Structural] = new(Structural, "Trinca estrutural", true, 6000, DefectEnforcement.None),
            [Battery] = new(Battery, "Bateria inoperante", true, 600, DefectEnforcement.None),
            [TireFlat] = new(TireFlat, "Pneu murcho", true, 200, DefectEnforcement.None),
            [FlightControl] = new(FlightControl, "Comando de voo danificado", true, 3000, DefectEnforcement.None),
            [FuelSystem] = new(FuelSystem, "Sistema de combustível inoperante", true, 1500, DefectEnforcement.None),
            [Autopilot] = new(Autopilot, "Piloto automático inoperante", false, 2000, DefectEnforcement.None),
        };

        /// <summary>
        /// Pane do sistema de componentes (efeito no sim + componente + gravidade) → pane persistente.
        /// null = não gera discrepância (só dano no componente, ex.: perda parcial de potência, velas encharcadas).
        /// </summary>
        public static string? CodeFor(FailureEffect effect, ComponentKind? kind, bool critical)
        {
            // Pneu estourado usa o efeito de freio de um lado no sim, mas a pane é do pneu
            if (kind == ComponentKind.Tires && critical) return TireBlowout;

            switch (effect)
            {
                case FailureEffect.EngineFailure: return EngineFailure;
                case FailureEffect.EngineFire: return EngineFire;
                case FailureEffect.OilLeak: return OilLeak;
                case FailureEffect.MagnetoLeft: return MagnetoLeft;
                case FailureEffect.MagnetoRight: return MagnetoRight;
                case FailureEffect.AlternatorOff: return Alternator;
                case FailureEffect.ElectricalFailure: return Electrical;
                case FailureEffect.VacuumFailure: return Vacuum;
                case FailureEffect.PitotBlockage: return Pitot;
                case FailureEffect.StaticBlockage: return StaticPort;
                case FailureEffect.FlapJam: return FlapLock;
                case FailureEffect.FlapCircuitOpen: return FlapCircuit;
                case FailureEffect.BrakeFailureOneSide:
                case FailureEffect.BrakeFailureTotal: return BrakeFailure;
                case FailureEffect.HydraulicFailure: return Hydraulic;
            }

            // Sem efeito no sim: só as críticas viram discrepância
            if (!critical) return null;
            return kind switch
            {
                ComponentKind.Engine or ComponentKind.HotSection => EngineDamage,
                ComponentKind.LandingGear => GearCollapse,
                ComponentKind.Airframe => Structural,
                _ => null
            };
        }

        public static bool IsInspection(string code) => code.EndsWith("_INSPECTION", StringComparison.Ordinal);

        public static bool IsPerEngine(string code) => code is
            EngineFailure or EngineFire or EngineDamage or OilLeak or Alternator or MagnetoLeft or MagnetoRight;

        public static int EffectiveEngine(int engineIndex) =>
            engineIndex <= 0 ? 1 : Math.Min(4, engineIndex);

        public static string EngineFailureEvent(int engine) =>
            $"TOGGLE_ENGINE{EffectiveEngine(engine)}_FAILURE";

        public static string? ToggleEventFor(string code, int engineIndex) =>
            code == EngineFailure ? EngineFailureEvent(engineIndex) : Get(code).ToggleEvent;

        public static string TitleFor(string code, int engineIndex)
        {
            string baseTitle = Get(code).Title;
            if (!IsPerEngine(code)) return baseTitle;

            int n = EffectiveEngine(engineIndex);
            if (baseTitle.Contains("#1", StringComparison.Ordinal))
                return n == 1 ? baseTitle : baseTitle.Replace("#1", $"#{n}", StringComparison.Ordinal);

            return n >= 2 ? $"{baseTitle} (motor {n})" : baseTitle;
        }

        public static DefectSpec Get(string code)
        {
            if (Specs.TryGetValue(code, out var spec)) return spec;
            if (IsInspection(code)) return new DefectSpec(code, "Inspeção pendente", false, FlightCareer.Domain.Components.MaintenancePricing.EventInspectionCost(0), DefectEnforcement.None);
            return new DefectSpec(code, code, true, 1000, DefectEnforcement.None);
        }

        /// <summary>
        /// Custo de reparo escalado pelo valor da aeronave (peças de turbina/jato custam mais que de um C152).
        /// Inspeção de ocorrência: 40% da anual do mesmo avião (<see cref="FlightCareer.Domain.Components.MaintenancePricing.EventInspectionCost"/>).
        /// </summary>
        public static double CalculateRepairCost(string code, double aircraftPurchasePrice)
        {
            if (IsInspection(code)) return FlightCareer.Domain.Components.MaintenancePricing.EventInspectionCost(aircraftPurchasePrice);
            double multiplier = FlightCareer.Domain.Components.MaintenancePricing.AircraftValueFactor(aircraftPurchasePrice);
            return Math.Round(Get(code).BaseRepairCost * multiplier, 2);
        }
    }
}
