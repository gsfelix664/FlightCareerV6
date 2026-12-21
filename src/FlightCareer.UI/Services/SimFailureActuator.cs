using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Sensors;
using FlightCareer.Domain.Services;

namespace FlightCareer.UI.Services
{
    /// <summary>Pane/evento comunicado ao piloto (alerta + blackbox).</summary>
    public sealed class FlightFailureRecord
    {
        public string Title { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public bool IsCritical { get; init; }
        public FailureEffect Effect { get; init; } = FailureEffect.None;
        public ComponentKind? Kind { get; init; }
        public string Source { get; init; } = string.Empty; // Desgaste, Evento externo, Operacional, Excedência
        public DateTime Timestamp { get; init; } = DateTime.Now;
        /// <summary>false = efeito transitório (ex.: gelo no carburador): não vira pane persistente.</summary>
        public bool Persistent { get; init; } = true;
        /// <summary>Índice do motor atingido (1..4); 0 = não é de um motor só.</summary>
        public int EngineIndex { get; init; }
    }

    internal readonly record struct EngineReadings(
        bool IsEngineRunning,
        bool IsEngineOnFire,
        double MixturePercent,
        double ConditionLever,
        double FuelPumpSwitch,
        double OilLeakedPercent,
        double LeftMagneto,
        double RightMagneto,
        double StarterActive);

    /// <summary>
    /// Traduz efeitos de pane (FailureEffect) em ações no MSFS e mantém os efeitos contínuos por motor (1..4):
    /// - Eventos toggle do SDK (motor 1..4, elétrico, vácuo, pitot, estática, freios, hidráulico).
    /// - Fogo progressivo (ENG ON FIRE:1..4): extinto com corte de combustível + bomba por 25 s; destrói o motor em 90 s.
    /// - Vazamento de óleo progressivo (GENERAL ENG OIL LEAKED PERCENT:1..4, que no MSFS 2024 é o óleo restante).
    /// - Enforcement de chaves sem evento nativo (magneto 1..4, alternador 1..4, flaps).
    /// </summary>
    public sealed class SimFailureActuator
    {
        private sealed class EngineFailureState
        {
            public bool FireActive;
            public bool DestroyedByFire;
            public double FireBurnSeconds;
            public double FireCoolingSeconds;
            public double OilLeakedPercent;
            public double OilLeakRatePerMin;
            public double LastTransmittedLeak;
            public DateTime LastMagnetoEnforcement = DateTime.MinValue;

            public void Reset()
            {
                FireActive = false;
                DestroyedByFire = false;
                FireBurnSeconds = 0;
                FireCoolingSeconds = 0;
                OilLeakedPercent = 0;
                OilLeakRatePerMin = 0;
                LastTransmittedLeak = 0;
                LastMagnetoEnforcement = DateTime.MinValue;
            }
        }

        private readonly SimConnectService _sim;
        private readonly IRandomSource _random;
        private readonly HashSet<(FailureEffect Effect, int Engine)> _active = new();
        private readonly EngineFailureState[] _engines = { new(), new(), new(), new() };
        private SensorFrame? _lastSensorFrame;

        // Enforcement
        private double _lockedFlapSurfacePercent;

        public event Action<FlightFailureRecord>? OnRecord;

        public SimFailureActuator(SimConnectService sim, IRandomSource random)
        {
            _sim = sim;
            _random = random;
        }

        public bool IsEngineOnFire => _engines.Any(e => e.FireActive);
        public double OilLeakedPercent => _engines.Max(e => e.OilLeakedPercent);
        public bool IsActive(FailureEffect effect) => _active.Any(x => x.Effect == effect);
        public bool IsActive(FailureEffect effect, int engineIndex) =>
            _active.Contains((effect, DefectCatalog.EffectiveEngine(engineIndex)));

        public void UpdateSensorFrame(SensorFrame frame) => _lastSensorFrame = frame;

