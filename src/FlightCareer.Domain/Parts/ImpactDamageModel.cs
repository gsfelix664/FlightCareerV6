using System;
using System.Collections.Generic;
using System.IO;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Parts
{
    public sealed record ImpactPartDamage(AircraftPart Part, double LossPct, bool Broke);

    public sealed record ImpactDamageResult(
        double SpeedLostKnots,
        double Severity,
        string EngineLayout,
        IReadOnlyList<ImpactPartDamage> Damages);

    /// <summary>
    /// Modelo puro de dano frontal proporcional em colisão com obstáculo.
    /// Aplica dano nas peças instaladas (inclusive todos os motores para peças por motor)
    /// segundo o layout do motor (<c>nose</c>, <c>wing</c>, <c>aft</c>) e marca quebras quando a saúde zera.
    /// </summary>
    public static class ImpactDamageModel
    {
        public static double CalculateSeverity(double speedLostKnots, ImpactSettings settings)
        {
            if (settings == null || settings.FullDamageKnots <= 0 || !double.IsFinite(speedLostKnots) || speedLostKnots <= 0)
            {
                return 0.0;
            }

            return Math.Clamp(speedLostKnots / settings.FullDamageKnots, 0.0, 1.0);
        }

        public static ImpactDamageResult Evaluate(
            IReadOnlyList<AircraftPart> installedParts,
            double speedLostKnots,
            string? engineLayout,
            ImpactSettings settings)
        {
            string normalizedLayout = string.IsNullOrWhiteSpace(engineLayout) ? string.Empty : engineLayout.Trim().ToLowerInvariant();
            double severity = CalculateSeverity(speedLostKnots, settings);
            if (installedParts == null || settings == null || severity <= 0.0)
            {
                return new ImpactDamageResult(Math.Max(0.0, speedLostKnots), severity, normalizedLayout, Array.Empty<ImpactPartDamage>());
            }

            var damageMap = settings.DamageMapFor(normalizedLayout);
            var damages = new List<ImpactPartDamage>();

            foreach (var part in installedParts)
            {
                if (part.IsBroken) continue;
                if (!damageMap.TryGetValue(part.PartId, out double damageAtFull) || damageAtFull <= 0.0) continue;

                double loss = Math.Min(100.0, damageAtFull * severity);
                bool broke = part.Health - loss <= 0.0;
                damages.Add(new ImpactPartDamage(part, loss, broke));
            }

            return new ImpactDamageResult(speedLostKnots, severity, normalizedLayout, damages);
        }

        public static ImpactDamageResult Apply(
            IReadOnlyList<AircraftPart> installedParts,
            double speedLostKnots,
            string? engineLayout,
            ImpactSettings settings,
            DateTime nowUtc)
        {
            var result = Evaluate(installedParts, speedLostKnots, engineLayout, settings);
            foreach (var d in result.Damages)
            {
                d.Part.Health = Math.Max(0.0, d.Part.Health - d.LossPct);
                if (d.Broke && !d.Part.IsBroken)
                {
                    d.Part.Health = 0.0;
                    d.Part.IsBroken = true;
                    d.Part.BrokenAtUtc = nowUtc;
                }
            }
            return result;
        }

        public static void ValidateCatalog(ImpactSettings settings, PartCatalog partCatalog)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (partCatalog == null) throw new ArgumentNullException(nameof(partCatalog));

            var unknown = new List<string>();
            foreach (var partId in settings.AllPartIds())
            {
                if (partCatalog.Get(partId) == null)
                {
                    unknown.Add(partId);
                }
            }

            if (unknown.Count > 0)
            {
                throw new InvalidDataException($"Peças desconhecidas em component_catalog.json -> impact: {string.Join(", ", unknown)}.");
            }
        }
    }
}
