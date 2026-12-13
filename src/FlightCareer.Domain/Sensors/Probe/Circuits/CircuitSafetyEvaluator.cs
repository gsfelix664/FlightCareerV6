using System;
using System.Collections.Generic;
using System.Globalization;

namespace FlightCareer.Domain.Sensors.Probe.Circuits
{
    public sealed record CircuitSafetyResult(bool IsSafe, IReadOnlyList<string> Reasons);

    public static class CircuitSafetyEvaluator
    {
        public static IReadOnlyList<(string Slot, string Unit)> RequiredSlots { get; } = new (string, string)[]
        {
            ("SIM ON GROUND", "Bool"),
            ("GROUND VELOCITY", "knots"),
            ("BRAKE PARKING POSITION", "Bool"),
            ("GENERAL ENG COMBUSTION:1", "Bool"),
            ("GENERAL ENG COMBUSTION:2", "Bool"),
            ("GENERAL ENG COMBUSTION:3", "Bool"),
            ("GENERAL ENG COMBUSTION:4", "Bool")
        };

        public static CircuitSafetyResult Evaluate(CircuitSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            var reasons = new List<string>();

            double? onGround = snapshot.Get("SIM ON GROUND");
            if (!onGround.HasValue)
            {
                reasons.Add("SIM ON GROUND não recebido.");
            }
            else if (onGround.Value < 0.5)
            {
                reasons.Add("Aeronave não está no solo (SIM ON GROUND = 0).");
            }

            double? groundVelocity = snapshot.Get("GROUND VELOCITY");
            if (!groundVelocity.HasValue)
            {
                reasons.Add("GROUND VELOCITY não recebido.");
            }
            else if (Math.Abs(groundVelocity.Value) >= 1.0)
            {
                reasons.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Aeronave em movimento (GROUND VELOCITY = {0:F2} kt; exigido < 1 kt).",
                    groundVelocity.Value));
            }

            double? parkingBrake = snapshot.Get("BRAKE PARKING POSITION");
            if (!parkingBrake.HasValue)
            {
                reasons.Add("BRAKE PARKING POSITION não recebido.");
            }
            else if (parkingBrake.Value < 0.5)
            {
                reasons.Add("Freio de estacionamento solto (BRAKE PARKING POSITION = 0).");
            }

            int enginesRead = 0;
            for (int i = 1; i <= 4; i++)
            {
                double? comb = snapshot.Get($"GENERAL ENG COMBUSTION:{i}");
                if (!comb.HasValue)
                {
                    continue;
                }

                enginesRead++;
                if (comb.Value >= 0.5)
                {
                    reasons.Add($"Motor {i} em combustão (GENERAL ENG COMBUSTION:{i} = 1). Corte todos os motores.");
                }
            }

            if (enginesRead == 0)
            {
                reasons.Add("Não foi possível confirmar motores cortados (GENERAL ENG COMBUSTION:1..4 não recebidos).");
            }

            return new CircuitSafetyResult(reasons.Count == 0, reasons);
        }
    }
}
