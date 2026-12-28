using System;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Conta toques-e-arremetidas (TGL) válidos durante um voo monitorado.
    /// TGL = toque (não quique, duração no solo >= 1.0 s) com rolagem (GS máxima > 20 kt),
    /// sem parada completa (GS nunca caiu abaixo de 5.0 kt), seguido de nova decolagem.
    /// Só conta se, antes do toque, o avião voou de fato (no ar por pelo menos
    /// <see cref="MinAirborneSeconds"/> de tempo simulado): o "quique" logo após a
    /// decolagem (sai do chão, toca de novo e decola) não é TGL.
    /// A decolagem inicial do voo é ignorada.
    /// O TGL só é confirmado depois de <see cref="MinClimbAwaySeconds"/> no ar: voltar ao chão antes disso é repique
    /// do mesmo pouso (B-54), mesmo quando a leitura de 1 s faz o contato parecer uma rolagem.
    /// </summary>
    public sealed class TouchAndGoCounter
    {
        public const double MinRollDurationSeconds = 1.0;
        public const double MinGroundSpeedForRollKt = 20.0;
        public const double FullStopSpeedThresholdKt = 5.0;
        /// <summary>Tempo mínimo no ar (simulado) antes do toque para que ele possa virar TGL.
        /// Um circuito de tráfego leva minutos; o quique na decolagem, poucos segundos.</summary>
        public const double MinAirborneSeconds = 30.0;
        /// <summary>Tempo no ar (simulado) depois do toque para a arremetida valer.</summary>
        public const double MinClimbAwaySeconds = 10.0;

        private int _count;
        private bool _wasOnGround;
        private bool _hasTakenOffOnce;
        private double _touchdownSimTime;
        private double _liftoffSimTime;
        private double _maxGsDuringRoll;
        private bool _fullStopOccurred;
        // Houve voo de verdade antes deste toque. Um quique (< 1 s no solo) não apaga:
        // o pouso que quica e depois rola continua valendo como TGL.
        private bool _circuitFlown;
        // Toque válido que já saiu do chão, à espera de confirmar que não foi repique
        private bool _pendingTouchAndGo;

        public int Count => _count;

        public static bool IsValidTouchAndGo(double rollDurationSeconds, double maxGroundSpeedKt, bool fullStopOccurred)
        {
            bool isBounce = rollDurationSeconds < MinRollDurationSeconds;
            bool reachedSpeed = maxGroundSpeedKt > MinGroundSpeedForRollKt;
            return !isBounce && !fullStopOccurred && reachedSpeed;
        }

        public void Reset(bool initialIsOnGround)
        {
            _count = 0;
            _wasOnGround = initialIsOnGround;
            // Se já iniciou o monitoramento no ar, considera a decolagem inicial já realizada.
            // Se iniciou no solo, a primeira decolagem é a decolagem inicial (não é TGL).
            _hasTakenOffOnce = !initialIsOnGround;
            _touchdownSimTime = 0.0;
            _liftoffSimTime = 0.0;
            _maxGsDuringRoll = 0.0;
            _fullStopOccurred = false;
            // Começou no ar: não se sabe há quanto tempo voa; o primeiro toque pode ser TGL.
            _circuitFlown = !initialIsOnGround;
            _pendingTouchAndGo = false;
        }

        public void Update(bool isOnGround, double groundSpeedKt, double simSeconds)
        {
            if (_pendingTouchAndGo && simSeconds - _liftoffSimTime >= MinClimbAwaySeconds)
            {
                _count++;
                _pendingTouchAndGo = false;
            }

            if (!_wasOnGround && isOnGround && _pendingTouchAndGo)
            {
                // Voltou ao chão logo depois: continua sendo o mesmo pouso, com a rolagem contada do primeiro contato
                _pendingTouchAndGo = false;
                _circuitFlown = true;
                _maxGsDuringRoll = Math.Max(_maxGsDuringRoll, groundSpeedKt);
                _fullStopOccurred |= groundSpeedKt < FullStopSpeedThresholdKt;
            }
            else if (!_wasOnGround && isOnGround)
            {
                // Transição AR -> SOLO (toque na pista)
                if (_hasTakenOffOnce && simSeconds - _liftoffSimTime >= MinAirborneSeconds)
                {
                    _circuitFlown = true;
                }
                _touchdownSimTime = simSeconds;
                _maxGsDuringRoll = groundSpeedKt;
                _fullStopOccurred = groundSpeedKt < FullStopSpeedThresholdKt;
            }
            else if (_wasOnGround && isOnGround)
            {
                // Durante a corrida no solo
                if (groundSpeedKt > _maxGsDuringRoll)
                {
                    _maxGsDuringRoll = groundSpeedKt;
                }
                if (groundSpeedKt < FullStopSpeedThresholdKt)
                {
                    _fullStopOccurred = true;
                }
            }
            else if (_wasOnGround && !isOnGround)
            {
                // Transição SOLO -> AR (decolagem)
                _liftoffSimTime = simSeconds;
                if (!_hasTakenOffOnce)
                {
                    // Decolagem inicial do voo
                    _hasTakenOffOnce = true;
                }
                else
                {
                    double rollDuration = simSeconds - _touchdownSimTime;
                    bool isBounce = rollDuration < MinRollDurationSeconds;
                    if (_circuitFlown && IsValidTouchAndGo(rollDuration, _maxGsDuringRoll, _fullStopOccurred))
                    {
                        _pendingTouchAndGo = true;
                    }
                    // Quique mantém o circuito pendente; qualquer rolagem real o consome.
                    if (!isBounce)
                    {
                        _circuitFlown = false;
                    }
                }
            }

            _wasOnGround = isOnGround;
        }
    }
}
