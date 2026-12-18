using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Sensors.Probe.Circuits
{
    public sealed record CircuitType(
        int Number,
        string SdkName,
        string MapKey,
        IReadOnlyList<string> EvidenceSimVars);

    public static class CircuitTypeCatalog
    {
        public static IReadOnlyList<CircuitType> All { get; } = new CircuitType[]
        {
            new(2,  "GENERAL_PANEL",             "generalPanel",           new[] { "CIRCUIT GENERAL PANEL ON" }),
            new(3,  "FLAP_MOTOR",                "flapMotor",              new[] { "CIRCUIT FLAP MOTOR ON", "BREAKER FLAP" }),
            new(4,  "GEAR_MOTOR",                "gearMotor",              new[] { "CIRCUIT GEAR MOTOR ON" }),
            new(5,  "AUTOPILOT",                 "autopilot",              new[] { "CIRCUIT AUTOPILOT ON", "BREAKER AUTOPILOT" }),
            new(6,  "AVIONICS",                  "avionics",               new[] { "CIRCUIT AVIONICS ON", "BREAKER AVNBUS1", "BREAKER AVNBUS2" }),
            new(7,  "PITOT_HEAT",                "pitotHeat",              new[] { "CIRCUIT PITOT HEAT ON" }),
            new(8,  "PROP_SYNC",                 "propSync",               new[] { "CIRCUIT PROP SYNC ON" }),
            new(9,  "AUTO_FEATHER",              "autoFeather",            new[] { "CIRCUIT AUTO FEATHER ON" }),
            new(10, "AUTO_BRAKES",               "autoBrakes",             new[] { "CIRCUIT AUTO BRAKES ON" }),
            new(11, "STANDBY_VACUUM",            "standbyVacuum",          new[] { "CIRCUIT STANDBY VACUUM ON" }),
            new(12, "MARKER_BEACON",             "markerBeacon",           new[] { "CIRCUIT MARKER BEACON ON" }),
            new(13, "GEAR_WARNING",              "gearWarning",            new[] { "CIRCUIT GEAR WARNING ON" }),
            new(14, "HYDRAULIC_PUMP",            "hydraulicPump",          new[] { "CIRCUIT HYDRAULIC PUMP ON" }),
            new(15, "HYDRAULIC_VALVE",           "hydraulicValve",         new[] { "CIRCUIT HYDRAULIC VALVE ON" }),
            new(16, "FUEL_PUMP",                 "fuelPump",               Array.Empty<string>()),
            new(17, "FUEL_TRANSFER_PUMP",        "fuelTransferPump",       Array.Empty<string>()),
            new(18, "PROP_DEICE",                "propDeice",              Array.Empty<string>()),
            new(19, "STARTER",                   "starter",                Array.Empty<string>()),
            new(20, "LIGHT_NAV",                 "navLight",               new[] { "LIGHT NAV ON" }),
            new(21, "LIGHT_BEACON",              "beacon",                 new[] { "LIGHT BEACON ON" }),
            new(22, "LIGHT_LANDING",             "landingLight",           new[] { "LIGHT LANDING ON" }),
            new(23, "LIGHT_TAXI",                "taxiLight",              new[] { "LIGHT TAXI ON" }),
            new(24, "LIGHT_STROBE",              "strobe",                 new[] { "LIGHT STROBE ON" }),
            new(25, "LIGHT_PANEL",               "panelLight",             new[] { "LIGHT PANEL ON" }),
            new(26, "LIGHT_RECOGNITION",         "recognitionLight",       new[] { "LIGHT RECOGNITION ON" }),
            new(27, "LIGHT_WING",                "wingLight",              new[] { "LIGHT WING ON" }),
            new(28, "LIGHT_LOGO",                "logoLight",              new[] { "LIGHT LOGO ON" }),
            new(29, "LIGHT_CABIN",               "cabinLight",             new[] { "LIGHT CABIN ON" }),
            // Grafia exata do SDK / simvar_probe_list.csv ("PEDESTRAL")
            new(30, "LIGHT_PEDESTAL",            "pedestalLight",          new[] { "LIGHT PEDESTRAL ON" }),
            new(31, "LIGHT_GLARESHIELD",         "glareshieldLight",       new[] { "LIGHT GLARESHIELD ON" }),
            new(32, "DIRECTIONAL_GYRO",          "directionalGyro",        Array.Empty<string>()),
            new(33, "DIRECTIONAL_GYRO_SLAVING",  "directionalGyroSlaving", Array.Empty<string>()),
            new(34, "NAV",                       "nav",                    new[] { "CIRCUIT NAV ON" }),
            new(35, "COM",                       "com",                    new[] { "CIRCUIT COM ON" }),
            new(36, "PFD",                       "pfd",                    Array.Empty<string>()),
            new(37, "MFD",                       "mfd",                    Array.Empty<string>()),
            new(38, "ADC_AHRS",                  "adcAhrs",                Array.Empty<string>()),
            new(39, "FIS",                       "fis",                    Array.Empty<string>()),
            new(40, "ADF_DME",                   "adfDme",                 new[] { "BREAKER ADF" }),
            new(41, "XPNDR",                     "transponder",            new[] { "CIRCUIT TRANSPONDER ON", "BREAKER XPNDR" }),
            new(42, "TURN_COORDINATOR",          "turnCoordinator",        new[] { "BREAKER TURNCOORD" }),
            new(43, "AUDIO",                     "audio",                  Array.Empty<string>()),
            new(44, "AVNFAN",                    "avnFan",                 new[] { "BREAKER AVNFAN" }),
            new(45, "GPS",                       "gps",                    new[] { "BREAKER GPS" }),
            new(46, "INST",                      "inst",                   new[] { "BREAKER INST" }),
            new(47, "INST_LIGHTS",               "instLights",             new[] { "BREAKER INSTLTS" }),
            new(48, "ALTFLD",                    "altFld",                 new[] { "BREAKER ALTFLD" }),
            new(49, "WARN",                      "warn",                   new[] { "BREAKER WARN" }),
            new(50, "LTS_PWR",                   "ltsPwr",                 new[] { "BREAKER LTS PWR" }),
            new(51, "ATTITUDE_INDICATOR",        "attitudeIndicator",      Array.Empty<string>()),
            new(52, "STALL_WARNING",             "stallWarning",           new[] { "CIRCUIT STALL WARNING ON" }),
            new(53, "APU_STARTER",               "apuStarter",             Array.Empty<string>()),
            new(54, "FUEL_VALVE",                "fuelValve",              Array.Empty<string>()),
            new(55, "WING_FOLD",                 "wingFold",               Array.Empty<string>()),
            new(56, "ELECTRIC_ENGINE",           "electricEngine",         new[] { "CIRCUIT ELECTRIC ENGINE ON" }),
            new(57, "PNEUMATICS_VALVE",          "pneumaticsValve",        Array.Empty<string>()),
            new(58, "PNEUMATICS_PACK",           "pneumaticsPack",         Array.Empty<string>()),
            new(59, "CABIN_SIGNAL_GO",           "cabinSignalGo",          new[] { "CIRCUIT CABIN SIGNAL GO" }),
            new(60, "CABIN_SIGNAL_STANDBY",      "cabinSignalStandby",     new[] { "CIRCUIT CABIN SIGNAL STANDBY" }),
            new(61, "CABIN_SIGNAL_STOP",         "cabinSignalStop",        new[] { "CIRCUIT CABIN SIGNAL STOP" }),
            new(62, "LIQUID_DROPPING_DOOR",      "liquidDroppingDoor",     Array.Empty<string>()),
            new(63, "LIQUID_DROPPING_SCOOP",     "liquidDroppingScoop",    Array.Empty<string>()),
            new(64, "ROTOR_BRAKE",               "rotorBrake",             new[] { "CIRCUIT ROTOR BRAKE ON" }),
            new(65, "HOIST",                     "hoist",                  new[] { "CIRCUIT HOIST ON" }),
            new(66, "SLING",                     "sling",                  new[] { "CIRCUIT SLING ON" }),
            new(67, "PNEUMATICS_FAN",            "pneumaticsFan",          Array.Empty<string>()),
            new(68, "ROTOR_CLUTCH",              "rotorClutch",            Array.Empty<string>()),
            new(69, "INTERACTIVE_POINT",         "interactivePoint",       Array.Empty<string>()),
            new(70, "DEICE",                     "deice",                  Array.Empty<string>())
        };

        public static IReadOnlyDictionary<int, CircuitType> ByNumber { get; }
        public static IReadOnlyDictionary<string, CircuitType> ByMapKey { get; }
        public static IReadOnlyDictionary<string, CircuitType> ByEvidenceSimVar { get; }

        public static IReadOnlySet<string> UnindexedEvidenceSimVars { get; } =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "BREAKER AVNBUS1",
                "BREAKER AVNBUS2"
            };

        static CircuitTypeCatalog()
        {
            var byNumber = new Dictionary<int, CircuitType>();
            var byMapKey = new Dictionary<string, CircuitType>(StringComparer.OrdinalIgnoreCase);
            var byEvidence = new Dictionary<string, CircuitType>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in All)
            {
                byNumber[item.Number] = item;
                byMapKey[item.MapKey] = item;
                foreach (var simVar in item.EvidenceSimVars)
                {
                    byEvidence[simVar] = item;
                }
            }

            ByNumber = byNumber;
            ByMapKey = byMapKey;
            ByEvidenceSimVar = byEvidence;
        }

        public static bool TryResolveEvidenceSlot(
            string slotName,
            out CircuitType? circuitType,
            out int? localIndex,
            out bool isBreakerSimVar)
        {
            circuitType = null;
            localIndex = null;
            isBreakerSimVar = false;

            if (string.IsNullOrWhiteSpace(slotName))
            {
                return false;
            }

            string trimmed = slotName.Trim();
            string baseName = trimmed;

            int colonIdx = trimmed.LastIndexOf(':');
            if (colonIdx > 0 && colonIdx < trimmed.Length - 1)
            {
                string indexPart = trimmed[(colonIdx + 1)..];
                if (int.TryParse(indexPart, out int parsedIdx) && parsedIdx >= 0)
                {
                    baseName = trimmed[..colonIdx];
                    localIndex = parsedIdx >= 1 ? parsedIdx : null;
                }
            }

            if (!ByEvidenceSimVar.TryGetValue(baseName, out var found))
            {
                return false;
            }

            circuitType = found;
            isBreakerSimVar = baseName.StartsWith("BREAKER ", StringComparison.OrdinalIgnoreCase);
            return true;
        }

        public static IReadOnlyList<string> BuildEvidenceSlotNames(int maxLocalIndex = 4)
        {
            var slots = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var type in All)
            {
                foreach (var simVar in type.EvidenceSimVars)
                {
                    if (UnindexedEvidenceSimVars.Contains(simVar))
                    {
                        if (seen.Add(simVar))
                        {
                            slots.Add(simVar);
                        }
                    }
                    else
                    {
                        for (int k = 0; k <= maxLocalIndex; k++)
                        {
                            string slot = $"{simVar}:{k}";
                            if (seen.Add(slot))
                            {
                                slots.Add(slot);
                            }
                        }
                    }
                }
            }

            return slots;
        }
    }
}
