using System;
using System.Collections.Generic;

namespace FlightCareer.TestPilot.Scenarios.Mutations
{
    public enum WeatherPresetKind
    {
        Claro,
        Vento,
        Chuva,
        Neve,
        Gelo,
        Nevoeiro
    }

    public enum WeatherCloudMode
    {
        None,
        AirborneBlocks,
        CruiseBlocks,
        FogTakeoffAndApproach
    }

    public sealed record WeatherPresetSpec(
        WeatherPresetKind Kind,
        string Name,
        double WindMinKt,
        double WindMaxKt,
        bool HasGusts,
        double GustIntervalMinSec,
        double GustIntervalMaxSec,
        double GustDeltaMinKt,
        double GustDeltaMaxKt,
        double PrecipState,
        double GroundSurfaceCondition,
        double? TempMinC,
        double? TempMaxC,
        double? VisMinM,
        double? VisMaxM,
        WeatherCloudMode CloudMode,
        double CloudFractionMin,
        double CloudFractionMax,
        double FogPostTakeoffSeconds,
        double FogPreLandingSeconds,
        bool HasIcing,
        double IceCeilingMinPct,
        double IceCeilingMaxPct,
        double IceClimbRatePctPerMin,
        double IceMeltRatePctPerMin);

    /// <summary>
    /// Presets e faixas nomeadas para a mutação de clima (<c>weather</c>).
    /// Valores de precipitação e condição de superfície seguem o SDK do MSFS 2024.
    /// </summary>
    public static class WeatherPresets
    {
        // SDK MSFS 2024: AMBIENT PRECIP STATE (bitmask: 2 = None, 4 = Rain, 8 = Snow)
        public const double PrecipNone = 2.0;
        public const double PrecipRain = 4.0;
        public const double PrecipSnow = 8.0;

        // SDK MSFS 2024: SURFACE CONDITION (0 = Normal, 1 = Wet, 2 = Icy, 3 = Snow)
        public const double SurfaceNormal = 0.0;
        public const double SurfaceWet = 1.0;
        public const double SurfaceIcy = 2.0;
        public const double SurfaceSnow = 3.0;

        // Ventos e rajadas
        public const double ClaroWindMinKt = 0.0;
        public const double ClaroWindMaxKt = 6.0;
        public const double VentoWindMinKt = 18.0;
        public const double VentoWindMaxKt = 35.0;
        public const double ChuvaWindMinKt = 8.0;
        public const double ChuvaWindMaxKt = 20.0;
        public const double NeveWindMinKt = 5.0;
        public const double NeveWindMaxKt = 15.0;
        public const double GeloWindMinKt = 5.0;
        public const double GeloWindMaxKt = 15.0;
        public const double NevoeiroWindMinKt = 0.0;
        public const double NevoeiroWindMaxKt = 6.0;

        public const double GustIntervalMinSec = 3.0;
        public const double GustIntervalMaxSec = 8.0;
        public const double GustDeltaMinKt = 4.0;
        public const double GustDeltaMaxKt = 10.0;

        // Temperaturas (°C)
        public const double NeveTempMinC = -15.0;
        public const double NeveTempMaxC = -2.0;
        public const double GeloTempMinC = -8.0;
        public const double GeloTempMaxC = 0.0;

        // Visibilidade (m)
        public const double ClaroVisMinM = 20000.0;
        public const double ClaroVisMaxM = 60000.0;
        public const double ChuvaVisMinM = 2000.0;
        public const double ChuvaVisMaxM = 8000.0;
        public const double NeveVisMinM = 800.0;
        public const double NeveVisMaxM = 4000.0;
        public const double GeloVisMinM = 3000.0;
        public const double GeloVisMaxM = 10000.0;
        public const double NevoeiroVisMinM = 200.0;
        public const double NevoeiroVisMaxM = 1500.0;

        // Nuvens e nevoeiro
        public const double CloudFractionMin = 0.30;
        public const double CloudFractionMax = 0.60;
        public const double FogPostTakeoffSec = 120.0;
        public const double FogPreLandingSec = 300.0;

        // Gelo estrutural / pitot
        public const double IceCeilingMinPct = 10.0;
        public const double IceCeilingMaxPct = 40.0;
        public const double IceClimbRatePctPerMin = 1.0;
        public const double IceMeltRatePctPerMin = 0.5;

