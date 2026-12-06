using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using FlightCareer.Domain.Sensors;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Services;

namespace FlightCareer.TestPilot.Scenarios
{
    public sealed record ShortFlightSpec(
        DateTime StartUtc,
        double OriginLat,
        double OriginLon,
        double OriginElevFt,
        double DestLat,
        double DestLon,
        double DestElevFt,
        string Title = "C172SP G1000 Passengers",
        double StartFuelGallons = 40,
        double TouchdownFpm = 150);

    /// <summary>
    /// Gera um voo curto sintético (~10 min a 1 Hz) com pacotes de telemetria, combustível, peso,
    /// integridade e frames de sensores coerentes com cada fase do voo.
    /// </summary>
    public static class ShortFlightScenario
    {
        private const double UnusableFuelGallons = 3.0;
        private const double FuelLbsPerGallon = 6.0;
        private const double FuelBurnGph = 9.0;
        private const double TankCapacityUsableGallons = 50.0;
        private const double EmptyWeightLbs = 1650.0;
        private const double MaxGrossWeightLbs = 2550.0;
        private const double Station1WeightLbs = 170.0;
        private const double Station2WeightLbs = 170.0;

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            IncludeFields = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        private sealed record PhaseSample(
            bool OnGround,
            bool EngineRunning,
            bool ParkingBrake,
            double GroundSpeedKt,
            double AirspeedKt,
            double AltitudeFt,
            double VerticalSpeedFpm,
            double VelocityBodyY,
            double PitchDeg,
            double Rpm,
            bool LightTaxi,
            bool LightLanding);