        internal EngineReadings ReadingsFor(int engine, SimTelemetry data)
        {
            if (engine <= 1)
            {
                return new EngineReadings(
                    data.IsEngineRunning,
                    data.IsEngineOnFire,
                    data.MixturePercent,
                    data.ConditionLever,
                    data.FuelPumpSwitch,
                    data.OilLeakedPercent,
                    data.LeftMagneto,
                    data.RightMagneto,
                    data.StarterActive);
            }

            var values = _lastSensorFrame?.Values;
            double Read(string key, double fallback) =>
                values != null && values.TryGetValue($"{key}:{engine}", out double v) && !double.IsNaN(v) ? v : fallback;

            double condRaw = Read("turb-condition-lever-position", double.NaN);
            // No sensor_registry.json essa SimVar vem em enum (0=cut-off, 1=low idle, 2=high idle); em SimTelemetry é %
            double condPercent = double.IsNaN(condRaw)
                ? data.ConditionLever
                : (condRaw < 0.5 ? 0.0 : (condRaw <= 2.5 ? condRaw * 50.0 : condRaw));

            return new EngineReadings(
                Read("eng-combustion", data.IsEngineRunning ? 1.0 : 0.0) > 0.5,
                Read("dmg-eng-on-fire", data.IsEngineOnFire ? 1.0 : 0.0) > 0.5,
                Read("eng-mixture-lever-position", data.MixturePercent),
                condPercent,
                Read("fuel-pump-switch", data.FuelPumpSwitch),
                Read("oil-leaked-percent", data.OilLeakedPercent),
                Read("eng-left-magneto", data.LeftMagneto),
                Read("eng-right-magneto", data.RightMagneto),
                Read("eng-starter-active", data.StarterActive));
        }

        internal static string AppendEngineSuffixIfNeeded(string description, int engineIndex)
        {
            if (engineIndex < 2) return description;
            if (description.Contains($"motor {engineIndex}", StringComparison.OrdinalIgnoreCase) ||
                description.Contains($"motor #{engineIndex}", StringComparison.OrdinalIgnoreCase))
            {
                return description;
            }
            return $"{description} (motor {engineIndex})";
        }

        public void Reset(bool clearSimState)
        {
            if (clearSimState)
            {
                _sim.ClearSimFailures();
                for (int engine = 1; engine <= 4; engine++)
                {
                    var st = _engines[engine - 1];
                    if (st.FireActive || (engine == 1 && _sim.CurrentData.IsEngineOnFire))
                        _sim.SetEngineFire(false, engine);
                    // Só desfaz o vazamento que o próprio app criou: a SimVar é o óleo restante (OilLevelSimVar),
                    // então desfazer = gravar 100 (cheio). Gravar 0 esvaziaria o motor.
                    if (st.OilLeakedPercent > 0)
                        _sim.SetOilLeakedPercent(OilLevelSimVar.ToSimValue(0.0), engine);
                    if (_active.Contains((FailureEffect.AlternatorOff, engine)))
                        _sim.SetAlternatorConnected(engine, true);
                }
            }

            _active.Clear();
            foreach (var st in _engines) st.Reset();
            _lockedFlapSurfacePercent = 0;
        }

        private static bool IsPerEngineEffect(FailureEffect effect) => effect is
            FailureEffect.EngineFailure or FailureEffect.EngineFire or FailureEffect.OilLeak or
            FailureEffect.AlternatorOff or FailureEffect.MagnetoLeft or FailureEffect.MagnetoRight;

