using System;
using FlightCareer.Domain.Utils;

namespace FlightCareer.Domain.Integrity
{
    /// <summary>
    /// Veredito da verificação de salto de posição entre pacotes de telemetria.
    /// </summary>
    public record PositionJumpVerdict(bool Detected, double DistanceMeters, double AllowedMeters, double WallSeconds);

    /// <summary>
    /// Detecta saltos de posição impossíveis pela velocidade do avião sem slew ativo (ex.: teleporte pelo mapa).
    /// </summary>
    public class PositionJumpDetector
    {
        public const double KnotsToMetersPerSecond = 0.514444;
        public const double MinSpeedKnots = 30.0;
        public const double SpeedMargin = 2.0;
        public const double FixedToleranceMeters = 1000.0;

        private bool _hasReference;
        private double _refLat;
        private double _refLon;
        private double _refGroundSpeedKnots;

        /// <summary>
        /// Esquece a posição de referência armazenada.
        /// </summary>
        public void Reset()
        {
            _hasReference = false;
            _refLat = 0.0;
            _refLon = 0.0;
            _refGroundSpeedKnots = 0.0;
        }

        /// <summary>
        /// Avalia o deslocamento desde o pacote válido anterior considerando velocidade e taxa de simulação.
        /// </summary>
        public PositionJumpVerdict Update(
            double latDeg,
            double lonDeg,
            double groundSpeedKnots,
            double wallDtSeconds,
            double simulationRate,
            bool slewActive)
        {
            if (IsInvalidPosition(latDeg, lonDeg))
            {
                return new PositionJumpVerdict(false, 0.0, 0.0, wallDtSeconds);
            }

            if (slewActive)
            {
                Reset();
                return new PositionJumpVerdict(false, 0.0, 0.0, wallDtSeconds);
            }

            double currentGs = double.IsFinite(groundSpeedKnots) && groundSpeedKnots > 0.0 ? groundSpeedKnots : 0.0;

            if (!_hasReference)
            {
                _hasReference = true;
                _refLat = latDeg;
                _refLon = lonDeg;
                _refGroundSpeedKnots = currentGs;
                return new PositionJumpVerdict(false, 0.0, 0.0, wallDtSeconds);
            }

            double rate = double.IsFinite(simulationRate) && simulationRate > 1.0 ? simulationRate : 1.0;
            double dtWall = double.IsFinite(wallDtSeconds) && wallDtSeconds > 0.0 ? wallDtSeconds : 0.0;
            double dtSim = dtWall * rate;

            double speedKt = Math.Max(Math.Max(_refGroundSpeedKnots, currentGs), MinSpeedKnots);
            double allowed = speedKt * KnotsToMetersPerSecond * dtSim * SpeedMargin + FixedToleranceMeters;
            double distance = LocationUtils.CalculateDistanceMeters(_refLat, _refLon, latDeg, lonDeg);
            bool detected = distance > allowed;

            _refLat = latDeg;
            _refLon = lonDeg;
            _refGroundSpeedKnots = currentGs;

            return new PositionJumpVerdict(detected, distance, allowed, wallDtSeconds);
        }

        /// <summary>Posição não finita ou da tela de carregamento (0/0, 0/±90, polos).</summary>
        internal static bool IsInvalidPosition(double latDeg, double lonDeg) =>
            !double.IsFinite(latDeg) || !double.IsFinite(lonDeg) || IsLoadingScreenPosition(latDeg, lonDeg);

        private static bool IsLoadingScreenPosition(double latDeg, double lonDeg)
        {
            if (Math.Abs(latDeg) >= 89.9)
            {
                return true;
            }

            return Math.Abs(latDeg) < 0.001 &&
                   (Math.Abs(lonDeg) < 0.001 || Math.Abs(Math.Abs(lonDeg) - 90.0) < 0.01);
        }
    }
}