        public static (IReadOnlyList<SimInputEntry> Inputs, IReadOnlyList<SensorFrame> Frames) Build(ShortFlightSpec s)
        {
            ArgumentNullException.ThrowIfNull(s);

            DateTime startUtc = s.StartUtc.Kind switch
            {
                DateTimeKind.Utc => s.StartUtc,
                DateTimeKind.Local => s.StartUtc.ToUniversalTime(),
                _ => DateTime.SpecifyKind(s.StartUtc, DateTimeKind.Utc)
            };

            double totalNm = LocationUtils.CalculateDistance(s.OriginLat, s.OriginLon, s.DestLat, s.DestLon);
            double headingDeg = CalculateBearingDeg(s.OriginLat, s.OriginLon, s.DestLat, s.DestLon);

            var samples = new List<PhaseSample>();

            // 0..19: 20 s solo na origem, motor desligado, freio puxado
            for (int i = 0; i < 20; i++)
            {
                samples.Add(new PhaseSample(true, false, true, 0, 0, s.OriginElevFt, 0, 0, 0, 0, false, false));
            }

            // 20..39: 20 s motor liga (RPM 1000), freio puxado
            for (int i = 0; i < 20; i++)
            {
                samples.Add(new PhaseSample(true, true, true, 0, 0, s.OriginElevFt, 0, 0, 0, 1000, false, false));
            }

            // 40..99: 60 s solta o freio, táxi 8 kt rumo ao destino
            for (int i = 0; i < 60; i++)
            {
                samples.Add(new PhaseSample(true, true, false, 8, 8, s.OriginElevFt, 0, 0, 0, 1100, true, false));
            }

            // 100..119: 20 s corrida de decolagem 8 -> 60 kt
            for (int i = 0; i < 20; i++)
            {
                double gs = 8.0 + (52.0 * (i + 1) / 20.0);
                samples.Add(new PhaseSample(true, true, false, gs, gs, s.OriginElevFt, 0, 0, 0, 2400, false, true));
            }

            // Subida a 700 ft/min e 80 kt até 1500 ft acima da origem (garantindo folga acima do destino)
            double cruiseAltFt = Math.Max(s.OriginElevFt + 1500.0, s.DestElevFt + 500.0);
            double climbFtPerSec = 700.0 / 60.0;
            int climbSec = Math.Max(1, (int)Math.Ceiling((cruiseAltFt - s.OriginElevFt) / climbFtPerSec));
            for (int i = 1; i <= climbSec; i++)
            {
                double alt = Math.Min(cruiseAltFt, s.OriginElevFt + climbFtPerSec * i);
                samples.Add(new PhaseSample(false, true, false, 80, 80, alt, 700.0, 700.0 / 60.0, 7.0, 2400, false, true));
            }

            // Descida a 500 ft/min e 80 kt até a elevação do destino
            double descentFtPerSec = 500.0 / 60.0;
            int descentSec = Math.Max(1, (int)Math.Ceiling((cruiseAltFt - s.DestElevFt) / descentFtPerSec));

            // Distância fixa fora do cruzeiro: táxi (60s*8kt) + corrida decolagem (20s*34kt) + subida (80kt) + descida (80kt) + rolagem pouso (30s*30kt)
            double nonCruiseNm =
                (60.0 * 8.0 / 3600.0) +
                (20.0 * 34.0 / 3600.0) +
                (climbSec * 80.0 / 3600.0) +
                (descentSec * 80.0 / 3600.0) +
                (30.0 * 30.0 / 3600.0);

            double remainingCruiseNm = Math.Max(0.0, totalNm - nonCruiseNm);
            int cruiseSec = Math.Max(30, (int)Math.Round((remainingCruiseNm / 100.0) * 3600.0));

            // Cruzeiro a 100 kt
            for (int i = 0; i < cruiseSec; i++)
            {
                samples.Add(new PhaseSample(false, true, false, 100, 100, cruiseAltFt, 0, 0, 0, 2300, false, false));
            }

            // Descida
            for (int i = 1; i <= descentSec; i++)
            {
                double alt = Math.Max(s.DestElevFt + 10.0, cruiseAltFt - descentFtPerSec * i);
                samples.Add(new PhaseSample(false, true, false, 80, 80, alt, -500.0, -500.0 / 60.0, -3.0, 1800, false, true));
            }

            // Toque e corrida de pouso (60 -> 0 kt em 30 s)
            for (int i = 0; i < 30; i++)
            {
                double gs = i == 0 ? 60.0 : Math.Max(0.0, 60.0 * (1.0 - (i / 29.0)));
                double vs = i == 0 ? -Math.Abs(s.TouchdownFpm) : 0.0;
                double bodyY = i == 0 ? -Math.Abs(s.TouchdownFpm) / 60.0 : 0.0;
                samples.Add(new PhaseSample(true, true, false, gs, gs, s.DestElevFt, vs, bodyY, 0, 900, false, true));
            }

            // 10 s parado
            for (int i = 0; i < 10; i++)
            {
                samples.Add(new PhaseSample(true, true, false, 0, 0, s.DestElevFt, 0, 0, 0, 800, false, false));
            }

            // 5 s com freio de estacionamento puxado antes do corte
            for (int i = 0; i < 5; i++)
            {
                samples.Add(new PhaseSample(true, true, true, 0, 0, s.DestElevFt, 0, 0, 0, 800, false, false));
            }

            // 15 s cortado
            for (int i = 0; i < 15; i++)
            {
                samples.Add(new PhaseSample(true, false, true, 0, 0, s.DestElevFt, 0, 0, 0, 0, false, false));
            }

            // Integrar velocidade para interpolar posição suavemente entre origem e destino
            double[] cumDistNm = new double[samples.Count];
            for (int t = 1; t < samples.Count; t++)
            {
                cumDistNm[t] = cumDistNm[t - 1] + (samples[t].GroundSpeedKt / 3600.0);
            }
            double totalIntegratedNm = Math.Max(1e-6, cumDistNm[^1]);

            var inputs = new List<SimInputEntry>(samples.Count * 4);
            var frames = new List<SensorFrame>(samples.Count);

            double fuelBurnedGallons = 0.0;
            for (int t = 0; t < samples.Count; t++)
            {
                var p = samples[t];
                DateTime utc = startUtc.AddSeconds(t);

                if (t > 0 && p.EngineRunning)
                {
                    fuelBurnedGallons += FuelBurnGph / 3600.0;
                }

                double totalFuelGal = Math.Max(UnusableFuelGallons, s.StartFuelGallons - fuelBurnedGallons);
                double usableFuelGal = Math.Max(0.0, totalFuelGal - UnusableFuelGallons);
                double fuelWeightLbs = totalFuelGal * FuelLbsPerGallon;
                double fuelUsedLbs = fuelBurnedGallons * FuelLbsPerGallon;

                double frac = Math.Clamp(cumDistNm[t] / totalIntegratedNm, 0.0, 1.0);
                double lat = s.OriginLat + ((s.DestLat - s.OriginLat) * frac);
                double lon = s.OriginLon + ((s.DestLon - s.OriginLon) * frac);

                var fuel = new SimFuelState
                {
                    UnlimitedFuel = 0.0,
                    FuelUsedSinceStart1 = fuelUsedLbs,
                    NewFuelSystem = 1.0,
                    FuelSystemTankUsableCapacity1 = TankCapacityUsableGallons / 2.0,
                    FuelSystemTankQuantity1 = usableFuelGal / 2.0,
                    FuelSystemTankUsableCapacity2 = TankCapacityUsableGallons / 2.0,
                    FuelSystemTankQuantity2 = usableFuelGal / 2.0,
                    FuelSystemTankCapacity1 = (TankCapacityUsableGallons + UnusableFuelGallons) / 2.0,
                    FuelSystemTankCapacity2 = (TankCapacityUsableGallons + UnusableFuelGallons) / 2.0
                };

                var weight = new SimWeightState
                {
                    PayloadStation1 = Station1WeightLbs,
                    PayloadStation2 = Station2WeightLbs,
                    FuelTotalGallonsEx1 = totalFuelGal,
                    FuelTotalWeightEx1 = fuelWeightLbs
                };

                var integrity = new SimIntegrityState();

                var tel = new SimTelemetry
                {
                    Title = s.Title,
                    Latitude = lat,
                    Longitude = lon,
                    Altitude = p.AltitudeFt,
                    GroundSpeed = p.GroundSpeedKt,
                    Airspeed = p.AirspeedKt,
                    VerticalSpeed = p.VerticalSpeedFpm,
                    OnGround = p.OnGround ? 1.0 : 0.0,
                    EngineRunning = p.EngineRunning ? 1.0 : 0.0,
                    ParkingBrake = p.ParkingBrake ? 1.0 : 0.0,
                    EngineType = 0.0,
                    FuelTotalGallons = usableFuelGal,
                    FuelTotalCapacity = TankCapacityUsableGallons,
                    FuelWeightLbs = usableFuelGal * FuelLbsPerGallon,
                    MaxGrossWeightLbs = MaxGrossWeightLbs,
                    TotalWeightLbs = EmptyWeightLbs + Station1WeightLbs + Station2WeightLbs + fuelWeightLbs,
                    EmptyWeightLbs = EmptyWeightLbs,
                    UnusableFuelGallons = UnusableFuelGallons,
                    FuelWeightPerGallon = FuelLbsPerGallon,
                    GForce = 1.0,
                    PlanePitch = p.PitchDeg,
                    PlaneBank = 0.0,
                    PlaneHeading = headingDeg,
                    PlaneHeadingTrue = headingDeg,
                    VelocityBodyY = p.VelocityBodyY,
                    EngineRPM = p.Rpm,
                    EngineCHT = p.EngineRunning ? 160.0 : 25.0,
                    EngineOilTemp = p.EngineRunning ? 85.0 : 25.0,
                    EngineOilPressure = p.EngineRunning ? 65.0 : 0.0,
                    OilLeakedPercent = 100.0,
                    AmbientTemperature = 20.0,
                    AmbientVisibility = 10000.0,
                    DensityAltitude = p.AltitudeFt,
                    ThrottlePercent = p.EngineRunning ? (p.OnGround ? 25.0 : 75.0) : 0.0,
                    MixturePercent = p.EngineRunning ? 100.0 : 0.0,
                    SimulationRate = 1.0,
                    LeftMagneto = p.EngineRunning ? 1.0 : 0.0,
                    RightMagneto = p.EngineRunning ? 1.0 : 0.0,
                    MasterAlternator = p.EngineRunning ? 1.0 : 0.0,
                    RealismCrashDetection = 1.0,
                    Realism = 100.0,
                    LightLanding = p.LightLanding ? 1.0 : 0.0,
                    LightTaxi = p.LightTaxi ? 1.0 : 0.0
                };

                inputs.Add(new SimInputEntry(t, "fuel", JsonSerializer.SerializeToElement(fuel, JsonOpts)) { Utc = utc });
                inputs.Add(new SimInputEntry(t, "weight", JsonSerializer.SerializeToElement(weight, JsonOpts)) { Utc = utc });
                inputs.Add(new SimInputEntry(t, "integrity", JsonSerializer.SerializeToElement(integrity, JsonOpts)) { Utc = utc });
                inputs.Add(new SimInputEntry(t, "tel", JsonSerializer.SerializeToElement(tel, JsonOpts)) { Utc = utc });

                var sensorValues = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                {
                    ["ctx-simulation-rate"] = 1.0,
                    ["ctx-sim-on-ground"] = p.OnGround ? 1.0 : 0.0,
                    ["ground-velocity"] = p.GroundSpeedKt,
                    ["af-airspeed-indicated"] = p.AirspeedKt,
                    ["eng-rpm:1"] = p.Rpm,
                    ["eng-combustion:1"] = p.EngineRunning ? 1.0 : 0.0,
                    ["brake-parking-position"] = p.ParkingBrake ? 1.0 : 0.0
                };
                frames.Add(new SensorFrame(sensorValues, utc, 1.0));
            }

            return (inputs, frames);
        }

        private static double CalculateBearingDeg(double lat1, double lon1, double lat2, double lon2)
        {
            double phi1 = lat1 * Math.PI / 180.0;
            double phi2 = lat2 * Math.PI / 180.0;
            double dLon = (lon2 - lon1) * Math.PI / 180.0;

            double y = Math.Sin(dLon) * Math.Cos(phi2);
            double x = Math.Cos(phi1) * Math.Sin(phi2) - Math.Sin(phi1) * Math.Cos(phi2) * Math.Cos(dLon);
            double bearing = Math.Atan2(y, x) * 180.0 / Math.PI;
            return (bearing + 360.0) % 360.0;
        }
    }
}