        public void Apply(FailureEffect effect, double value, SimTelemetry data, int engineIndex = 0)
        {
            if (effect == FailureEffect.None) return;
            int engine = IsPerEngineEffect(effect) ? DefectCatalog.EffectiveEngine(engineIndex) : 0;
            _active.Add((effect, engine));

            switch (effect)
            {
                case FailureEffect.EngineFailure:
                    _sim.SetFailure(DefectCatalog.EngineFailureEvent(engine));
                    break;
                case FailureEffect.EngineFire:
                    var fireState = _engines[engine - 1];
                    if (!fireState.FireActive && !fireState.DestroyedByFire)
                    {
                        fireState.FireActive = true;
                        fireState.FireBurnSeconds = 0;
                        fireState.FireCoolingSeconds = 0;
                        _sim.SetEngineFire(true, engine);
                    }
                    break;
                case FailureEffect.OilLeak:
                    var oilState = _engines[engine - 1];
                    oilState.OilLeakRatePerMin = Math.Max(oilState.OilLeakRatePerMin, value > 0 ? value : 1.5);
                    oilState.OilLeakedPercent = Math.Max(oilState.OilLeakedPercent, 5.0);
                    TransmitOilLeak(engine, oilState, force: true);
                    break;
                case FailureEffect.ElectricalFailure:
                    _sim.SetFailure("TOGGLE_ELECTRICAL_FAILURE");
                    break;
                case FailureEffect.VacuumFailure:
                    _sim.SetFailure("TOGGLE_VACUUM_FAILURE");
                    break;
                case FailureEffect.PitotBlockage:
                    _sim.SetFailure("TOGGLE_PITOT_BLOCKAGE");
                    break;
                case FailureEffect.StaticBlockage:
                    _sim.SetFailure("TOGGLE_STATIC_PORT_BLOCKAGE");
                    break;
                case FailureEffect.BrakeFailureOneSide:
                    _sim.SetFailure(_random.NextDouble() < 0.5 ? "TOGGLE_LEFT_BRAKE_FAILURE" : "TOGGLE_RIGHT_BRAKE_FAILURE");
                    break;
                case FailureEffect.BrakeFailureTotal:
                    _sim.SetFailure("TOGGLE_TOTAL_BRAKE_FAILURE");
                    break;
                case FailureEffect.HydraulicFailure:
                    _sim.SetFailure("TOGGLE_HYDRAULIC_FAILURE");
                    break;
                case FailureEffect.FlapJam:
                    _lockedFlapSurfacePercent = _sim.CurrentFailureState?.TrailingEdgeFlapsLeftPercent ?? NormalizeFlaps(data.FlapsHandlePercent);
                    _sim.WriteFlapSurfacePercent(_lockedFlapSurfacePercent);
                    break;
                case FailureEffect.AlternatorOff:
                    _sim.SetAlternatorConnected(engine, false);
                    break;
                case FailureEffect.FlapCircuitOpen:
                    // Quem abre e vigia o disjuntor é o PersistentFailureService (dono único).
                    break;
                // MagnetoLeft/MagnetoRight: mantidos em Process (enforcement)
            }
        }

        /// <summary>Recupera o motor apagado por gelo no carburador.</summary>
        public void RecoverEngineFailure()
        {
            _active.Remove((FailureEffect.EngineFailure, 1));
            _sim.ClearFailure("TOGGLE_ENGINE1_FAILURE");
        }

        /// <summary>Efeitos contínuos a cada tick.</summary>
        public void Process(SimTelemetry data, double dtHours, AircraftComponent? engine, AircraftComponent? oil)
        {
            ProcessFire(data, dtHours, engine);
            ProcessOilLeak(data, dtHours, oil);
            Enforce(data);
        }

        private void ProcessFire(SimTelemetry data, double dtHours, AircraftComponent? engineComponent)
        {
            double dt = dtHours * 3600.0;
            bool isTurbine = data.EngineType == 1.0 || data.EngineType == 5.0;

            for (int engine = 1; engine <= 4; engine++)
            {
                var st = _engines[engine - 1];
                if (!st.FireActive || st.DestroyedByFire) continue;

                var readings = ReadingsFor(engine, data);
                bool fuelCutOff = (isTurbine ? readings.ConditionLever < 5.0 : readings.MixturePercent < 5.0)
                                  && readings.FuelPumpSwitch <= 0.5;

                if (fuelCutOff)
                {
                    st.FireCoolingSeconds += dt;
                    if (engineComponent != null) engineComponent.Health = Math.Max(1.0, engineComponent.Health - 0.15 * dt);

                    if (st.FireCoolingSeconds >= 25.0)
                    {
                        st.FireActive = false;
                        _sim.SetEngineFire(false, engine);
                        OnRecord?.Invoke(new FlightFailureRecord
                        {
                            Title = "INCÊNDIO EXTINTO (CORTE DE COMBUSTÍVEL)",
                            Description = AppendEngineSuffixIfNeeded(
                                "O corte de combustível e o vento relativo extinguiram o fogo. O motor ficou danificado. Não tente repartir.",
                                engine),
                            IsCritical = false,
                            Effect = FailureEffect.EngineFire,
                            Kind = ComponentKind.Engine,
                            Source = "Operacional",
                            EngineIndex = engine
                        });
                    }
                    continue;
                }

                st.FireCoolingSeconds = Math.Max(0, st.FireCoolingSeconds - dt * 0.5);
                st.FireBurnSeconds += dt;
                if (engineComponent != null) engineComponent.Health = Math.Max(0.0, engineComponent.Health - 0.80 * dt);
                if (!readings.IsEngineOnFire) _sim.SetEngineFire(true, engine);

                if (st.FireBurnSeconds >= 90.0)
                {
                    st.FireActive = false;
                    st.DestroyedByFire = true;
                    if (engineComponent != null) engineComponent.Health = 0.0;
                    _sim.SetEngineFire(false, engine);
                    _active.Add((FailureEffect.EngineFailure, engine));
                    _sim.SetFailure(DefectCatalog.EngineFailureEvent(engine));
                    OnRecord?.Invoke(new FlightFailureRecord
                    {
                        Title = "MOTOR DESTRUÍDO PELO FOGO",
                        Description = AppendEngineSuffixIfNeeded(
                            "O incêndio não foi contido em 90 segundos (combustível não cortado). O motor foi destruído e o fogo se extinguiu após consumir o compartimento.",
                            engine),
                        IsCritical = true,
                        Effect = FailureEffect.EngineFailure,
                        Kind = ComponentKind.Engine,
                        Source = "Operacional",
                        EngineIndex = engine
                    });
                }
            }
        }

