using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Sensors;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using FlightCareer.UI.Services;

namespace FlightCareer.TestPilot.Scenarios.Mutations
{
    public sealed record RouteApplyOutcome(
        FlightTimeline Timeline,
        RouteScenario Route,
        IReadOnlyList<string> ScenarioLog,
        IReadOnlyList<string> AppliedDescriptions);

    /// <summary>
    /// Implementa as mutações de rota e abastecimento em solo: <c>divert</c>, <c>offfield</c>,
    /// <c>stopgo</c> e <c>groundfuel</c>.
    /// </summary>
    public static class RouteMutations
    {
        private const double MinAirborneForRampSec = 10.0;
        private const double RampLeadAfterTakeoffSec = 20.0;
        private const double RampEndBeforeTouchdownSec = 120.0;
        private const double MinRampDurationSec = 120.0;
        private const double RampSpeedMetersPerSec = 150.0;
        private const double DivertDefaultMinNm = 5.0;
        private const double DivertDefaultMaxNm = 40.0;
        private const double DivertAbsoluteMinNm = 3.0;
        private const double DivertAbsoluteMaxNm = 150.0;
        private const double OffFieldClearanceMarginNm = 1.0;
        private const double TglMaxGroundSec = 30.0;
        private const double TglMinPostAirborneSec = 10.0;
        private const double GroundFuelMinWindowSec = 15.0;
        private const double GroundFuelMinHeadroomGal = 3.0;
        private const double GroundFuelHeadroomMarginGal = 0.5;
        private const double GroundFuelRolloutSpeedKt = 5.0;
        private const double DefaultFuelLbsPerGallon = 6.0;
        private const double StopGoFastStepSec = 0.25;
        private const double StopGoFirstFastOffsetSec = 0.30;

        private static readonly double[] OffFieldMagnitudesNm = { 3.0, 5.0, 8.0, 12.0 };
        private static readonly string[] GroundSpeedFrameKeys = { "ground-velocity", "gps-ground-speed", "ctx-ground-velocity" };

        private sealed record TglTouchdown(
            int Index,
            DateTime TouchdownUtc,
            DateTime StopUtc,
            SimTelemetry StopTel);

        public static RouteApplyOutcome Apply(
            FlightTimeline timeline,
            IReadOnlyList<MutationItem> routeItems,
            IRandomSource rng,
            MutationContext? context)
        {
            ArgumentNullException.ThrowIfNull(timeline);
            ArgumentNullException.ThrowIfNull(routeItems);
            ArgumentNullException.ThrowIfNull(rng);

            if (routeItems.Count == 0)
            {
                return new RouteApplyOutcome(timeline, new RouteScenario(), Array.Empty<string>(), Array.Empty<string>());
            }

            var log = new List<string>();
            var descriptions = new List<string>();
            var current = timeline;

            string? divertIcao = null;
            double? divertNm = null;
            bool offField = false;
            double? stopMinutes = null;
            double? fuelAdded = null;

            // 1. Translação (divert / offfield)
            var translationItem = routeItems.FirstOrDefault(m => m.Kind is MutationKind.Divert or MutationKind.OffField);
            if (translationItem != null)
            {
                if (translationItem.Kind == MutationKind.Divert)
                {
                    var (tl, icao, nm, desc) = ApplyDivert(current, translationItem, rng, context, log);
                    current = tl;
                    divertIcao = icao;
                    divertNm = nm;
                    if (desc != null)
                    {
                        descriptions.Add(desc);
                    }
                }
                else
                {
                    var (tl, applied, desc) = ApplyOffField(current, rng, context, log);
                    current = tl;
                    offField = applied;
                    if (desc != null)
                    {
                        descriptions.Add(desc);
                    }
                }
            }

            var stopItem = routeItems.FirstOrDefault(m => m.Kind == MutationKind.StopGo);
            var fuelItem = routeItems.FirstOrDefault(m => m.Kind == MutationKind.GroundFuel);

            // 2. GroundFuel sem StopGo aplica antes (ou se StopGo ficar sem efeito)
            if (fuelItem != null && stopItem == null)
            {
                var (tl, gal, desc) = ApplyGroundFuel(current, fuelItem, rng, stopWindow: null, log);
                current = tl;
                fuelAdded = gal;
                if (desc != null)
                {
                    descriptions.Add(desc);
                }
            }

            // 3. StopGo por último (desloca eventos posteriores em +Delta)
            (DateTime StartUtc, DateTime EndUtc)? stopWindow = null;
            if (stopItem != null)
            {
                var (tl, mins, win, desc) = ApplyStopGo(current, stopItem, rng, log);
                current = tl;
                stopMinutes = mins;
                stopWindow = win;
                if (desc != null)
                {
                    descriptions.Add(desc);
                }
            }

            // 4. GroundFuel com StopGo: na escala se StopGo aplicou, senão no fim do voo
            if (fuelItem != null && stopItem != null)
            {
                var (tl, gal, desc) = ApplyGroundFuel(current, fuelItem, rng, stopWindow, log);
                current = tl;
                fuelAdded = gal;
                if (desc != null)
                {
                    descriptions.Add(desc);
                }
            }

            var route = new RouteScenario(divertIcao, divertNm, offField, stopMinutes, fuelAdded);
            return new RouteApplyOutcome(current, route, log, descriptions);
        }

