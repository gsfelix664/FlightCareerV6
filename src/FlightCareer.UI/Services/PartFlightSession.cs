using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Sensors;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;

namespace FlightCareer.UI.Services
{
    /// <summary>
    /// Orquestrador de voo para o sistema de peças com saúde oculta.
    /// Thread-safe para recebimento de frames assíncronos do SimConnect e delega
    /// o cálculo de desgaste e eventos para o PartFlightTracker (Domain).
    /// </summary>
    public sealed class PartFlightSession
    {
        private readonly PartFlightTracker _tracker;
        private readonly PartCatalog _partCatalog;
        private readonly ComponentCatalog _componentCatalog;
        private readonly IRandomSource _random;
        private readonly IClock _clock;
        private PartFailureEngine? _failureEngine;
        private readonly object _frameLock = new();
        private SensorFrame? _lastFrame;
        private bool _landingRollPending; // B-23: pouso ainda não avaliado no sorteio de pane por ciclo

        /// <summary>Excedências de cada tick (lista vazia = nenhuma faixa ativa), para o agrupador do blackbox.</summary>
        public event Action<IReadOnlyList<PartWearExceedance>>? OnExceedanceTick;
        public event Action<PartWearInspectionEvent>? OnInspection;
        public event Action<LandingBreak>? OnLandingBreak;
        public event Action<string>? OnDiagnostic;

        public PartFlightSession(
            PartCatalog parts,
            WearRuleCatalog rules,
            AircraftLimitResolver resolver,
            ComponentCatalog? componentCatalog = null,
            IRandomSource? random = null,
            IClock? clock = null)
        {
            _partCatalog = parts;
            _componentCatalog = componentCatalog ?? ComponentCatalog.LoadDefault();
            _random = random ?? new SystemRandomSource();
            _clock = clock ?? SystemClock.Instance;
            _tracker = new PartFlightTracker(parts, rules, resolver, _random, _componentCatalog.PartBands);
        }

        public bool IsActive => _tracker.IsActive;
        public bool HasPreflightChanges => _tracker.HasPreflightChanges;
        public double LatestChtCoolingRate => _tracker.LatestChtCoolingRate;
        public IReadOnlyList<AircraftPart> Parts => _tracker.Parts;
        public double HazardMultiplier { get; set; } = 1.0;

        /// <summary>Chaves de circuitos do electricalMap do avião carregado no simulador.</summary>
        public IReadOnlyCollection<string>? AvailableCircuits { get; set; }

        public void Begin(List<AircraftPart> copies, AircraftLimitProfile? profile, IReadOnlyList<string> features)
        {
            lock (_frameLock)
            {
                _lastFrame = null;
            }
            _landingRollPending = false;
            _tracker.Begin(copies, profile, features);

            var engineClass = profile?.Class?.ToLowerInvariant() switch
            {
                "turboprop" => EngineClass.Turboprop,
                "jet" => EngineClass.Jet,
                _ => EngineClass.Piston
            };
            _failureEngine = new PartFailureEngine(_componentCatalog, _partCatalog, engineClass, _random)
            {
                HazardMultiplier = HazardMultiplier,
                AvailableCircuits = AvailableCircuits
            };
        }

        public void Reset()
        {
            lock (_frameLock)
            {
                _lastFrame = null;
            }
            _tracker.Reset();
            _failureEngine?.Reset();
        }

        public void OnFrame(SensorFrame frame)
        {
            lock (_frameLock)
            {
                _lastFrame = frame;
            }
        }

        public void ProcessTick(double dtSimHours)
        {
            SensorFrame? frame;
            lock (_frameLock)
            {
                frame = _lastFrame;
            }

            var result = _tracker.ProcessTick(frame, dtSimHours, _clock.UtcNow);

            OnExceedanceTick?.Invoke(result.Exceedances ?? Array.Empty<PartWearExceedance>());

            if (result.Inspections != null)
            {
                foreach (var insp in result.Inspections)
                {
                    OnInspection?.Invoke(insp);
                }
            }

            if (result.DiagnosticMessages != null)
            {
                foreach (var diag in result.DiagnosticMessages)
                {
                    OnDiagnostic?.Invoke(diag);
                }
            }
        }