        private void ProcessOilLeak(SimTelemetry data, double dtHours, AircraftComponent? oil)
        {
            for (int engine = 1; engine <= 4; engine++)
            {
                var st = _engines[engine - 1];
                if (st.OilLeakRatePerMin <= 0) continue;

                var readings = ReadingsFor(engine, data);
                // A SimVar é o óleo restante: 99,8 com motor são = 0,2 % a menos, não 99,8 % vazado.
                double simLeaked = OilLevelSimVar.LeakedFromSim(readings.OilLeakedPercent);
                if (simLeaked > st.OilLeakedPercent)
                    st.OilLeakedPercent = simLeaked;

                if (readings.IsEngineRunning)
                    st.OilLeakedPercent = Math.Min(100.0, st.OilLeakedPercent + st.OilLeakRatePerMin * dtHours * 60.0);

                TransmitOilLeak(engine, st, force: false);

                // Óleo que vazou é óleo que falta: a barra de óleo acompanha o nível
                if (oil != null) oil.Health = Math.Min(oil.Health, Math.Max(0.0, 100.0 - st.OilLeakedPercent));
            }
        }

        private void TransmitOilLeak(int engine, EngineFailureState st, bool force)
        {
            if (st.OilLeakedPercent <= 0) return;
            if (force || Math.Abs(st.OilLeakedPercent - st.LastTransmittedLeak) >= 0.2 || st.OilLeakedPercent >= 100.0)
            {
                _sim.SetOilLeakedPercent(OilLevelSimVar.ToSimValue(st.OilLeakedPercent), engine);
                st.LastTransmittedLeak = st.OilLeakedPercent;
            }
        }

        private void Enforce(SimTelemetry data)
        {
            var now = DateTime.Now;
            for (int engine = 1; engine <= 4; engine++)
            {
                bool leftFailed = _active.Contains((FailureEffect.MagnetoLeft, engine));
                bool rightFailed = _active.Contains((FailureEffect.MagnetoRight, engine));
                if (!leftFailed && !rightFailed) continue;

                var st = _engines[engine - 1];
                if ((now - st.LastMagnetoEnforcement).TotalSeconds < 2.0) continue;

                var readings = ReadingsFor(engine, data);
                if (!readings.IsEngineRunning || readings.StarterActive > 0.5) continue;

                if (leftFailed && rightFailed)
                {
                    if (readings.LeftMagneto > 0.5 || readings.RightMagneto > 0.5)
                    {
                        _sim.SendEvent($"MAGNETO{engine}_OFF");
                        st.LastMagnetoEnforcement = now;
                    }
                    continue;
                }

                bool failedOn = leftFailed ? readings.LeftMagneto > 0.5 : readings.RightMagneto > 0.5;
                bool goodOn = leftFailed ? readings.RightMagneto > 0.5 : readings.LeftMagneto > 0.5;
                if (failedOn && goodOn)
                {
                    _sim.SendEvent(leftFailed ? $"MAGNETO{engine}_RIGHT" : $"MAGNETO{engine}_LEFT");
                    st.LastMagnetoEnforcement = now;
                }
                else if (failedOn)
                {
                    _sim.SendEvent($"MAGNETO{engine}_OFF");
                    st.LastMagnetoEnforcement = now;
                }
            }

            // FlapJam: a trava contínua da superfície fica com o PersistentFailureService (a pane vira FLAP_LOCK no
            // FlightMonitor). Escrever aqui também criaria dois alvos diferentes brigando pela superfície.
        }

        private static double NormalizeFlaps(double handle) => handle > 1.0 ? handle / 100.0 : handle;
    }
}
