using System;

namespace FlightCareer.Domain.Components
{
    /// <summary>
    /// Toque estimado pela telemetria de 1 s quando a leitura rápida está parada: razão vertical do primeiro quadro no solo
    /// e atitude no contato (o pior valor entre o último quadro no ar e o primeiro no solo, como o <see cref="TouchdownDetector"/>).
    /// </summary>
    public sealed class SlowTouchdownEstimator
    {
        private bool? _wasOnGround;
        private double _prevNoseUpDeg;
        private double _prevBankDeg;

        /// <summary>Houve passagem do ar para o solo desde o Reset.</summary>
        public bool HasContact { get; private set; }

        /// <summary>Razão de descida (ft/min, ≥ 0) no último contato: max(0, −VerticalSpeed) do primeiro quadro no solo.</summary>
        public double ContactFpm { get; private set; }

        /// <summary>Inclinação no último contato (graus, ≥ 0): maior |bank| entre o último quadro no ar e o primeiro no solo.</summary>
        public double ContactBankDeg { get; private set; }

        /// <summary>Nariz no último contato (graus; positivo = para cima): o pior valor com sinal entre os dois quadros.</summary>
        public double ContactNoseUpDeg { get; private set; }

        public void Reset()
        {
            _wasOnGround = null;
            _prevNoseUpDeg = 0;
            _prevBankDeg = 0;
            HasContact = false;
            ContactFpm = 0;
            ContactBankDeg = 0;
            ContactNoseUpDeg = 0;
        }

        /// <summary>
        /// Um quadro de 1 s. Devolve true só no quadro em que o avião passou do ar para o solo.
        /// <paramref name="noseUpDeg"/>: positivo = nariz para cima (a SimVar PLANE PITCH DEGREES é o contrário).
        /// </summary>
        public bool Update(bool onGround, double verticalSpeedFpm, double noseUpDeg = 0, double bankDeg = 0)
        {
            bool contact = _wasOnGround == false && onGround;
            _wasOnGround = onGround;
            double prevNose = _prevNoseUpDeg;
            double prevBank = _prevBankDeg;
            _prevNoseUpDeg = noseUpDeg;
            _prevBankDeg = bankDeg;
            if (!contact) return false;

            HasContact = true;
            ContactFpm = Math.Max(0.0, -verticalSpeedFpm);
            ContactBankDeg = Math.Max(Math.Abs(prevBank), Math.Abs(bankDeg));
            ContactNoseUpDeg = WorstSigned(prevNose, noseUpDeg);
            return true;
        }

        /// <summary>Razão para registrar agora: ContactFpm se houve contato; senão max(0, −verticalSpeedFpm).</summary>
        public double RateOr(double verticalSpeedFpm) =>
            HasContact ? ContactFpm : Math.Max(0.0, -verticalSpeedFpm);

        /// <summary>Inclinação para registrar agora: a do contato, se houve; senão |bank| do quadro atual.</summary>
        public double BankOr(double bankDeg) => HasContact ? ContactBankDeg : Math.Abs(bankDeg);

        /// <summary>Nariz para registrar agora: o do contato, se houve; senão o do quadro atual.</summary>
        public double NoseUpOr(double noseUpDeg) => HasContact ? ContactNoseUpDeg : noseUpDeg;

        // Mesmo critério do TouchdownDetector: o maior desvio para cima ou para baixo, mantendo o sinal.
        private static double WorstSigned(double a, double b)
        {
            double noseUp = Math.Max(a, b);
            double noseDown = Math.Max(-a, -b);
            return noseDown > noseUp ? -noseDown : noseUp;
        }
    }
}
