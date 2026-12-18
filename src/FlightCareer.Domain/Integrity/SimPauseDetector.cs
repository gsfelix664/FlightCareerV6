using System;

namespace FlightCareer.Domain.Integrity
{
    /// <summary>
    /// Detecta pausa do simulador combinando o evento nativo Pause_EX1, a heurística legada
    /// de motor ligado com GS/RPM zerados e a detecção de telemetria congelada durante o voo.
    /// </summary>
    public sealed class SimPauseDetector
    {
        private const double Epsilon = 1e-6;
        private const int MinFrozenTicks = 3;
        private const double MinFrozenSeconds = 2.5;

        private bool _hasSample;
        private double _lastRpm;
        private double _lastAirspeed;
        private double _lastGroundSpeed;
        private double _lastLatitude;
        private double _lastLongitude;
        private double _lastAltitude;
        private int _frozenTicks;
        private double _frozenSeconds;

        public bool IsFrozen { get; private set; }

        public void Reset()
        {
            _hasSample = false;
            _frozenTicks = 0;
            _frozenSeconds = 0.0;
            IsFrozen = false;
        }

        public bool Update(
            bool simPausedEvent,
            bool onGround,
            bool isEngineRunning,
            double engineRpm,
            double airspeed,
            double groundSpeed,
            double latitude,
            double longitude,
            double altitude,
            double wallDtSeconds)
        {
            bool movingOrRunning = !onGround || groundSpeed > 2.0 || engineRpm > 100.0;

            if (_hasSample && movingOrRunning &&
                Math.Abs(engineRpm - _lastRpm) <= Epsilon &&
                Math.Abs(airspeed - _lastAirspeed) <= Epsilon &&
                Math.Abs(groundSpeed - _lastGroundSpeed) <= Epsilon &&
                Math.Abs(latitude - _lastLatitude) <= Epsilon &&
                Math.Abs(longitude - _lastLongitude) <= Epsilon &&
                Math.Abs(altitude - _lastAltitude) <= Epsilon)
            {
                _frozenTicks++;
                _frozenSeconds += Math.Max(0.0, wallDtSeconds);
                if (_frozenTicks >= MinFrozenTicks && _frozenSeconds >= MinFrozenSeconds)
                {
                    IsFrozen = true;
                }
            }
            else
            {
                _frozenTicks = 0;
                _frozenSeconds = 0.0;
                IsFrozen = false;
            }

            _hasSample = true;
            _lastRpm = engineRpm;
            _lastAirspeed = airspeed;
            _lastGroundSpeed = groundSpeed;
            _lastLatitude = latitude;
            _lastLongitude = longitude;
            _lastAltitude = altitude;

            bool legacyPaused = isEngineRunning && groundSpeed == 0.0 && engineRpm == 0.0;
            return simPausedEvent || legacyPaused || IsFrozen;
        }
    }
}