        public void ObservePreflight(double dtSimHours)
        {
            SensorFrame? frame;
            lock (_frameLock)
            {
                frame = _lastFrame;
            }

            var result = _tracker.ObservePreflight(frame, dtSimHours, _clock.UtcNow);

            if (result.Inspections != null)
            {
                foreach (var insp in result.Inspections)
                {
                    OnInspection?.Invoke(insp);
                }
            }

            if (result.DiagnosticMessages != null)
            {
                foreach (var diag in result.DiagnosticMessages)
                {
                    OnDiagnostic?.Invoke(diag);
                }
            }
        }

        public void ProcessTouchdown(double fpm, double? pitchDeg, double? bankDeg, double? lateralFps, bool isBounce)
        {
            var result = _tracker.ProcessTouchdown(fpm, pitchDeg, bankDeg, lateralFps, isBounce);
            if (!isBounce) _landingRollPending = true;
            if (result.Inspections != null)
            {
                foreach (var insp in result.Inspections)
                {
                    OnInspection?.Invoke(insp);
                }
            }

            if (_tracker.IsActive)
            {
                bool offRunway = false;
                lock (_frameLock)
                {
                    if (_lastFrame != null && _lastFrame.Values.TryGetValue("ctx-on-any-runway", out double v))
                    {
                        offRunway = v < 0.5; // 1 = em pista, 0 = fora. Ausente => tratar como em pista (offRunway = false)
                    }
                }

                var breaks = LandingBreakModel.Roll(_tracker.Parts, fpm, bankDeg, offRunway, _componentCatalog.Landing, _random);
                foreach (var b in breaks)
                {
                    BreakPart(b.Part.Id);
                    OnLandingBreak?.Invoke(b);
                }
            }
        }

        public int ApplyNativeFailed(int nativeWearId, ComponentKind? fallbackKind) =>
            _tracker.ApplyNativeFailed(nativeWearId, fallbackKind);

        public int EngineCount => _tracker.EngineCount;

        public void DamageGroup(ComponentKind kind, double amount, int engineIndex = 0) =>
            _tracker.DamageGroup(kind, amount, engineIndex);

        public void ClampGroup(ComponentKind kind, double max, int engineIndex = 0) =>
            _tracker.ClampGroup(kind, max, engineIndex);

        public void ZeroAll() =>
            _tracker.ZeroAll();

        public void SyncComponents(PilotAircraft aircraft, IEnumerable<AircraftComponent> components) =>
            _tracker.SyncComponents(aircraft, components);

        public Task SaveAsync(AppDbContext context) =>
            PartStateWriter.CopyToDbAsync(context, _tracker.Parts);

        public IReadOnlyList<PartFailure> EvaluateFailures(
            double dtSimHours,
            Func<ComponentKind, bool> isInUse,
            IReadOnlyCollection<ComponentKind> alreadyFailed)
        {
            if (_failureEngine == null || !_tracker.IsActive)
            {
                return Array.Empty<PartFailure>();
            }

            bool landed = _landingRollPending;
            _landingRollPending = false;
            return _failureEngine.Evaluate(_tracker.Parts, dtSimHours, isInUse, alreadyFailed, landed);
        }

        public void BreakPart(Guid partId)
        {
            var part = _tracker.Parts.FirstOrDefault(p => p.Id == partId);
            if (part != null && !part.IsBroken)
            {
                part.Health = 0.0;
                part.IsBroken = true;
                part.BrokenAtUtc = _clock.UtcNow;
            }
        }

        public ImpactDamageResult ProcessImpact(ImpactEvent ev, string? engineLayout)
        {
            if (ev == null || !_tracker.IsActive)
            {
                return new ImpactDamageResult(0.0, 0.0, engineLayout ?? string.Empty, Array.Empty<ImpactPartDamage>());
            }

            double speedLost = Math.Max(0.0, ev.SpeedBeforeKnots - ev.SpeedAfterKnots);
            lock (_frameLock)
            {
                return ImpactDamageModel.Apply(_tracker.Parts, speedLost, engineLayout, _componentCatalog.Impact, _clock.UtcNow);
            }
        }
    }
}
