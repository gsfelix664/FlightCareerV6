using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FlightCareer.Domain.Components
{
    /// <summary>
    /// Colisão com obstáculo detectada por parada brusca na leitura rápida (sem transição ar→solo).
    /// </summary>
    public sealed record ImpactEvent(
        double SpeedBeforeKnots,
        double SpeedAfterKnots,
        bool OnGround,
        double TimeSec,
        string Reason,
        IReadOnlyList<FastFlightSample> Trace);

    /// <summary>
    /// Detecta colisões por perda brusca de GroundSpeed em janela curta (ex.: árvore, prédio),
    /// filtrando freadas normais, falhas de sensor, saltos de tempo e pausas. Lógica pura.
    /// </summary>
    public sealed class ImpactDetector
    {
        public const double MaxSampleGapSec = 0.25;

        private readonly LandingSettings _settings;
        private readonly List<FastFlightSample> _buffer = new();
        private double? _lastSampleTime;
        private Candidate? _candidate;
        private double? _rearmQuietSince;

        private sealed class Candidate
        {
            public Candidate(double peakGs, double peakIas, double threshold, double startTimeSec, bool onGround, double minGs)
            {
                PeakGs = peakGs;
                PeakIas = peakIas;
                Threshold = threshold;
                StartTimeSec = startTimeSec;
                OnGround = onGround;
                MinGs = minGs;
            }

            public double PeakGs { get; }
            public double PeakIas { get; }
            public double Threshold { get; }
            public double StartTimeSec { get; }
            public bool OnGround { get; }
            public double MinGs { get; set; }
        }

        public ImpactDetector(LandingSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public void Reset()
        {
            _buffer.Clear();
            _lastSampleTime = null;
            _candidate = null;
            _rearmQuietSince = null;
        }

        /// <summary>
        /// Atualiza o detector com uma amostra rápida e devolve <see cref="ImpactEvent"/> quando confirmado.
        /// </summary>
        public ImpactEvent? Update(FastFlightSample s, bool motionPaused, double simRate)
        {
            if (s == null) return null;

            if (!double.IsFinite(s.TimeSec) || !double.IsFinite(s.GroundSpeedKnots) || !double.IsFinite(s.IndicatedKnots))
            {
                return null;
            }

            if (motionPaused)
            {
                _buffer.Clear();
                _candidate = null;
                _lastSampleTime = null;
                return null;
            }

            if (_lastSampleTime.HasValue && (s.TimeSec - _lastSampleTime.Value > MaxSampleGapSec + 1e-9 || s.TimeSec < _lastSampleTime.Value))
            {
                _buffer.Clear();
                _candidate = null;
                _buffer.Add(s);
                _lastSampleTime = s.TimeSec;
                return null;
            }

            _buffer.Add(s);
            _lastSampleTime = s.TimeSec;

            double keepFrom = s.TimeSec - (Math.Max(_settings.TraceBeforeSec, _settings.ImpactWindowSec) + _settings.ImpactConfirmSec + 1.0);
            int drop = _buffer.FindIndex(x => x.TimeSec >= keepFrom);
            if (drop > 0) _buffer.RemoveRange(0, drop);

            double effectiveSimRate = double.IsFinite(simRate) && simRate > 1.0 ? simRate : 1.0;
            double threshold = _settings.ImpactSpeedLossKnots * effectiveSimRate;

            var (windowPeakGs, windowPeakIas) = WindowPeaks(s.TimeSec);

            if (_rearmQuietSince.HasValue)
            {
                if (windowPeakGs - s.GroundSpeedKnots >= threshold)
                {
                    _rearmQuietSince = s.TimeSec;
                    return null;
                }

                if (s.TimeSec - _rearmQuietSince.Value < _settings.ImpactRearmSec - 1e-9)
                {
                    return null;
                }

                _rearmQuietSince = null;
            }

            if (_candidate == null)
            {
                if (windowPeakGs - s.GroundSpeedKnots < threshold)
                {
                    return null;
                }

                _candidate = new Candidate(windowPeakGs, windowPeakIas, threshold, s.TimeSec, s.OnGround, s.GroundSpeedKnots);
                if (_settings.ImpactConfirmSec > 0.0)
                {
                    return null;
                }
            }

            _candidate.MinGs = Math.Min(_candidate.MinGs, s.GroundSpeedKnots);

            if (s.GroundSpeedKnots > _candidate.PeakGs - (_candidate.Threshold / 2.0))
            {
                _candidate = null;
                return null;
            }

            if (s.TimeSec - _candidate.StartTimeSec < _settings.ImpactConfirmSec - 1e-9)
            {
                return null;
            }

            if (!_candidate.OnGround && (_candidate.PeakIas - s.IndicatedKnots < _candidate.Threshold / 2.0))
            {
                _candidate = null;
                return null;
            }

            double speedBefore = Math.Round(_candidate.PeakGs, 1);
            double speedAfter = Math.Round(Math.Max(0.0, _candidate.MinGs), 1);
            bool onGround = _candidate.OnGround;
            double timeSec = _candidate.StartTimeSec;
            string reason = string.Format(
                CultureInfo.InvariantCulture,
                "parada brusca de {0:F0} para {1:F0} kt ({2})",
                speedBefore,
                speedAfter,
                onGround ? "solo" : "ar");

            var trace = _buffer
                .Where(x => x.TimeSec >= timeSec - _settings.TraceBeforeSec - 1e-9 && x.TimeSec <= s.TimeSec)
                .ToList();

            _candidate = null;
            _rearmQuietSince = s.TimeSec;

            return new ImpactEvent(speedBefore, speedAfter, onGround, timeSec, reason, trace);
        }

        private (double PeakGs, double PeakIas) WindowPeaks(double nowSec)
        {
            double windowStart = nowSec - _settings.ImpactWindowSec - 1e-9;
            double peakGs = double.NegativeInfinity;
            double peakIas = double.NegativeInfinity;

            for (int i = _buffer.Count - 1; i >= 0; i--)
            {
                var sample = _buffer[i];
                if (sample.TimeSec < windowStart) break;
                if (sample.GroundSpeedKnots > peakGs) peakGs = sample.GroundSpeedKnots;
                if (sample.IndicatedKnots > peakIas) peakIas = sample.IndicatedKnots;
            }

            return (peakGs, peakIas);
        }
    }
}