        private static (FlightTimeline Timeline, string? DivertIcao, double? DivertNm, string? Description) ApplyDivert(
            FlightTimeline timeline,
            MutationItem item,
            IRandomSource rng,
            MutationContext? context,
            List<string> log)
        {
            const string tokenName = "divert";
            if (!TryPrepareTranslationAnchors(timeline, context, tokenName, log, out var anchors))
            {
                return (timeline, null, null, null);
            }

            bool sampled = !item.Value.HasValue;
            double requestedNm = item.Value ?? 0.0;
            double minDistNm = sampled
                ? DivertDefaultMinNm
                : (requestedNm >= DivertDefaultMinNm && requestedNm <= DivertDefaultMaxNm ? DivertDefaultMinNm : DivertAbsoluteMinNm);
            double maxDistNm = sampled
                ? DivertDefaultMaxNm
                : (requestedNm >= DivertDefaultMinNm && requestedNm <= DivertDefaultMaxNm ? DivertDefaultMaxNm : DivertAbsoluteMaxNm);

            var candidates = new List<(AirportPoint Airport, double DistNm, double VLat, double VLon, double RampSec)>();
            foreach (var a in context!.Airports)
            {
                if (string.Equals(a.Icao, anchors.RecordedAirport.Icao, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(a.CsvType) &&
                    !a.CsvType.Trim().EndsWith("_airport", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                double distNm = LocationUtils.CalculateDistance(
                    anchors.RecordedAirport.Latitude,
                    anchors.RecordedAirport.Longitude,
                    a.Latitude,
                    a.Longitude);

                if (distNm < minDistNm || distNm > maxDistNm)
                {
                    continue;
                }

                double oLat = anchors.EndTel.Latitude - anchors.RecordedAirport.Latitude;
                double oLon = anchors.EndTel.Longitude - anchors.RecordedAirport.Longitude;
                double oDistNm = LocationUtils.CalculateDistance(
                    anchors.RecordedAirport.Latitude,
                    anchors.RecordedAirport.Longitude,
                    anchors.EndTel.Latitude,
                    anchors.EndTel.Longitude);

                double maxOffsetNm = 0.5 * AirportLandingResolver.RadiusFor(a.LongestRunwayFt, context.Landing);
                if (oDistNm > maxOffsetNm && oDistNm > 1e-9)
                {
                    double scale = maxOffsetNm / oDistNm;
                    oLat *= scale;
                    oLon *= scale;
                }

                double targetLat = a.Latitude + oLat;
                double targetLon = a.Longitude + oLon;
                double vLat = targetLat - anchors.EndTel.Latitude;
                double vLon = targetLon - anchors.EndTel.Longitude;
                double vMeters = LocationUtils.CalculateDistanceMeters(
                    anchors.EndTel.Latitude,
                    anchors.EndTel.Longitude,
                    targetLat,
                    targetLon);
                double rampSec = Math.Max(MinRampDurationSec, vMeters / RampSpeedMetersPerSec);

                if (rampSec <= anchors.MaxRampSeconds)
                {
                    candidates.Add((a, distNm, vLat, vLon, rampSec));
                }
            }

            if (candidates.Count == 0)
            {
                log.Add("aviso: divert sem aeródromo candidato na rampa");
                return (timeline, null, null, null);
            }

            List<(AirportPoint Airport, double DistNm, double VLat, double VLon, double RampSec)> ordered;
            if (sampled)
            {
                var byIcao = candidates.OrderBy(c => c.Airport.Icao, StringComparer.OrdinalIgnoreCase).ToList();
                int startIdx = Math.Min(byIcao.Count - 1, (int)(rng.NextDouble() * byIcao.Count));
                ordered = new List<(AirportPoint, double, double, double, double)>(byIcao.Count);
                for (int i = 0; i < byIcao.Count; i++)
                {
                    ordered.Add(byIcao[(startIdx + i) % byIcao.Count]);
                }
            }
            else
            {
                ordered = candidates
                    .OrderBy(c => Math.Abs(c.DistNm - requestedNm))
                    .ThenBy(c => c.Airport.Icao, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            foreach (var cand in ordered)
            {
                double finalLat = anchors.EndTel.Latitude + cand.VLat;
                double finalLon = anchors.EndTel.Longitude + cand.VLon;
                var check = AirportLandingResolver.Resolve(finalLat, finalLon, anchors.Positions, context.Landing);
                if (check == null || check.IsOffField ||
                    !string.Equals(check.Icao, cand.Airport.Icao, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                DateTime r0 = anchors.R1.AddSeconds(-cand.RampSec);
                double deltaH = cand.Airport.ElevationFt - anchors.RecordedAirport.ElevationFt;
                var translated = ApplySmoothTranslation(timeline, r0, anchors.R1, cand.VLat, cand.VLon, deltaH);

                var inv = CultureInfo.InvariantCulture;
                double labelNm = sampled ? Math.Round(cand.DistNm, 1) : requestedNm;
                string desc = string.Create(
                    inv,
                    $"divert={labelNm:G} ({anchors.RecordedAirport.Icao} → {cand.Airport.Icao}, {cand.DistNm:F1} NM){(sampled ? " (sorteado)" : string.Empty)}");
                log.Add($"mutate: {desc}");
                return (translated, cand.Airport.Icao, Math.Round(cand.DistNm, 2), desc);
            }

            log.Add("aviso: divert nenhum candidato validou o pouso dentro do raio");
            return (timeline, null, null, null);
        }

        private static (FlightTimeline Timeline, bool OffField, string? Description) ApplyOffField(
            FlightTimeline timeline,
            IRandomSource rng,
            MutationContext? context,
            List<string> log)
        {
            const string tokenName = "offfield";
            if (!TryPrepareTranslationAnchors(timeline, context, tokenName, log, out var anchors))
            {
                return (timeline, false, null);
            }

            double theta0 = rng.NextDouble() * 360.0;
            double cosLat = Math.Max(0.1, Math.Cos(anchors.EndTel.Latitude * Math.PI / 180.0));

            foreach (double magNm in OffFieldMagnitudesNm)
            {
                for (int k = 0; k < 8; k++)
                {
                    double angleDeg = theta0 + (k * 45.0);
                    double rad = angleDeg * Math.PI / 180.0;
                    double vLat = (magNm / 60.0) * Math.Cos(rad);
                    double vLon = (magNm / (60.0 * cosLat)) * Math.Sin(rad);

                    double endLat = Math.Clamp(anchors.EndTel.Latitude + vLat, -89.999, 89.999);
                    double endLon = anchors.EndTel.Longitude + vLon;
                    double tdLat = Math.Clamp(anchors.TouchdownLat + vLat, -89.999, 89.999);
                    double tdLon = anchors.TouchdownLon + vLon;

                    double vMeters = LocationUtils.CalculateDistanceMeters(anchors.EndTel.Latitude, anchors.EndTel.Longitude, endLat, endLon);
                    double rampSec = Math.Max(MinRampDurationSec, vMeters / RampSpeedMetersPerSec);
                    if (rampSec > anchors.MaxRampSeconds)
                    {
                        continue;
                    }

                    bool outsideAll = true;
                    foreach (var a in context!.Airports)
                    {
                        double minClear = AirportLandingResolver.RadiusFor(a.LongestRunwayFt, context.Landing) + OffFieldClearanceMarginNm;
                        double dEnd = LocationUtils.CalculateDistance(endLat, endLon, a.Latitude, a.Longitude);
                        double dTd = LocationUtils.CalculateDistance(tdLat, tdLon, a.Latitude, a.Longitude);
                        if (dEnd <= minClear || dTd <= minClear)
                        {
                            outsideAll = false;
                            break;
                        }
                    }

                    if (!outsideAll)
                    {
                        continue;
                    }

                    DateTime r0 = anchors.R1.AddSeconds(-rampSec);
                    var translated = ApplySmoothTranslation(timeline, r0, anchors.R1, vLat, vLon, deltaHFt: 0.0);
                    double distFromRec = LocationUtils.CalculateDistance(
                        anchors.RecordedAirport.Latitude,
                        anchors.RecordedAirport.Longitude,
                        endLat,
                        endLon);

                    var inv = CultureInfo.InvariantCulture;
                    string desc = string.Create(inv, $"offfield ({distFromRec:F1} NM de {anchors.RecordedAirport.Icao})");
                    log.Add($"mutate: {desc}");
                    return (translated, true, desc);
                }
            }

            log.Add("aviso: offfield sem ponto fora de todos os aeródromos na rampa");
            return (timeline, false, null);
        }

        private sealed record TranslationAnchors(
            SimTelemetry EndTel,
            double TouchdownLat,
            double TouchdownLon,
            DateTime R1,
            double MaxRampSeconds,
            AirportPoint RecordedAirport,
            IReadOnlyList<AirportPosition> Positions);

        private static bool TryPrepareTranslationAnchors(
            FlightTimeline timeline,
            MutationContext? context,
            string tokenName,
            List<string> log,
            out TranslationAnchors anchors)
        {
            anchors = default!;

            if (context == null || context.Airports.Count == 0)
            {
                log.Add($"aviso: {tokenName} sem aeroportos carregados no contexto");
                return false;
            }

            var endTel = timeline.FinalGroundTel();
            if (!endTel.HasValue)
            {
                log.Add($"aviso: {tokenName} sem telemetria final no solo");
                return false;
            }

            var ground = GroundSegments.Find(timeline);
            if (ground.Rollouts.Count == 0)
            {
                log.Add($"aviso: {tokenName} sem pouso completo na gravação");
                return false;
            }

            DateTime touchdownUtc = ground.Rollouts[^1].StartUtc;
            SimTelemetry? touchdownTel = null;
            foreach (var e in timeline.Events)
            {
                if (e.Utc < touchdownUtc || e.Input is not { Kind: "tel" }) continue;
                var t = e.Input.As<SimTelemetry>();
                if (FlightPhases.HasValidPosition(t))
                {
                    touchdownTel = t;
                    break;
                }
            }

            if (!touchdownTel.HasValue)
            {
                log.Add($"aviso: {tokenName} sem telemetria válida no toque final");
                return false;
            }

            var positions = context.Airports
                .Select(a => new AirportPosition(a.Icao, a.Latitude, a.Longitude, a.LongestRunwayFt))
                .ToList();

            var resolved = AirportLandingResolver.Resolve(endTel.Value.Latitude, endTel.Value.Longitude, positions, context.Landing);
            if (resolved == null || resolved.IsOffField)
            {
                log.Add($"aviso: {tokenName} pouso gravado já fora de campo");
                return false;
            }

            var recordedAirport = context.Airports.FirstOrDefault(a =>
                string.Equals(a.Icao, resolved.Icao, StringComparison.OrdinalIgnoreCase));
            if (recordedAirport == null)
            {
                log.Add($"aviso: {tokenName} aeroporto gravado '{resolved.Icao}' ausente no contexto");
                return false;
            }

            var airborne = FlightPhases.FindAirborneSegments(timeline);
            TimeSegment? lastAir = null;
            for (int i = airborne.Count - 1; i >= 0; i--)
            {
                if (airborne[i].StartUtc < touchdownUtc &&
                    airborne[i].EndUtc <= touchdownUtc &&
                    airborne[i].DurationSeconds >= MinAirborneForRampSec)
                {
                    lastAir = airborne[i];
                    break;
                }
            }

            if (lastAir == null)
            {
                log.Add($"aviso: {tokenName} sem trecho no ar antes do pouso final");
                return false;
            }

            DateTime r1 = touchdownUtc.AddSeconds(-RampEndBeforeTouchdownSec);
            DateTime minR0 = lastAir.StartUtc.AddSeconds(RampLeadAfterTakeoffSec);
            double maxRampSec = (r1 - minR0).TotalSeconds;
            if (maxRampSec < MinRampDurationSec)
            {
                log.Add($"aviso: {tokenName} trecho final no ar curto demais para a rampa");
                return false;
            }

            anchors = new TranslationAnchors(
                endTel.Value,
                touchdownTel.Value.Latitude,
                touchdownTel.Value.Longitude,
                r1,
                maxRampSec,
                recordedAirport,
                positions);
            return true;
        }

        private static FlightTimeline ApplySmoothTranslation(
            FlightTimeline timeline,
            DateTime r0,
            DateTime r1,
            double vLat,
            double vLon,
            double deltaHFt)
        {
            double spanSec = Math.Max(1e-6, (r1 - r0).TotalSeconds);
            var inputs = new List<SimInputEntry>(timeline.Events.Count);
            var frames = new List<SensorFrame>();

            foreach (var evt in timeline.Events)
            {
                if (evt.Frame != null)
                {
                    frames.Add(evt.Frame);
                    continue;
                }

                if (evt.Input == null) continue;
                if (evt.Input.Kind != "tel")
                {
                    inputs.Add(evt.Input);
                    continue;
                }

                var tel = evt.Input.As<SimTelemetry>();
                if (!FlightPhases.HasValidPosition(tel) || evt.Utc <= r0)
                {
                    inputs.Add(evt.Input);
                    continue;
                }

                double w;
                if (evt.Utc >= r1)
                {
                    w = 1.0;
                }
                else
                {
                    double u = Math.Clamp((evt.Utc - r0).TotalSeconds / spanSec, 0.0, 1.0);
                    w = u * u * (3.0 - (2.0 * u));
                }

                tel.Latitude = Math.Clamp(tel.Latitude + (w * vLat), -89.999, 89.999);
                tel.Longitude += w * vLon;
                if (Math.Abs(deltaHFt) > 1e-9)
                {
                    tel.Altitude += w * deltaHFt;
                    if (tel.IndicatedAltitude != 0.0) tel.IndicatedAltitude += w * deltaHFt; // 0 = gravação sem o campo
                }

                inputs.Add(evt.Input with { Data = JsonSerializer.SerializeToElement(tel, TimelineMutator.JsonOpts) });
            }

            return FlightTimeline.Build(inputs, frames);
        }

        private static (FlightTimeline Timeline, double? StopMinutes, (DateTime StartUtc, DateTime EndUtc)? Window, string? Description) ApplyStopGo(
            FlightTimeline timeline,
            MutationItem item,
            IRandomSource rng,
            List<string> log)
        {
            var tgls = FindTgls(timeline);
            if (tgls.Count == 0)
            {
                log.Add("aviso: stopgo sem toque e arremetida na gravação");
                return (timeline, null, null, null);
            }

            int chosenIdx;
            if (item.TouchdownIndex.HasValue)
            {
                if (item.TouchdownIndex.Value < 1 || item.TouchdownIndex.Value > tgls.Count)
                {
                    log.Add($"aviso: stopgo TGL @{item.TouchdownIndex.Value} não encontrado (total={tgls.Count})");
                    return (timeline, null, null, null);
                }
                chosenIdx = item.TouchdownIndex.Value - 1;
            }
            else
            {
                chosenIdx = Math.Min(tgls.Count - 1, (int)(rng.NextDouble() * tgls.Count));
            }

            var tgl = tgls[chosenIdx];
            bool sampled = !item.Value.HasValue || !item.TouchdownIndex.HasValue;
            double minutes = item.Value ?? Math.Round(2.0 + rng.NextDouble() * 13.0, 1);

            double deltaSec = minutes * 60.0;
            int stopSecCount = Math.Max(1, (int)Math.Round(deltaSec));
            var delta = TimeSpan.FromSeconds(deltaSec);
            DateTime sUtc = tgl.StopUtc;
            SimTelemetry sTel = tgl.StopTel;

            SimFuelState? lastFuel = null;
            SimWeightState? lastWeight = null;
            SimIntegrityState? lastIntegrity = null;
            SimFailureState? lastFailure = null;
            SimFastFlightState? lastFast = null;
            SensorFrame? lastFrame = null;

            foreach (var evt in timeline.Events)
            {
                if (evt.Utc > sUtc) break;
                if (evt.Frame != null)
                {
                    lastFrame = evt.Frame;
                }
                else if (evt.Input != null)
                {
                    switch (evt.Input.Kind)
                    {
                        case "fuel": lastFuel = evt.Input.As<SimFuelState>(); break;
                        case "weight": lastWeight = evt.Input.As<SimWeightState>(); break;
                        case "integrity": lastIntegrity = evt.Input.As<SimIntegrityState>(); break;
                        case "failure": lastFailure = evt.Input.As<SimFailureState>(); break;
                        case "fast": lastFast = evt.Input.As<SimFastFlightState>(); break;
                    }
                }
            }

            var newInputs = new List<SimInputEntry>(timeline.Events.Count + (stopSecCount * 9));
            var newFrames = new List<SensorFrame>(stopSecCount + 100);

            foreach (var evt in timeline.Events)
            {
                if (evt.Utc > sUtc) break;
                if (evt.Input != null) newInputs.Add(evt.Input);
                else if (evt.Frame != null) newFrames.Add(evt.Frame);
            }

            double baseIdleRpm = Math.Clamp(double.IsFinite(sTel.EngineRPM) ? sTel.EngineRPM : 900.0, 700.0, 1100.0);
            double prevRpm = double.IsFinite(sTel.EngineRPM) ? sTel.EngineRPM : 0.0;
            double[] airspeedBySec = new double[stopSecCount + 1];

            for (int sec = 1; sec <= stopSecCount; sec++)
            {
                DateTime tUtc = sUtc.AddSeconds(sec);
                double offsetSec = (tUtc - timeline.StartUtc).TotalSeconds;
                double ias = Math.Round(rng.NextDouble(), 2);
                airspeedBySec[sec] = ias;

                double mag = 1.0 + (rng.NextDouble() * 7.0);
                double sign = (sec % 2 == 1) ? 1.0 : -1.0;
                double rpm = Math.Round(baseIdleRpm + (sign * mag), 2);
                if (Math.Abs(rpm - prevRpm) < 0.5)
                {
                    double adjustedMag = mag >= 4.0 ? mag - 1.5 : mag + 1.5;
                    rpm = Math.Round(baseIdleRpm + (sign * adjustedMag), 2);
                }
                prevRpm = rpm;

                var stopTel = sTel;
                stopTel.GroundSpeed = 0.0;
                stopTel.Airspeed = ias;
                stopTel.OnGround = 1.0;
                stopTel.EngineRunning = 1.0;
                stopTel.ParkingBrake = 0.0;
                stopTel.VerticalSpeed = 0.0;
                stopTel.VelocityBodyY = 0.0;
                stopTel.VelocityBodyX = 0.0;
                stopTel.GForce = 1.0;
                stopTel.SimulationRate = 1.0;
                stopTel.EngineRPM = rpm;

                newInputs.Add(new SimInputEntry(offsetSec, "tel", JsonSerializer.SerializeToElement(stopTel, TimelineMutator.JsonOpts))
                {
                    Utc = tUtc
                });

                if (lastFuel.HasValue)
                {
                    newInputs.Add(new SimInputEntry(offsetSec, "fuel", JsonSerializer.SerializeToElement(lastFuel.Value, TimelineMutator.JsonOpts))
                    {
                        Utc = tUtc
                    });
                }

                if (lastWeight.HasValue)
                {
                    newInputs.Add(new SimInputEntry(offsetSec, "weight", JsonSerializer.SerializeToElement(lastWeight.Value, TimelineMutator.JsonOpts))
                    {
                        Utc = tUtc
                    });
                }

                if (lastIntegrity.HasValue)
                {
                    newInputs.Add(new SimInputEntry(offsetSec, "integrity", JsonSerializer.SerializeToElement(lastIntegrity.Value, TimelineMutator.JsonOpts))
                    {
                        Utc = tUtc
                    });
                }

                if (lastFailure.HasValue)
                {
                    newInputs.Add(new SimInputEntry(offsetSec, "failure", JsonSerializer.SerializeToElement(lastFailure.Value, TimelineMutator.JsonOpts))
                    {
                        Utc = tUtc
                    });
                }

                if (lastFrame != null)
                {
                    var dict = new Dictionary<string, double>(lastFrame.Values, StringComparer.OrdinalIgnoreCase);
                    foreach (var gsKey in GroundSpeedFrameKeys)
                    {
                        if (dict.ContainsKey(gsKey))
                        {
                            dict[gsKey] = 0.0;
                        }
                    }

                    if (dict.ContainsKey("eng-rpm:1")) dict["eng-rpm:1"] = rpm;
                    if (dict.ContainsKey("eng-rpm")) dict["eng-rpm"] = rpm;
                    if (dict.ContainsKey("brake-parking-position")) dict["brake-parking-position"] = 0.0;
                    if (dict.ContainsKey("ctx-sim-on-ground")) dict["ctx-sim-on-ground"] = 1.0;
                    if (dict.ContainsKey("ctx-simulation-rate")) dict["ctx-simulation-rate"] = 1.0;

                    newFrames.Add(new SensorFrame(dict, tUtc, 1.0));
                }
            }

            if (lastFast.HasValue)
            {
                // Primeiro passo > 0.25 s evita falso impacto na transição GS -> 0 no ImpactDetector.
                for (double t = StopGoFirstFastOffsetSec; t <= deltaSec - 1e-6; t += StopGoFastStepSec)
                {
                    DateTime fastUtc = sUtc.AddSeconds(t);
                    double offsetSec = (fastUtc - timeline.StartUtc).TotalSeconds;
                    int secIdx = Math.Clamp((int)Math.Ceiling(t), 1, stopSecCount);

                    var stopFast = lastFast.Value;
                    stopFast.OnGround = 1.0;
                    stopFast.GroundSpeed = 0.0;
                    stopFast.Airspeed = airspeedBySec[secIdx];
                    stopFast.VerticalSpeed = 0.0;
                    stopFast.BodyVertical = 0.0;
                    stopFast.GForce = 1.0;

                    newInputs.Add(new SimInputEntry(offsetSec, "fast", JsonSerializer.SerializeToElement(stopFast, TimelineMutator.JsonOpts))
                    {
                        Utc = fastUtc
                    });
                }
            }

            foreach (var evt in timeline.Events)
            {
                if (evt.Utc <= sUtc) continue;
                if (evt.Input != null)
                {
                    newInputs.Add(evt.Input with
                    {
                        Utc = evt.Utc + delta,
                        OffsetSeconds = evt.Input.OffsetSeconds + deltaSec
                    });
                }
                else if (evt.Frame != null)
                {
                    newFrames.Add(new SensorFrame(evt.Frame.Values, evt.Frame.ReceivedUtc + delta, evt.Frame.SimulationRate));
                }
            }

            var inv = CultureInfo.InvariantCulture;
            string desc = string.Create(
                inv,
                $"stopgo={minutes:G}min@{tgl.Index} (TGL às {tgl.TouchdownUtc:HH:mm:ss}){(sampled ? " (sorteado)" : string.Empty)}");
            log.Add($"mutate: {desc}");
            return (FlightTimeline.Build(newInputs, newFrames), minutes, (sUtc, sUtc + delta), desc);
        }

        private static List<TglTouchdown> FindTgls(FlightTimeline timeline)
        {
            var touchdowns = TouchdownWindows.Find(timeline);
            var validTels = new List<(DateTime Utc, SimTelemetry Tel)>();
            foreach (var e in timeline.Events)
            {
                if (e.Input is not { Kind: "tel" }) continue;
                var tel = e.Input.As<SimTelemetry>();
                if (FlightPhases.HasValidPosition(tel))
                {
                    validTels.Add((e.Utc, tel));
                }
            }

            var tgls = new List<TglTouchdown>();
            DateTime lastProcessedGroundEnd = DateTime.MinValue;

            foreach (var td in touchdowns)
            {
                if (td.TouchdownUtc <= lastProcessedGroundEnd)
                {
                    continue;
                }

                int i = 0;
                while (i < validTels.Count && validTels[i].Utc < td.TouchdownUtc)
                {
                    i++;
                }

                if (i >= validTels.Count) continue;

                DateTime groundEndUtc = td.TouchdownUtc;
                DateTime? minGsUtc = null;
                SimTelemetry minGsTel = default;
                double minGs = double.PositiveInfinity;

                while (i < validTels.Count)
                {
                    while (i < validTels.Count && validTels[i].Tel.IsOnGround)
                    {
                        var (utc, tel) = validTels[i];
                        groundEndUtc = utc;
                        double gs = double.IsFinite(tel.GroundSpeed) ? tel.GroundSpeed : double.PositiveInfinity;
                        if (gs < minGs)
                        {
                            minGs = gs;
                            minGsUtc = utc;
                            minGsTel = tel;
                        }
                        i++;
                    }

                    if ((groundEndUtc - td.TouchdownUtc).TotalSeconds >= TglMaxGroundSec || i >= validTels.Count)
                    {
                        break;
                    }

                    DateTime airStartUtc = validTels[i].Utc;
                    DateTime airEndUtc = airStartUtc;
                    int j = i;
                    while (j < validTels.Count && !validTels[j].Tel.IsOnGround)
                    {
                        airEndUtc = validTels[j].Utc;
                        j++;
                    }

                    DateTime nextGroundOrEnd = j < validTels.Count ? validTels[j].Utc : airEndUtc;
                    double airDur = (nextGroundOrEnd - airStartUtc).TotalSeconds;
                    if (airDur >= TglMinPostAirborneSec)
                    {
                        if (minGsUtc.HasValue)
                        {
                            tgls.Add(new TglTouchdown(tgls.Count + 1, td.TouchdownUtc, minGsUtc.Value, minGsTel));
                            lastProcessedGroundEnd = groundEndUtc;
                        }
                        break;
                    }

                    // Saiu do solo por < 10 s e voltou ao solo: quique dentro do mesmo contato.
                    if (j < validTels.Count)
                    {
                        i = j;
                        continue;
                    }

                    break;
                }
            }

            return tgls;
        }

        private static (FlightTimeline Timeline, double? FuelAddedGallons, string? Description) ApplyGroundFuel(
            FlightTimeline timeline,
            MutationItem item,
            IRandomSource rng,
            (DateTime StartUtc, DateTime EndUtc)? stopWindow,
            List<string> log)
        {
            DateTime rampStartUtc;
            DateTime rampEndUtc;
            string phaseLabel;

            if (stopWindow.HasValue)
            {
                double stopDur = (stopWindow.Value.EndUtc - stopWindow.Value.StartUtc).TotalSeconds;
                rampStartUtc = stopWindow.Value.StartUtc.AddSeconds(stopDur * 0.20);
                rampEndUtc = stopWindow.Value.StartUtc.AddSeconds(stopDur * 0.80);
                phaseLabel = "escala";
            }
            else
            {
                var ground = GroundSegments.Find(timeline);
                if (ground.Rollouts.Count == 0)
                {
                    log.Add("aviso: groundfuel sem pouso completo na gravação");
                    return (timeline, null, null);
                }

                DateTime tUtc = ground.Rollouts[^1].StartUtc;
                DateTime? slowStart = null;
                DateTime? lastRunning = null;

                foreach (var e in timeline.Events)
                {
                    if (e.Utc < tUtc || e.Input is not { Kind: "tel" }) continue;
                    var tel = e.Input.As<SimTelemetry>();
                    if (!FlightPhases.HasValidPosition(tel)) continue;

                    if (!slowStart.HasValue && tel.IsOnGround && double.IsFinite(tel.GroundSpeed) && tel.GroundSpeed < GroundFuelRolloutSpeedKt)
                    {
                        slowStart = e.Utc;
                    }

                    if (slowStart.HasValue && tel.IsEngineRunning)
                    {
                        lastRunning = e.Utc;
                    }
                }

                if (!slowStart.HasValue || !lastRunning.HasValue ||
                    (lastRunning.Value - slowStart.Value).TotalSeconds < GroundFuelMinWindowSec)
                {
                    log.Add("aviso: groundfuel janela no solo insuficiente (< 15 s)");
                    return (timeline, null, null);
                }

                rampStartUtc = slowStart.Value;
                rampEndUtc = lastRunning.Value;
                phaseLabel = "fim";
            }

            if ((rampEndUtc - rampStartUtc).TotalSeconds <= 1e-6)
            {
                log.Add("aviso: groundfuel janela de rampa vazia");
                return (timeline, null, null);
            }

            SimTelemetry? startTel = null;
            SimWeightState? startWeight = null;
            foreach (var e in timeline.Events)
            {
                if (e.Utc > rampStartUtc) break;
                if (e.Input is { Kind: "tel" })
                {
                    var t = e.Input.As<SimTelemetry>();
                    if (FlightPhases.HasValidPosition(t)) startTel = t;
                }
                else if (e.Input is { Kind: "weight" })
                {
                    startWeight = e.Input.As<SimWeightState>();
                }
            }

            if (!startTel.HasValue)
            {
                startTel = timeline.LastTelAtOrBefore(rampStartUtc);
            }

            if (!startTel.HasValue || !double.IsFinite(startTel.Value.FuelTotalCapacity) || startTel.Value.FuelTotalCapacity <= 0.0)
            {
                log.Add("aviso: groundfuel capacidade de combustível indisponível");
                return (timeline, null, null);
            }

            double cap = startTel.Value.FuelTotalCapacity;
            double totalOnboard = SimLoadMath.TotalFuelGallons(
                startWeight.HasValue ? startWeight.Value.FuelTotalGallonsEx1 : 0.0,
                startTel.Value.FuelTotalGallons,
                startTel.Value.UnusableFuelGallons);
            double headroom = cap - totalOnboard - GroundFuelHeadroomMarginGal;

            if (headroom < GroundFuelMinHeadroomGal)
            {
                log.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"aviso: groundfuel folga insuficiente ({Math.Max(0.0, headroom):F1} gal < 3 gal)"));
                return (timeline, null, null);
            }

            var inv = CultureInfo.InvariantCulture;
            bool sampled = !item.Value.HasValue;
            double gal;
            if (sampled)
            {
                double lo = Math.Min(Math.Max(GroundFuelMinHeadroomGal, 0.1 * cap), headroom);
                double hi = Math.Max(lo, Math.Min(0.5 * cap, headroom));
                gal = Math.Round(lo + rng.NextDouble() * (hi - lo), 1);
            }
            else
            {
                double maxAllowed = Math.Round(headroom, 2);
                if (item.Value!.Value > maxAllowed)
                {
                    gal = maxAllowed;
                    log.Add(string.Create(inv, $"aviso: groundfuel={item.Value.Value:G} limitado à folga de {gal:G} gal"));
                }
                else
                {
                    gal = item.Value.Value;
                }
            }

            double rampSpanSec = Math.Max(1e-6, (rampEndUtc - rampStartUtc).TotalSeconds);
            double lastLbsPerGal = startTel.Value.FuelWeightPerGallon > 0.0
                ? startTel.Value.FuelWeightPerGallon
                : DefaultFuelLbsPerGallon;

            var newInputs = new List<SimInputEntry>(timeline.Events.Count);
            var newFrames = new List<SensorFrame>();

            foreach (var evt in timeline.Events)
            {
                double addGal = ComputeFuelRamp(evt.Utc, rampStartUtc, rampEndUtc, rampSpanSec, gal);

                if (evt.Input != null)
                {
                    if (evt.Input.Kind == "tel")
                    {
                        var tel = evt.Input.As<SimTelemetry>();
                        if (double.IsFinite(tel.FuelWeightPerGallon) && tel.FuelWeightPerGallon > 0.0)
                        {
                            lastLbsPerGal = tel.FuelWeightPerGallon;
                        }

                        if (addGal > 0.0)
                        {
                            double addLbs = addGal * lastLbsPerGal;
                            tel.FuelTotalGallons += addGal;
                            tel.FuelWeightLbs += addLbs;
                            tel.TotalWeightLbs += addLbs;
                            newInputs.Add(evt.Input with { Data = JsonSerializer.SerializeToElement(tel, TimelineMutator.JsonOpts) });
                            continue;
                        }
                    }
                    else if (evt.Input.Kind == "weight" && addGal > 0.0)
                    {
                        var weight = evt.Input.As<SimWeightState>();
                        if (weight.FuelTotalGallonsEx1 > 0.0)
                        {
                            double addLbs = addGal * lastLbsPerGal;
                            weight.FuelTotalGallonsEx1 += addGal;
                            weight.FuelTotalWeightEx1 += addLbs;
                            newInputs.Add(evt.Input with { Data = JsonSerializer.SerializeToElement(weight, TimelineMutator.JsonOpts) });
                            continue;
                        }
                    }
                    else if (evt.Input.Kind == "fuel" && addGal > 0.0)
                    {
                        var fuel = evt.Input.As<SimFuelState>();
                        AddFuelToTanks(ref fuel, addGal);
                        newInputs.Add(evt.Input with { Data = JsonSerializer.SerializeToElement(fuel, TimelineMutator.JsonOpts) });
                        continue;
                    }

                    newInputs.Add(evt.Input);
                }
                else if (evt.Frame != null)
                {
                    if (addGal > 0.0 &&
                        (evt.Frame.Values.ContainsKey("fuel-total-quantity") ||
                         evt.Frame.Values.ContainsKey("fuel-total-quantity-weight")))
                    {
                        var dict = new Dictionary<string, double>(evt.Frame.Values, StringComparer.OrdinalIgnoreCase);
                        double addLbs = addGal * lastLbsPerGal;
                        if (dict.TryGetValue("fuel-total-quantity", out double q))
                        {
                            dict["fuel-total-quantity"] = q + addGal;
                        }
                        if (dict.TryGetValue("fuel-total-quantity-weight", out double w))
                        {
                            dict["fuel-total-quantity-weight"] = w + addLbs;
                        }
                        newFrames.Add(new SensorFrame(dict, evt.Frame.ReceivedUtc, evt.Frame.SimulationRate));
                    }
                    else
                    {
                        newFrames.Add(evt.Frame);
                    }
                }
            }

            string desc = string.Create(
                inv,
                $"groundfuel={gal:G} gal ({phaseLabel}){(sampled ? " (sorteado)" : string.Empty)}");
            log.Add($"mutate: {desc}");
            return (FlightTimeline.Build(newInputs, newFrames), gal, desc);
        }

        private static double ComputeFuelRamp(
            DateTime utc,
            DateTime rampStartUtc,
            DateTime rampEndUtc,
            double rampSpanSec,
            double totalGal)
        {
            if (utc <= rampStartUtc) return 0.0;
            if (utc >= rampEndUtc) return totalGal;
            return totalGal * ((utc - rampStartUtc).TotalSeconds / rampSpanSec);
        }

        private static void AddFuelToTanks(ref SimFuelState fuel, double addGal)
        {
            // Sistema moderno FUELSYSTEM (1..8)
            double[] modernQty =
            {
                fuel.FuelSystemTankQuantity1, fuel.FuelSystemTankQuantity2, fuel.FuelSystemTankQuantity3, fuel.FuelSystemTankQuantity4,
                fuel.FuelSystemTankQuantity5, fuel.FuelSystemTankQuantity6, fuel.FuelSystemTankQuantity7, fuel.FuelSystemTankQuantity8
            };
            double[] modernCap =
            {
                fuel.FuelSystemTankUsableCapacity1, fuel.FuelSystemTankUsableCapacity2, fuel.FuelSystemTankUsableCapacity3, fuel.FuelSystemTankUsableCapacity4,
                fuel.FuelSystemTankUsableCapacity5, fuel.FuelSystemTankUsableCapacity6, fuel.FuelSystemTankUsableCapacity7, fuel.FuelSystemTankUsableCapacity8
            };

            if (modernCap.Sum() > 0.0)
            {
                DistributeProportionally(modernQty, modernCap, addGal, respectCapacity: true);
                fuel.FuelSystemTankQuantity1 = modernQty[0];
                fuel.FuelSystemTankQuantity2 = modernQty[1];
                fuel.FuelSystemTankQuantity3 = modernQty[2];
                fuel.FuelSystemTankQuantity4 = modernQty[3];
                fuel.FuelSystemTankQuantity5 = modernQty[4];
                fuel.FuelSystemTankQuantity6 = modernQty[5];
                fuel.FuelSystemTankQuantity7 = modernQty[6];
                fuel.FuelSystemTankQuantity8 = modernQty[7];
            }

            // Tanques legados (não nulos na mesma proporção)
            double[] legacyQty =
            {
                fuel.TankLeftMainQuantity, fuel.TankRightMainQuantity,
                fuel.TankLeftAuxQuantity, fuel.TankRightAuxQuantity,
                fuel.TankLeftTipQuantity, fuel.TankRightTipQuantity,
                fuel.TankCenterQuantity, fuel.TankCenter2Quantity, fuel.TankCenter3Quantity
            };
            double[] legacyCap =
            {
                fuel.TankLeftMainCapacity, fuel.TankRightMainCapacity,
                fuel.TankLeftAuxCapacity, fuel.TankRightAuxCapacity,
                fuel.TankLeftTipCapacity, fuel.TankRightTipCapacity,
                fuel.TankCenterCapacity, fuel.TankCenter2Capacity, fuel.TankCenter3Capacity
            };

            if (legacyQty.Any(q => q > 0.0))
            {
                double[] weights = new double[legacyQty.Length];
                for (int i = 0; i < legacyQty.Length; i++)
                {
                    if (legacyQty[i] > 0.0)
                    {
                        weights[i] = legacyCap[i] > 0.0 ? legacyCap[i] : legacyQty[i];
                    }
                }

                DistributeLegacyTanks(legacyQty, legacyCap, weights, addGal);
                fuel.TankLeftMainQuantity = legacyQty[0];
                fuel.TankRightMainQuantity = legacyQty[1];
                fuel.TankLeftAuxQuantity = legacyQty[2];
                fuel.TankRightAuxQuantity = legacyQty[3];
                fuel.TankLeftTipQuantity = legacyQty[4];
                fuel.TankRightTipQuantity = legacyQty[5];
                fuel.TankCenterQuantity = legacyQty[6];
                fuel.TankCenter2Quantity = legacyQty[7];
                fuel.TankCenter3Quantity = legacyQty[8];
            }
        }

        private static void DistributeProportionally(double[] qty, double[] cap, double addGal, bool respectCapacity)
        {
            double remaining = addGal;
            for (int pass = 0; pass < qty.Length && remaining > 1e-6; pass++)
            {
                double weightSum = 0.0;
                for (int i = 0; i < qty.Length; i++)
                {
                    if (cap[i] > 0.0 && (!respectCapacity || qty[i] < cap[i] - 1e-9))
                    {
                        weightSum += cap[i];
                    }
                }

                if (weightSum <= 0.0) break;

                double allocatedThisPass = 0.0;
                for (int i = 0; i < qty.Length; i++)
                {
                    if (cap[i] <= 0.0 || (respectCapacity && qty[i] >= cap[i] - 1e-9)) continue;

                    double share = remaining * (cap[i] / weightSum);
                    double headroom = respectCapacity ? Math.Max(0.0, cap[i] - qty[i]) : share;
                    double delta = Math.Min(share, headroom);
                    qty[i] += delta;
                    allocatedThisPass += delta;
                }

                if (allocatedThisPass <= 1e-9) break;
                remaining -= allocatedThisPass;
            }
        }

        private static void DistributeLegacyTanks(double[] qty, double[] cap, double[] weights, double addGal)
        {
            double remaining = addGal;
            for (int pass = 0; pass < qty.Length && remaining > 1e-6; pass++)
            {
                double weightSum = 0.0;
                for (int i = 0; i < qty.Length; i++)
                {
                    if (weights[i] <= 0.0) continue;
                    if (cap[i] > 0.0 && qty[i] >= cap[i] - 1e-9) continue;
                    weightSum += weights[i];
                }

                if (weightSum <= 0.0) break;

                double allocatedThisPass = 0.0;
                for (int i = 0; i < qty.Length; i++)
                {
                    if (weights[i] <= 0.0) continue;
                    if (cap[i] > 0.0 && qty[i] >= cap[i] - 1e-9) continue;

                    double share = remaining * (weights[i] / weightSum);
                    double delta = cap[i] > 0.0 ? Math.Min(share, Math.Max(0.0, cap[i] - qty[i])) : share;
                    qty[i] += delta;
                    allocatedThisPass += delta;
                }

                if (allocatedThisPass <= 1e-9) break;
                remaining -= allocatedThisPass;
            }
        }
    }
}
