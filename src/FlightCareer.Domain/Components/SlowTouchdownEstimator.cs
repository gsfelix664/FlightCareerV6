using System;

namespace FlightCareer.Domain.Components
{
    /// <summary>Toque estimado pela telemetria de 1 s quando a leitura rápida está parada: razão vertical do primeiro quadro no solo.</summary>
    public sealed class SlowTouchdownEstimator
    {
        private bool? _wasOnGround;

        /// <summary>Houve passagem do ar para o solo desde o Reset.</summary>
        public bool HasContact { get; private set; }

        /// <summary>Razão de descida (ft/min, ≥ 0) no último contato: max(0, −VerticalSpeed) do primeiro quadro no solo.</summary>
        public double ContactFpm { get; private set; }

        public void Reset()
        {
            _wasOnGround = null;
            HasContact = false;
            ContactFpm = 0;
        }

        /// <summary>Um quadro de 1 s. Devolve true só no quadro em que o avião passou do ar para o solo.</summary>
        public bool Update(bool onGround, double verticalSpeedFpm)
        {
            bool contact = _wasOnGround == false && onGround;
            _wasOnGround = onGround;
            if (!contact) return false;

            HasContact = true;
            ContactFpm = Math.Max(0.0, -verticalSpeedFpm);
            return true;
        }

        /// <summary>Razão para registrar agora: ContactFpm se houve contato; senão max(0, −verticalSpeedFpm).</summary>
        public double RateOr(double verticalSpeedFpm) =>
            HasContact ? ContactFpm : Math.Max(0.0, -verticalSpeedFpm);
    }
}
