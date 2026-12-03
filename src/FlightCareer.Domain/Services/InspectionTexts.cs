using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Services
{
    public sealed record InspectionText(string Title, string Event, bool AtTouchdown = false);

    public static class InspectionTexts
    {
        private static readonly Dictionary<string, InspectionText> Entries = new(StringComparer.OrdinalIgnoreCase)
        {
            ["AIRSPEED_EXCEEDANCE_INSPECTION"] = new(
                "Inspeção das superfícies de comando por excesso de velocidade",
                "O avião passou da velocidade máxima estrutural"),
            ["AUTOPILOT_SERVO_OVERLOAD_INSPECTION"] = new(
                "Inspeção dos atuadores do piloto automático",
                "O piloto automático trabalhou sob turbulência severa"),
            ["AVIONICS_VOLTAGE_SPIKE_INSPECTION"] = new(
                "Inspeção dos aviônicos por pico elétrico na partida",
                "O motor foi ligado com os aviônicos acionados"),
            ["BATTERY_CAPACITY_INSPECTION"] = new(
                "Inspeção da bateria por descarga profunda",
                "A bateria sofreu descarga profunda sem alimentação externa"),
            ["COLD_OIL_OVERSTRESS_INSPECTION"] = new(
                "Inspeção do motor por alta potência com óleo frio",
                "O motor operou em alta potência com o óleo ainda frio"),
            ["COLLISION_INSPECTION"] = new(
                "Inspeção da frente do avião após colisão",
                "O avião bateu em um obstáculo"),
            ["COOLANT_SYSTEM_INSPECTION"] = new(
                "Inspeção do sistema de arrefecimento por superaquecimento",
                "O líquido de arrefecimento passou da temperatura máxima"),
            ["CROSSWIND_LANDING_LOAD_INSPECTION"] = new(
                "Inspeção do trem de pouso por toque de lado",
                "O avião tocou desalinhado, forçando o trem de lado",
                AtTouchdown: true),
            ["EGT_OVERHEAT_INSPECTION"] = new(
                "Inspeção das válvulas de escape e injetores por calor excessivo",
                "Os gases de escape passaram da temperatura limite"),
            ["ENGINE_OVERHEAT_INSPECTION"] = new(
                "Inspeção dos cilindros do motor por superaquecimento",
                "Os cilindros do motor aqueceram acima do limite"),
            ["ENGINE_OVERSPEED_INSPECTION"] = new(
                "Inspeção do motor por excesso de rotação",
                "O motor passou da rotação máxima"),
            ["FLAP_OVERSPEED_INSPECTION"] = new(
                "Inspeção dos flaps por excesso de velocidade",
                "Os flaps ficaram estendidos acima da velocidade máxima"),
            ["FLIGHT_CONTROLS_OVERSTRESS_INSPECTION"] = new(
                "Inspeção dos comandos de voo por manobra brusca",
                "Os comandos foram acionados bruscamente acima da velocidade de manobra"),
            ["FUEL_PUMP_DRY_RUN_INSPECTION"] = new(
                "Inspeção da bomba auxiliar de combustível",
                "A bomba de combustível trabalhou a seco com o tanque vazio"),
            ["GEAR_OPERATION_OVERSPEED_INSPECTION"] = new(
                "Inspeção dos atuadores do trem de pouso por excesso de velocidade",
                "O trem de pouso foi recolhido ou baixado acima da velocidade máxima"),
            ["GEAR_OVERSPEED_INSPECTION"] = new(
                "Inspeção do trem de pouso por voo acima da velocidade limite",
                "O avião voou com o trem de pouso baixado acima da velocidade máxima"),
            ["GEARBOX_TORQUE_SPIKE_INSPECTION"] = new(
                "Inspeção da caixa de redução por picos bruscos de torque",
                "A manete de potência foi movida bruscamente, gerando picos de torque"),
            ["GENERATOR_OVERHEAT_INSPECTION"] = new(
                "Inspeção do gerador elétrico e da fiação por sobrecarga",
                "O sistema elétrico operou acima da carga suportada pelo gerador"),
            ["HARD_LANDING_INSPECTION"] = new(
                "Inspeção do trem de pouso e dos pneus",
                "O toque na pista foi forte demais",
                AtTouchdown: true),
            ["HIGH_ENERGY_BRAKING_INSPECTION"] = new(
                "Inspeção de freios, rodas e pneus",
                "Os freios aqueceram em uma frenagem forte"),
            ["HIGH_OIL_TEMP_INSPECTION"] = new(
                "Inspeção do sistema de lubrificação por superaquecimento do óleo",
                "O óleo do motor passou da temperatura máxima"),
            ["HYDRAULIC_LOW_PRESSURE_INSPECTION"] = new(
                "Inspeção do sistema hidráulico por baixa pressão",
                "O sistema hidráulico trabalhou com pressão abaixo do mínimo"),
            ["LOW_OIL_PRESSURE_INSPECTION"] = new(
                "Inspeção da bomba de óleo e bronzinas por baixa pressão",
                "A pressão de óleo do motor caiu abaixo do mínimo"),
            ["NOSEWHEEL_STEERING_INSPECTION"] = new(
                "Inspeção da direção do trem dianteiro por curva rápida",
                "O avião fez curvas rápidas demais durante o táxi"),
            ["OVER_G_INSPECTION"] = new(
                "Inspeção estrutural por sobrecarga em manobra",
                "A estrutura sofreu sobrecarga acima do limite"),
            ["PRESSURIZATION_BULKHEAD_INSPECTION"] = new(
                "Inspeção das anteparas e vedações de pressurização",
                "A fuselagem sofreu ciclos severos de pressão na cabine"),
            ["PRESSURIZATION_SYSTEM_INSPECTION"] = new(
                "Inspeção do sistema de pressurização da cabine",
                "O sistema de pressurização sofreu esforço excessivo na cabine"),
            ["RAPID_DECOMPRESSION_INSPECTION"] = new(
                "Inspeção da fuselagem e vedações por descompressão rápida",
                "A cabine sofreu uma descompressão rápida"),
            ["SPEEDBRAKE_OVERSTRESS_INSPECTION"] = new(
                "Inspeção dos freios aerodinâmicos por excesso de velocidade",
                "Os freios aerodinâmicos foram usados acima da velocidade de cruzeiro"),
            ["STARTER_DUTY_CYCLE_INSPECTION"] = new(
                "Inspeção do motor de partida por acionamento prolongado",
                "O motor de partida aqueceu por acionamento contínuo"),
            ["STRUCTURAL_ICING_INSPECTION"] = new(
                "Inspeção estrutural por acúmulo de gelo",
                "Houve acúmulo de gelo na estrutura sem proteção de degelo"),
            ["TAILSTRIKE_INSPECTION"] = new(
                "Inspeção da cauda",
                "A cauda pode ter batido na pista",
                AtTouchdown: true),
            ["TIRE_FLAT_SPOT_INSPECTION"] = new(
                "Inspeção dos pneus por derrapagem",
                "Os pneus travaram e derraparam em velocidade"),
            ["TURBINE_HOT_SECTION_INSPECTION"] = new(
                "Inspeção da seção quente da turbina por superaquecimento",
                "A turbina passou da temperatura máxima"),
            ["TURBINE_OVERSPEED_INSPECTION"] = new(
                "Inspeção do compressor e da turbina por excesso de rotação",
                "O compressor da turbina passou da rotação máxima"),
            ["TURBINE_TORQUE_EXCEEDANCE_INSPECTION"] = new(
                "Inspeção da caixa de redução por excesso de torque",
                "O motor turboélice operou acima do torque máximo"),
            ["TURBOCHARGER_INSPECTION"] = new(
                "Inspeção do turboalimentador por superaquecimento",
                "O turboalimentador passou do limite de temperatura e pressão"),
            ["WINGTIP_STRIKE_INSPECTION"] = new(
                "Inspeção da ponta da asa",
                "A ponta da asa pode ter raspado na pista",
                AtTouchdown: true),
        };

        public static IReadOnlyDictionary<string, InspectionText> All => Entries;

        public static bool TryGet(string? code, out InspectionText text)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                text = default!;
                return false;
            }

            return Entries.TryGetValue(code.Trim(), out text!);
        }
    }
}