        public static IReadOnlyList<WeatherPresetKind> AllKinds { get; } = new[]
        {
            WeatherPresetKind.Claro,
            WeatherPresetKind.Vento,
            WeatherPresetKind.Chuva,
            WeatherPresetKind.Neve,
            WeatherPresetKind.Gelo,
            WeatherPresetKind.Nevoeiro
        };

        private static readonly IReadOnlyDictionary<WeatherPresetKind, WeatherPresetSpec> Specs =
            new Dictionary<WeatherPresetKind, WeatherPresetSpec>
            {
                [WeatherPresetKind.Claro] = new WeatherPresetSpec(
                    Kind: WeatherPresetKind.Claro,
                    Name: "claro",
                    WindMinKt: ClaroWindMinKt,
                    WindMaxKt: ClaroWindMaxKt,
                    HasGusts: false,
                    GustIntervalMinSec: 0.0,
                    GustIntervalMaxSec: 0.0,
                    GustDeltaMinKt: 0.0,
                    GustDeltaMaxKt: 0.0,
                    PrecipState: PrecipNone,
                    GroundSurfaceCondition: SurfaceNormal,
                    TempMinC: null,
                    TempMaxC: null,
                    VisMinM: ClaroVisMinM,
                    VisMaxM: ClaroVisMaxM,
                    CloudMode: WeatherCloudMode.None,
                    CloudFractionMin: 0.0,
                    CloudFractionMax: 0.0,
                    FogPostTakeoffSeconds: 0.0,
                    FogPreLandingSeconds: 0.0,
                    HasIcing: false,
                    IceCeilingMinPct: 0.0,
                    IceCeilingMaxPct: 0.0,
                    IceClimbRatePctPerMin: 0.0,
                    IceMeltRatePctPerMin: 0.0),

                [WeatherPresetKind.Vento] = new WeatherPresetSpec(
                    Kind: WeatherPresetKind.Vento,
                    Name: "vento",
                    WindMinKt: VentoWindMinKt,
                    WindMaxKt: VentoWindMaxKt,
                    HasGusts: true,
                    GustIntervalMinSec: GustIntervalMinSec,
                    GustIntervalMaxSec: GustIntervalMaxSec,
                    GustDeltaMinKt: GustDeltaMinKt,
                    GustDeltaMaxKt: GustDeltaMaxKt,
                    PrecipState: PrecipNone,
                    GroundSurfaceCondition: SurfaceNormal,
                    TempMinC: null,
                    TempMaxC: null,
                    VisMinM: null,
                    VisMaxM: null,
                    CloudMode: WeatherCloudMode.None,
                    CloudFractionMin: 0.0,
                    CloudFractionMax: 0.0,
                    FogPostTakeoffSeconds: 0.0,
                    FogPreLandingSeconds: 0.0,
                    HasIcing: false,
                    IceCeilingMinPct: 0.0,
                    IceCeilingMaxPct: 0.0,
                    IceClimbRatePctPerMin: 0.0,
                    IceMeltRatePctPerMin: 0.0),

                [WeatherPresetKind.Chuva] = new WeatherPresetSpec(
                    Kind: WeatherPresetKind.Chuva,
                    Name: "chuva",
                    WindMinKt: ChuvaWindMinKt,
                    WindMaxKt: ChuvaWindMaxKt,
                    HasGusts: false,
                    GustIntervalMinSec: 0.0,
                    GustIntervalMaxSec: 0.0,
                    GustDeltaMinKt: 0.0,
                    GustDeltaMaxKt: 0.0,
                    PrecipState: PrecipRain,
                    GroundSurfaceCondition: SurfaceWet,
                    TempMinC: null,
                    TempMaxC: null,
                    VisMinM: ChuvaVisMinM,
                    VisMaxM: ChuvaVisMaxM,
                    CloudMode: WeatherCloudMode.AirborneBlocks,
                    CloudFractionMin: CloudFractionMin,
                    CloudFractionMax: CloudFractionMax,
                    FogPostTakeoffSeconds: 0.0,
                    FogPreLandingSeconds: 0.0,
                    HasIcing: false,
                    IceCeilingMinPct: 0.0,
                    IceCeilingMaxPct: 0.0,
                    IceClimbRatePctPerMin: 0.0,
                    IceMeltRatePctPerMin: 0.0),

                [WeatherPresetKind.Neve] = new WeatherPresetSpec(
                    Kind: WeatherPresetKind.Neve,
                    Name: "neve",
                    WindMinKt: NeveWindMinKt,
                    WindMaxKt: NeveWindMaxKt,
                    HasGusts: false,
                    GustIntervalMinSec: 0.0,
                    GustIntervalMaxSec: 0.0,
                    GustDeltaMinKt: 0.0,
                    GustDeltaMaxKt: 0.0,
                    PrecipState: PrecipSnow,
                    GroundSurfaceCondition: SurfaceSnow,
                    TempMinC: NeveTempMinC,
                    TempMaxC: NeveTempMaxC,
                    VisMinM: NeveVisMinM,
                    VisMaxM: NeveVisMaxM,
                    CloudMode: WeatherCloudMode.AirborneBlocks,
                    CloudFractionMin: CloudFractionMin,
                    CloudFractionMax: CloudFractionMax,
                    FogPostTakeoffSeconds: 0.0,
                    FogPreLandingSeconds: 0.0,
                    HasIcing: false,
                    IceCeilingMinPct: 0.0,
                    IceCeilingMaxPct: 0.0,
                    IceClimbRatePctPerMin: 0.0,
                    IceMeltRatePctPerMin: 0.0),

                [WeatherPresetKind.Gelo] = new WeatherPresetSpec(
                    Kind: WeatherPresetKind.Gelo,
                    Name: "gelo",
                    WindMinKt: GeloWindMinKt,
                    WindMaxKt: GeloWindMaxKt,
                    HasGusts: false,
                    GustIntervalMinSec: 0.0,
                    GustIntervalMaxSec: 0.0,
                    GustDeltaMinKt: 0.0,
                    GustDeltaMaxKt: 0.0,
                    PrecipState: PrecipNone,
                    GroundSurfaceCondition: SurfaceIcy,
                    TempMinC: GeloTempMinC,
                    TempMaxC: GeloTempMaxC,
                    VisMinM: GeloVisMinM,
                    VisMaxM: GeloVisMaxM,
                    CloudMode: WeatherCloudMode.CruiseBlocks,
                    CloudFractionMin: CloudFractionMin,
                    CloudFractionMax: CloudFractionMax,
                    FogPostTakeoffSeconds: 0.0,
                    FogPreLandingSeconds: 0.0,
                    HasIcing: true,
                    IceCeilingMinPct: IceCeilingMinPct,
                    IceCeilingMaxPct: IceCeilingMaxPct,
                    IceClimbRatePctPerMin: IceClimbRatePctPerMin,
                    IceMeltRatePctPerMin: IceMeltRatePctPerMin),

                [WeatherPresetKind.Nevoeiro] = new WeatherPresetSpec(
                    Kind: WeatherPresetKind.Nevoeiro,
                    Name: "nevoeiro",
                    WindMinKt: NevoeiroWindMinKt,
                    WindMaxKt: NevoeiroWindMaxKt,
                    HasGusts: false,
                    GustIntervalMinSec: 0.0,
                    GustIntervalMaxSec: 0.0,
                    GustDeltaMinKt: 0.0,
                    GustDeltaMaxKt: 0.0,
                    PrecipState: PrecipNone,
                    GroundSurfaceCondition: SurfaceWet,
                    TempMinC: null,
                    TempMaxC: null,
                    VisMinM: NevoeiroVisMinM,
                    VisMaxM: NevoeiroVisMaxM,
                    CloudMode: WeatherCloudMode.FogTakeoffAndApproach,
                    CloudFractionMin: 0.0,
                    CloudFractionMax: 0.0,
                    FogPostTakeoffSeconds: FogPostTakeoffSec,
                    FogPreLandingSeconds: FogPreLandingSec,
                    HasIcing: false,
                    IceCeilingMinPct: 0.0,
                    IceCeilingMaxPct: 0.0,
                    IceClimbRatePctPerMin: 0.0,
                    IceMeltRatePctPerMin: 0.0)
            };

        public static bool TryParse(string? name, out WeatherPresetKind kind)
        {
            switch (name?.Trim().ToLowerInvariant())
            {
                case "claro":
                    kind = WeatherPresetKind.Claro;
                    return true;
                case "vento":
                    kind = WeatherPresetKind.Vento;
                    return true;
                case "chuva":
                    kind = WeatherPresetKind.Chuva;
                    return true;
                case "neve":
                    kind = WeatherPresetKind.Neve;
                    return true;
                case "gelo":
                    kind = WeatherPresetKind.Gelo;
                    return true;
                case "nevoeiro":
                    kind = WeatherPresetKind.Nevoeiro;
                    return true;
                default:
                    kind = default;
                    return false;
            }
        }

        public static WeatherPresetSpec Get(WeatherPresetKind kind) => Specs[kind];
    }
}
