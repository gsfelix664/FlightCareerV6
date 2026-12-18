using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace FlightCareer.Domain.Airports.Sim
{
    /// <summary>
    /// Ordem exata dos campos registrados via SimConnect_AddToFacilityDefinition.
    /// </summary>
    public static class SimFacilityDefinition
    {
        public static readonly IReadOnlyList<string> Fields = new[]
        {
            "OPEN AIRPORT",
            "ICAO",
            "REGION",
            "LATITUDE",
            "LONGITUDE",
            "ALTITUDE",
            "NAME64",
            "TOWER_LATITUDE",
            "TOWER_LONGITUDE",
            "N_APPROACHES",
            "N_JETWAYS",
            "OPEN RUNWAY",
            "LENGTH",
            "WIDTH",
            "SURFACE",
            "PRIMARY_ILS_ICAO",
            "SECONDARY_ILS_ICAO",
            "OPEN PRIMARY_APPROACH_LIGHTS",
            "SYSTEM",
            "HAS_END_LIGHTS",
            "HAS_REIL_LIGHTS",
            "HAS_TOUCHDOWN_LIGHTS",
            "CLOSE PRIMARY_APPROACH_LIGHTS",
            "OPEN SECONDARY_APPROACH_LIGHTS",
            "SYSTEM",
            "HAS_END_LIGHTS",
            "HAS_REIL_LIGHTS",
            "HAS_TOUCHDOWN_LIGHTS",
            "CLOSE SECONDARY_APPROACH_LIGHTS",
            "CLOSE RUNWAY",
            "CLOSE AIRPORT"
        };
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    public struct SimFacilityAirportData
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 8)]
        public string Icao;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 8)]
        public string Region;

        public double Latitude;
        public double Longitude;
        public double Altitude;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string Name64;

        public double TowerLatitude;
        public double TowerLongitude;
        public int NApproaches;
        public int NJetways;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    public struct SimFacilityRunwayData
    {
        public float Length;
        public float Width;
        public int Surface;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 8)]
        public string PrimaryIlsIcao;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 8)]
        public string SecondaryIlsIcao;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 1)]
    public struct SimFacilityApproachLightsData
    {
        public int System;
        public int HasEndLights;
        public int HasReilLights;
        public int HasTouchdownLights;
    }
}
