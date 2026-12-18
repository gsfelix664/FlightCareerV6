using System;

namespace FlightCareer.Domain.Fuel
{
    /// <summary>
    /// Detecta combustível colocado no simulador dentro de um segmento contínuo (no solo ou no ar).
    /// A base corresponde ao menor nível do segmento seguindo apenas o consumo gradual;
    /// devolve o valor atual menos a base depois de 10 s estável, ao sair do segmento ou em <see cref="Complete"/>.
    /// </summary>
    public sealed class FuelRiseDetector
    {
        public const double StabilityWindowSeconds = 10.0;

        private double _last;
        private double _max;
        private DateTime _lastRise;

        public FuelRiseDetector(double toleranceGallons)
        {
            Tolerance = Math.Max(0.1, toleranceGallons);
        }

        public double Tolerance { get; }
        public bool HasBaseline { get; private set; }
        public double BaseGallons { get; private set; }
        public bool InProgress { get; private set; }

        /// <summary>
        /// Atualiza o detector com o combustível atual no simulador.
        /// Retorna os galões colocados (&gt; <see cref="Tolerance"/>) quando a subida estabiliza ou ao sair do segmento; caso contrário, null.
        /// </summary>
        public double? Update(double simGallons, bool inSegment, DateTime now)
        {
            if (!double.IsFinite(simGallons) || simGallons < 0)
                return null;

            if (!inSegment)
            {
                double? delivered = null;
                if (InProgress)
                {
                    double delta = simGallons - BaseGallons;
                    if (delta > Tolerance)
                        delivered = delta;
                }

                Reset();
                return delivered;
            }

            if (!HasBaseline)
            {
                BaseGallons = simGallons;
                _last = simGallons;
                HasBaseline = true;
                return null;
            }

            if (!InProgress)
            {
                if (simGallons > BaseGallons + Tolerance)
                {
                    InProgress = true;
                    _max = simGallons;
                    _lastRise = now;
                }
                else if (simGallons < _last && (_last - simGallons) <= Tolerance && simGallons < BaseGallons)
                {
                    // Consumo gradual no segmento reduz a base; quedas bruscas são ignoradas
                    BaseGallons = simGallons;
                }

                _last = simGallons;
                return null;
            }

            if (simGallons > _max)
            {
                _max = simGallons;
                _lastRise = now;
            }

            _last = simGallons;

            if ((now - _lastRise).TotalSeconds >= StabilityWindowSeconds)
            {
                // Calcula pelo valor atual menos a base para evitar detecção de picos isolados
                double delivered = simGallons - BaseGallons;
                InProgress = false;
                BaseGallons = delivered > Tolerance
                    ? simGallons
                    : Math.Min(BaseGallons, simGallons);
                return delivered > Tolerance ? delivered : null;
            }

            return null;
        }

        /// <summary>
        /// Força a conclusão de uma entrega em andamento no encerramento ou cancelamento do voo.
        /// </summary>
        public double? Complete(double simGallons)
        {
            if (!InProgress || !double.IsFinite(simGallons) || simGallons < 0)
                return null;

            double delivered = simGallons - BaseGallons;
            InProgress = false;
            BaseGallons = simGallons;
            _last = simGallons;
            return delivered > Tolerance ? delivered : null;
        }

        /// <summary>
        /// Reinicia todo o estado do detector.
        /// </summary>
        public void Reset()
        {
            HasBaseline = false;
            BaseGallons = 0.0;
            InProgress = false;
            _last = 0.0;
            _max = 0.0;
            _lastRise = DateTime.MinValue;
        }
    }
}
