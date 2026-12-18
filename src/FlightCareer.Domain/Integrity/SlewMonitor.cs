using System;
using System.Globalization;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Utils;

namespace FlightCareer.Domain.Integrity
{
    /// <summary>
    /// Veredito retornado pela avaliação periódica de slew e integridade.
    /// </summary>
    public record SlewVerdict(
        bool Allowed,
        double GroundSlewMeters,
        bool Invalidated,
        string? Reason = null)
    {
        public bool UsageCompleted { get; init; }
        public double UsageMeters { get; init; }
        /// <summary>Maior altura (ft) acima do solo de partida no uso encerrado.</summary>
        public double UsageMaxHeightFt { get; init; }
    }

    /// <summary>
    /// Monitora o uso do modo slew e congelamentos durante o voo da carreira.
    /// Slew é tolerado só para pequenos ajustes no solo, antes da decolagem ou depois do pouso: começa no solo, dentro do
    /// aeródromo, com distância acumulada e altura curtas (<see cref="SlewSettings"/>). Ligado em voo ou acima dos limites, invalida.
    /// </summary>
    public class SlewMonitor
    {
        /// <summary>Pacotes (~1 s) no ar ainda aceitos no início: a flag de slew chega até um pacote depois da telemetria.</summary>
        private const int FlagLagSamples = 2;
        /// <summary>Pacotes (~1 s) seguidos no ar, sem slew, que caracterizam voo: o próximo solo ganha um limite novo.</summary>
        private const int RealFlightSamples = 10;

        private readonly SlewSettings _settings;
        private double _totalGroundSlewMeters;
        private double _currentUsageMeters;
        private double _currentMaxHeightFt;
        private bool _wasSlewActive;
        private int _airborneSamples;
        private double? _lastLat;
        private double? _lastLon;
        private double? _groundAltitudeFt;
        private bool _isInvalidated;
        private string? _invalidationReason;

        /// <summary>Distância por slew acumulada desde o último voo (m).</summary>
        public double TotalGroundSlewMeters => _totalGroundSlewMeters;
        public bool IsInvalidated => _isInvalidated;
        public string? InvalidationReason => _invalidationReason;

        public SlewMonitor(SlewSettings? settings = null)
        {
            _settings = settings ?? new SlewSettings();
        }

        /// <summary>
        /// Avalia um pacote de telemetria. <paramref name="insideAerodrome"/> só importa com o slew ativo.
        /// </summary>
        public SlewVerdict Update(bool slewActive, bool onGround, bool insideAerodrome, double latDeg, double lonDeg, double altitudeFt)
        {
            if (_isInvalidated) return Current();
            if (PositionJumpDetector.IsInvalidPosition(latDeg, lonDeg) || !double.IsFinite(altitudeFt)) return Current();

            bool starting = slewActive && !_wasSlewActive;
            bool ending = !slewActive && _wasSlewActive;

            if (starting)
            {
                _currentUsageMeters = 0.0;
                _currentMaxHeightFt = 0.0;
                if (!onGround && (_airborneSamples > FlagLagSamples || _groundAltitudeFt == null))
                {
                    return Invalidate("slew ligado em voo");
                }
            }

            // Inclui o trecho entre o último pacote sem slew e o primeiro com slew (e o inverso): a flag pode atrasar
            if ((slewActive || ending) && _lastLat.HasValue && _lastLon.HasValue)
            {
                double dist = LocationUtils.CalculateDistanceMeters(_lastLat.Value, _lastLon.Value, latDeg, lonDeg);
                _totalGroundSlewMeters += dist;
                _currentUsageMeters += dist;
            }

            if (onGround) _groundAltitudeFt = altitudeFt;
            _lastLat = latDeg;
            _lastLon = lonDeg;
            _wasSlewActive = slewActive;

            if (slewActive || ending)
            {
                double heightFt = altitudeFt - (_groundAltitudeFt ?? altitudeFt);
                _currentMaxHeightFt = Math.Max(_currentMaxHeightFt, heightFt);

                if (_totalGroundSlewMeters > _settings.MaxDistanceMeters)
                {
                    return Invalidate(string.Create(CultureInfo.InvariantCulture,
                        $"slew por {_totalGroundSlewMeters / 1852.0:F2} NM (limite {_settings.MaxDistanceMeters / 1852.0:F2} NM)"));
                }
                if (heightFt > _settings.MaxHeightFt)
                {
                    return Invalidate(string.Create(CultureInfo.InvariantCulture,
                        $"slew a {heightFt:F0} ft do solo (limite {_settings.MaxHeightFt:F0} ft)"));
                }
                if (slewActive && !insideAerodrome)
                {
                    return Invalidate("slew fora do aeródromo");
                }
            }

            if (slewActive)
            {
                _airborneSamples = 0;
                return Current();
            }

            _airborneSamples = onGround ? 0 : _airborneSamples + 1;
            if (_airborneSamples >= RealFlightSamples) _totalGroundSlewMeters = 0.0;

            return ending && (_currentUsageMeters > 0.0 || _currentMaxHeightFt > 0.0)
                ? Current() with { UsageCompleted = true, UsageMeters = _currentUsageMeters, UsageMaxHeightFt = _currentMaxHeightFt }
                : Current();
        }

        /// <summary>
        /// Avalia se há congelamento de altitude, atitude ou coordenadas ativado.
        /// No solo antes da decolagem é tolerado; no ar ou após a decolagem invalida o voo.
        /// </summary>
        public SlewVerdict CheckFreeze(bool altitudeFreeze, bool attitudeFreeze, bool latLonFreeze, bool onGround, bool hasTakenOff)
        {
            if (_isInvalidated) return Current();

            bool isFreezeActive = altitudeFreeze || attitudeFreeze || latLonFreeze;
            return isFreezeActive && (!onGround || hasTakenOff) ? Invalidate("congelamento") : Current();
        }

        private SlewVerdict Invalidate(string reason)
        {
            _isInvalidated = true;
            _invalidationReason = reason;
            return Current();
        }

        private SlewVerdict Current() => new(!_isInvalidated, _totalGroundSlewMeters, _isInvalidated, _invalidationReason);
    }
}
