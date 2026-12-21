using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Sensors;
using FlightCareer.Domain.Services;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace FlightCareer.UI.Services
{
    /// <summary>
    /// Panes persistentes (discrepâncias entre voos). Pane nativa: o sim gera, o addon detecta e grava. Pane do addon:
    /// sorteada pelo sistema de componentes (ComponentFlightSession) e gravada aqui pelo FlightMonitor.
    /// As duas vão para a mesma tabela (AircraftDefects) e só saem pela oficina.
    /// No voo, o SimFailureActuator aplica o efeito; este serviço mantém o efeito entre voos e recarregamentos.
    ///
    /// Enquanto houver pane aberta e o voo estiver sendo monitorado, este serviço:
    ///  1. reaplica a pane ao carregar a aeronave (o simulador zera as falhas ao recarregar);
    ///  2. bloqueia os comandos do piloto (grupo de notificação mascarável) quando faz sentido;
    ///  3. vigia as SimVars a ~5-10 Hz e corrige o estado na hora (cockpits do MSFS 2024 podem usar
    ///     input events que passam por fora dos eventos interceptados).
    /// </summary>
    public class PersistentFailureService
    {
        // Chaves e comandos do piloto permanecem livres:
        // - Alternador: desconectado do barramento (ELECTRICAL_BUS_TO_ALTERNATOR_CONNECTION_TOGGLE); chave física fica em ON.
        // - Flaps: superfície travada continuamente (WriteFlapSurfacePercent); alavanca física se move livremente.
        // - Magnetos: chave acompanha a ignição (limitação do modelo 3D).

        private const double EngineDamageThresholdPercent = 10.0;
        private const double BrakesWornThresholdPercent = 15.0;
        private const double SuctionHealthyInHg = 3.0;
        private const double SuctionFailedInHg = 1.0;
        private static readonly TimeSpan SuctionLowConfirmation = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan CorrectionThrottle = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan ReapplyDelayAfterLoad = TimeSpan.FromSeconds(5);

        private readonly SimConnectService _simConnect;
        private readonly IDbContextFactory<AppDbContext> _contextFactory;
        // Pane do wear and tear nativo (F4.2c): WEAR AND TEAR IS FAILED:<id> vem do leitor genérico de sensores
        private readonly SensorFrameReader? _sensorFrames;
        private readonly NativeWearFailureDetector _nativeWear = new();
        private readonly IClock _clock;
        private readonly IRandomSource _random;
        private readonly CircuitBreakerSettings _breakerSettings;
        private readonly Func<ElectricalMap?>? _electricalMapProvider;

        private readonly List<AircraftDefect> _openDefects = new();
        private readonly HashSet<string> _togglesApplied = new();
        private readonly Dictionary<string, DateTime> _lastCorrection = new();
        // Panes registradas cuja gravação assíncrona ainda não terminou: não podem parecer "reparadas" numa releitura.
        private readonly object _dbPendingLock = new();
        private readonly HashSet<Guid> _unsaved = new();
        private readonly Dictionary<Guid, Task> _saveTasks = new();
        private readonly HashSet<Guid> _resolving = new();

        private static readonly TimeSpan BreakerPullRetryDelay = TimeSpan.FromSeconds(3);
        private CircuitBreakerFault? _flapBreakerFault;
        private Guid? _flapBreakerDefectId;
        private int? _flapBreakerIndex;
        private DateTime? _flapBreakerPullSentAt;
        private DateTime? _flapBreakerLastReading;
        private bool _flapBreakerNeedsInitialPull;
        // Ao conectar, o título ainda é o do avião anterior até chegar a 1ª telemetria: não comandar circuito nenhum
        private DateTime? _flapBreakerHoldUntil;
        private readonly HashSet<int> _breakersOpenedInThisLoad = new();

        private readonly Dictionary<int, bool> _nativeFlapFailedById = new();
        private bool _nativeFlapFailed;

        // Referência anterior e último quadro para motores 2..4 (leituras via SensorFrame)
        private SensorFrame? _lastSensorFrame;
        private readonly Dictionary<int, double> _prevEngineFailed = new();
        private readonly Dictionary<int, double> _prevEngineOnFire = new();
        private readonly Dictionary<int, double> _prevEngineDamage = new();

        private PilotAircraft? _aircraft;
        private Func<string> _phaseProvider = () => string.Empty;
        private bool _active;
        private bool _detectNative;
        private DateTime _lastDbSync = DateTime.MinValue;
        private static readonly TimeSpan WatchModeDbSyncInterval = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan EngineReapplyThrottle = TimeSpan.FromSeconds(3);

        private SimFailureState? _previous;
        private bool _suctionSeenHealthy;
        private DateTime? _suctionLowSince;
        private DateTime? _reapplyAfter;
        private readonly Dictionary<int, DateTime> _expectEngineFailureUntil = new();

        public event Action<AircraftDefect>? OnDefectRecorded;
        public event Action<string>? OnNativeCrash;
        /// <summary>Correção aplicada pela vigilância/bloqueio (para log e HUD).</summary>
        public event Action<string>? OnEnforcementAction;
        /// <summary>Evento da pane por disjuntor (rearme, salto, dano no chicote, fusível).</summary>
        public event Action<BreakerFaultEvent, AircraftDefect>? OnBreakerEvent;

        public IReadOnlyList<AircraftDefect> OpenDefects => _openDefects;
        public bool IsActive => _active;

        public PersistentFailureService(SimConnectService simConnect, IDbContextFactory<AppDbContext> contextFactory,
            SensorFrameReader? sensorFrames = null, IClock? clock = null,
            IRandomSource? random = null, CircuitBreakerSettings? breakerSettings = null,
            Func<ElectricalMap?>? electricalMap = null)
        {
            _clock = clock ?? SystemClock.Instance;
            _random = random ?? new SystemRandomSource();
            _breakerSettings = breakerSettings ?? new CircuitBreakerSettings();
            _electricalMapProvider = electricalMap;
            _simConnect = simConnect;
            _contextFactory = contextFactory;
            _sensorFrames = sensorFrames;

            // O registro de TOGGLE_* enviados vale para a aeronave carregada no simulador, não para o voo do app:
            // só é limpo quando o sim recarrega a aeronave ou a conexão cai.
            _simConnect.OnAircraftReloaded += OnAircraftReloaded;
            _simConnect.OnConnected += (s, e) => _flapBreakerHoldUntil = _clock.Now + ReapplyDelayAfterLoad;
            _simConnect.OnDisconnected += (s, e) =>
            {
                _togglesApplied.Clear();
                _lastCorrection.Clear();
                _lastSensorFrame = null;
                _breakersOpenedInThisLoad.Clear();
                _flapBreakerFault?.OnSimReloaded();
                _flapBreakerNeedsInitialPull = _flapBreakerFault != null;
                _flapBreakerLastReading = null;
                _flapBreakerPullSentAt = null;
                ClearSecondaryNativeReferences();
            };
        }

        // ------------------------------------------------------------------ consulta

        public List<AircraftDefect> LoadOpenDefects(Guid aircraftId)
        {
            using var context = _contextFactory.CreateDbContext();
            return context.AircraftDefects.AsNoTracking()
                .Where(d => d.PilotAircraftId == aircraftId && !d.IsResolved)
                .OrderBy(d => d.DetectedAtUtc)
                .ToList();
        }

        // ------------------------------------------------------------------ ciclo de vida

        /// <summary>
        /// detectNative = true: voo monitorado (detecta e grava panes nativas).
        /// detectNative = false: modo vigia, fora do voo (avião em solo, NO-GO, recém-carregado no sim):
        /// só mantém as panes abertas e acompanha o banco para refletir reparos feitos na oficina.
        /// </summary>
        public void Start(PilotAircraft aircraft, Func<string> phaseProvider, bool detectNative = true)
        {
            bool sameAircraft = _aircraft?.Id == aircraft.Id;
            var previousOpen = sameAircraft ? _openDefects.ToList() : new List<AircraftDefect>();
            Stop();

            _aircraft = aircraft;
            _phaseProvider = phaseProvider;
            _detectNative = detectNative;
            _openDefects.Clear();
            _openDefects.AddRange(WithUnsaved(LoadOpenDefects(aircraft.Id), previousOpen));
            _lastDbSync = _clock.Now;
            ReleaseResolved(previousOpen);
            _lastCorrection.Clear();
            _nativeFlapFailedById.Clear();
            _nativeFlapFailed = false;
            _previous = null;
            _suctionSeenHealthy = false;
            _suctionLowSince = null;
            _reapplyAfter = null;
            _expectEngineFailureUntil.Clear();
            _lastSensorFrame = null;
            ClearSecondaryNativeReferences();

            _simConnect.OnFailureStateReceived += OnFailureState;
            _simConnect.OnMaskedEvent += OnMaskedEvent;
            _simConnect.OnCircuitBreakerReceived += OnCircuitBreakerReceived;
            if (_sensorFrames != null)
            {
                if (_detectNative) _nativeWear.Reset();
                _sensorFrames.OnFrame += OnSensorFrame;
            }
            _active = true;

            ApplyAll();
        }

        public void Stop()
        {
            if (!_active) return;
            _simConnect.OnFailureStateReceived -= OnFailureState;
            _simConnect.OnMaskedEvent -= OnMaskedEvent;
            _simConnect.OnCircuitBreakerReceived -= OnCircuitBreakerReceived;
            if (_sensorFrames != null) _sensorFrames.OnFrame -= OnSensorFrame;
            ResetFlapBreakerWatch();
            _simConnect.SetMaskedEvents(Array.Empty<string>());
            _simConnect.SetPersistentToggles(Array.Empty<string>());
            _active = false;
        }

        /// <summary>
        /// O addon vai derrubar o motor por um efeito transitório (carb icing, stall de compressor):
        /// a borda de ENG FAILED que vem em seguida não é uma pane nativa nova.
        /// </summary>
        public void ExpectEngineFailureFromAddon(int engineIndex = 1)
        {
            _expectEngineFailureUntil[DefectCatalog.EffectiveEngine(engineIndex)] = _clock.Now.AddSeconds(5);
        }

        private bool IsExpectingEngineFailure(int engine) =>
            _expectEngineFailureUntil.TryGetValue(engine, out var until) && _clock.Now <= until;

        private static string DefectKey(string code, int engineIndex) =>
            DefectCatalog.IsPerEngine(code) ? $"{code}#{DefectCatalog.EffectiveEngine(engineIndex)}" : code;

        private static bool SameDefectSlot(AircraftDefect defect, string code, int engineIndex) =>
            defect.Code == code &&
            (!DefectCatalog.IsPerEngine(code) ||
             DefectCatalog.EffectiveEngine(defect.EngineIndex) == DefectCatalog.EffectiveEngine(engineIndex));

        private void ClearSecondaryNativeReferences()
        {
            _prevEngineFailed.Clear();
            _prevEngineOnFire.Clear();
            _prevEngineDamage.Clear();
        }

        private static bool TryRead(IReadOnlyDictionary<string, double> values, string key, out double value) =>
            values.TryGetValue(key, out value) && !double.IsNaN(value);

        private List<AircraftDefect> WithUnsaved(List<AircraftDefect> fromDb, IEnumerable<AircraftDefect> inMemory)
        {
            lock (_dbPendingLock)
            {
                fromDb.RemoveAll(d => _resolving.Contains(d.Id));
                var ids = fromDb.Select(d => d.Id).ToHashSet();
                fromDb.AddRange(inMemory.Where(d => _unsaved.Contains(d.Id) && !_resolving.Contains(d.Id) && !ids.Contains(d.Id)));
                return fromDb;
            }
        }

        // ------------------------------------------------------------------ registro

        /// <summary>
        /// Grava uma pane. Retorna null se já existe pane aberta com o mesmo código (e mesmo motor nos códigos por motor).
        /// </summary>
        public AircraftDefect? Record(string code, DefectOrigin origin, string cause, double? parameter = null,
            string? title = null, string? description = null, bool alreadyInjected = false, bool? isGrounding = null,
            int engineIndex = 0)
        {
            if (_aircraft == null) return null;
            if (_openDefects.Any(d => SameDefectSlot(d, code, engineIndex))) return null;

            var spec = DefectCatalog.Get(code);
            double param = parameter ?? DefaultParameterFor(code);
            int storedEngine = DefectCatalog.IsPerEngine(code) && engineIndex > 0
                ? DefectCatalog.EffectiveEngine(engineIndex)
                : 0;

            var defect = new AircraftDefect
            {
                Id = Guid.NewGuid(),
                PilotAircraftId = _aircraft.Id,
                Code = code,
                Origin = origin,
                Title = string.IsNullOrWhiteSpace(title) ? DefectCatalog.TitleFor(code, engineIndex) : title,
                Description = description ?? string.Empty,
                Cause = cause,
                FlightPhase = _phaseProvider(),
                IsGrounding = isGrounding ?? spec.IsGrounding,
                RepairCost = DefectCatalog.CalculateRepairCost(code, _aircraft.AircraftType?.PurchasePrice ?? 0),
                Parameter = param,
                EngineIndex = storedEngine,
                DetectedAtUtc = _clock.UtcNow
            };

            _openDefects.Add(defect);
            if (alreadyInjected)
            {
                string key = DefectKey(code, storedEngine);
                _togglesApplied.Add(key);
                _lastCorrection[key] = _clock.Now;
            }

            // Gravar já (anti save-scum): se o sim cair agora, a pane continua lá
            lock (_dbPendingLock)
            {
                _unsaved.Add(defect.Id);
            }
            var saveTask = SaveAsync(defect);
            lock (_dbPendingLock)
            {
                if (!saveTask.IsCompleted) _saveTasks[defect.Id] = saveTask;
            }

            if (_active) ApplyAll();
            OnDefectRecorded?.Invoke(defect);
            return defect;
        }

        private double DefaultParameterFor(string code)
        {
            if (code == DefectCatalog.FlapCircuit)
            {
                var map = _electricalMapProvider?.Invoke();
                if (map == null || !map.BreakersResettable) return 0;
                return _random.NextDouble() < _breakerSettings.TransientChance ? 1 : 0;
            }
            if ((code == DefectCatalog.FlapLock || code == DefectCatalog.FlapDamage) && _simConnect.CurrentFailureState is { } st)
                return Math.Round(st.FlapsHandleIndex);
            return 0;
        }

        private async Task SaveAsync(AircraftDefect defect)
        {
            try
            {
                await using var context = await _contextFactory.CreateDbContextAsync();
                context.AircraftDefects.Add(defect);
                await context.SaveChangesAsync();
                lock (_dbPendingLock)
                {
                    _unsaved.Remove(defect.Id);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Defects] Falha ao gravar pane {defect.Code}: {ex.Message}");
            }
            finally
            {
                lock (_dbPendingLock)
                {
                    _saveTasks.Remove(defect.Id);
                }
            }
        }

        // ------------------------------------------------------------------ reaplicação e bloqueio

        private void ApplyAll()
        {
            if (!_active) return;

            // Chaves e comandos livres no simulador (sem mascaramento)
            _simConnect.SetMaskedEvents(Array.Empty<string>());

            // Toggles das panes abertas não são desfeitos pelo início de voo (ClearSimFailures)
            _simConnect.SetPersistentToggles(_openDefects
                .Where(d => DefectCatalog.Get(d.Code).Enforcement == DefectEnforcement.NativeToggle)
                .Select(d => DefectCatalog.ToggleEventFor(d.Code, d.EngineIndex))
                .Where(evt => evt != null)!);

            // Panes reaplicadas por evento nativo TOGGLE_* (ou desconexão de alternador via SetAlternatorConnected)
            foreach (var defect in _openDefects)
            {
                int engine = DefectCatalog.EffectiveEngine(defect.EngineIndex);
                if (defect.Code == DefectCatalog.Alternator)
                {
                    _simConnect.SetAlternatorConnected(engine, false);
                    continue;
                }

                var spec = DefectCatalog.Get(defect.Code);
                string? toggleEvent = DefectCatalog.ToggleEventFor(defect.Code, defect.EngineIndex);
                if (spec.Enforcement != DefectEnforcement.NativeToggle || toggleEvent == null) continue;

                string key = DefectKey(defect.Code, defect.EngineIndex);
                if (_togglesApplied.Contains(key)) continue;

                if (defect.Code == DefectCatalog.EngineFailure)
                {
                    // Motor 1: tem leitura de volta (ENG FAILED:1), então é mantido pela vigilância em Enforce().
                    if (engine == 1) continue;

                    // Motores 2..4: usa dmg-eng-failed:n do último SensorFrame; sem leitura, aplica uma vez por carregamento.
                    if (_lastSensorFrame?.Values != null &&
                        TryRead(_lastSensorFrame.Values, $"dmg-eng-failed:{engine}", out double failedVal) &&
                        failedVal >= 0.5)
                    {
                        _togglesApplied.Add(key);
                        continue;
                    }

                    _simConnect.SetFailure(toggleEvent);
                    _togglesApplied.Add(key);
                    _lastCorrection[key] = _clock.Now;
                    OnEnforcementAction?.Invoke($"Pane reaplicada no simulador: {defect.Title}");
                    continue;
                }

                _simConnect.SetFailure(toggleEvent);
                _togglesApplied.Add(key);
                OnEnforcementAction?.Invoke($"Pane reaplicada no simulador: {defect.Title}");
            }

            if (_simConnect.CurrentFailureState is { } state) Enforce(state);
            EnsureFlapBreaker();
        }

        private void OnAircraftReloaded()
        {
            // O sim zerou as falhas. Reaplicar depois que a aeronave terminar de carregar.
            _togglesApplied.Clear();
            _lastCorrection.Clear();
            _previous = null;
            _suctionSeenHealthy = false;
            _suctionLowSince = null;
            _nativeFlapFailedById.Clear();
            _nativeFlapFailed = false;
            _lastSensorFrame = null;
            _breakersOpenedInThisLoad.Clear();
            _flapBreakerFault?.OnSimReloaded();
            _flapBreakerNeedsInitialPull = _flapBreakerFault != null;
            _flapBreakerLastReading = null;
            _flapBreakerPullSentAt = null;
            ClearSecondaryNativeReferences();
            if (_active) _reapplyAfter = _clock.Now + ReapplyDelayAfterLoad;
        }

        private void OnMaskedEvent(string simEvent, uint data)
        {
            // Comandos de alternador e flap não são mais mascarados (comandos do piloto permanecem livres)
        }

        // ------------------------------------------------------------------ vigilância contínua

        private void OnFailureState(SimFailureState state)
        {
            if (!_active) return;

            if (_reapplyAfter.HasValue && _clock.Now >= _reapplyAfter.Value)
            {
                _reapplyAfter = null;
                ApplyAll();
            }

            if (!_detectNative && _clock.Now - _lastDbSync >= WatchModeDbSyncInterval)
            {
                SyncWithDatabase();
            }

            Enforce(state);
            EnsureFlapBreaker();
            if (_detectNative) DetectNative(state);
            _previous = state;
        }

        /// <summary>Modo vigia: pega reparos feitos na oficina (e panes novas) gravados por outros contextos.</summary>
        private void SyncWithDatabase()
        {
            if (_aircraft == null) return;
            _lastDbSync = _clock.Now;
            List<AircraftDefect> fresh;
            try { fresh = WithUnsaved(LoadOpenDefects(_aircraft.Id), _openDefects); }
            catch (Exception ex) { Debug.WriteLine($"[Defects] Falha ao sincronizar: {ex.Message}"); return; }

            var oldIds = _openDefects.Select(d => d.Id).ToHashSet();
            var newIds = fresh.Select(d => d.Id).ToHashSet();
            if (oldIds.SetEquals(newIds)) return;

            var previous = _openDefects.ToList();
            _openDefects.Clear();
            _openDefects.AddRange(fresh);
            ReleaseResolved(previous);
            ApplyAll();
        }

        /// <summary>
        /// Pane reparada na oficina: desfaz no simulador o que o addon tinha injetado por TOGGLE_*
        /// (a vigilância de magneto/flap/alternador simplesmente para de corrigir).
        /// </summary>
        private void ReleaseResolved(List<AircraftDefect> previous)
        {
            foreach (var old in previous)
            {
                if (_openDefects.Any(d => SameDefectSlot(d, old.Code, old.EngineIndex))) continue;

                int engine = DefectCatalog.EffectiveEngine(old.EngineIndex);
                if (old.Code == DefectCatalog.Alternator)
                {
                    _simConnect.SetAlternatorConnected(engine, true);
                    OnEnforcementAction?.Invoke($"Pane reparada, removida do simulador: {old.Title}");
                    continue;
                }

                if (old.Code == DefectCatalog.FlapCircuit)
                {
                    int? index = _flapBreakerIndex ?? _electricalMapProvider?.Invoke()?.CircuitIndex(ElectricalMap.FlapMotor);
                    if (index.HasValue && _breakersOpenedInThisLoad.Remove(index.Value))
                    {
                        _simConnect.SetCircuitBreaker(index.Value, false);
                        OnEnforcementAction?.Invoke($"Pane reparada, removida do simulador: {old.Title}");
                    }
                    ResetFlapBreakerWatch();
                    continue;
                }

                var spec = DefectCatalog.Get(old.Code);
                string? toggleEvent = DefectCatalog.ToggleEventFor(old.Code, old.EngineIndex);
                if (spec.Enforcement != DefectEnforcement.NativeToggle || toggleEvent == null) continue;

                string key = DefectKey(old.Code, old.EngineIndex);
                if (old.Code == DefectCatalog.EngineFailure)
                {
                    if (engine == 1)
                    {
                        if (_simConnect.CurrentFailureState is { } st && st.EngineFailed > 0.5)
                            _simConnect.SendEvent(toggleEvent);
                    }
                    else
                    {
                        _simConnect.ForceClearFailure(toggleEvent);
                    }
                }
                else if (_togglesApplied.Contains(key))
                {
                    // Enviado por este serviço neste carregamento da aeronave: o toggle desfaz
                    _simConnect.SendEvent(toggleEvent);
                }
                _togglesApplied.Remove(key);
                OnEnforcementAction?.Invoke($"Pane reparada, removida do simulador: {old.Title}");
            }
        }

        private void Enforce(SimFailureState state)
        {
            foreach (var defect in _openDefects)
            {
                int engine = DefectCatalog.EffectiveEngine(defect.EngineIndex);
                switch (defect.Code)
                {
                    case DefectCatalog.MagnetoLeft when engine == 1 && state.LeftMagneto > 0.5:
                        if (ShouldCorrect(DefectKey(defect.Code, 1))) _simConnect.WriteMagneto(left: true, on: false, engineIndex: 1);
                        break;

                    case DefectCatalog.MagnetoRight when engine == 1 && state.RightMagneto > 0.5:
                        if (ShouldCorrect(DefectKey(defect.Code, 1))) _simConnect.WriteMagneto(left: false, on: false, engineIndex: 1);
                        break;

                    case DefectCatalog.FlapLock:
                    case DefectCatalog.FlapDamage:
                        double target = FlapSurfaceLock.TargetFraction(defect.Parameter, state.FlapsNumHandlePositions);
                        _simConnect.WriteFlapSurfacePercent(target);
                        break;

                    // Motor inoperante: o sim zera a falha ao reiniciar o voo/recarregar a aeronave.
                    // Se ele aparecer bom, reaplica (TOGGLE só quando a leitura confirma que não está falhado).
                    case DefectCatalog.EngineFailure when engine == 1 && state.EngineFailed < 0.5:
                        string key = DefectKey(defect.Code, 1);
                        if (ShouldCorrect(key, EngineReapplyThrottle))
                        {
                            // Leitura rápida confirma que não está falhado: o toggle não repara nada
                            _simConnect.SendEvent(DefectCatalog.EngineFailureEvent(1));
                            _togglesApplied.Add(key);
                            OnEnforcementAction?.Invoke($"Pane reaplicada no simulador: {defect.Title}");
                        }
                        break;
                }
            }
        }

        // Só com quadro novo (OnSensorFrame): uma leitura velha reenviaria o TOGGLE e repararia o motor.
        private void EnforceSecondaryEngines(SensorFrame frame)
        {
            if (frame.Values == null) return;

            foreach (var defect in _openDefects)
            {
                int engine = DefectCatalog.EffectiveEngine(defect.EngineIndex);
                if (engine < 2) continue;

                string key = DefectKey(defect.Code, engine);
                switch (defect.Code)
                {
                    case DefectCatalog.MagnetoLeft:
                        if (TryRead(frame.Values, $"eng-left-magneto:{engine}", out double leftMag) && leftMag > 0.5)
                        {
                            if (ShouldCorrect(key)) _simConnect.WriteMagneto(left: true, on: false, engineIndex: engine);
                        }
                        break;

                    case DefectCatalog.MagnetoRight:
                        if (TryRead(frame.Values, $"eng-right-magneto:{engine}", out double rightMag) && rightMag > 0.5)
                        {
                            if (ShouldCorrect(key)) _simConnect.WriteMagneto(left: false, on: false, engineIndex: engine);
                        }
                        break;

                    case DefectCatalog.EngineFailure:
                        if (!_reapplyAfter.HasValue &&
                            TryRead(frame.Values, $"dmg-eng-failed:{engine}", out double engFailed) &&
                            engFailed < 0.5 &&
                            ShouldCorrect(key, EngineReapplyThrottle))
                        {
                            _simConnect.SendEvent(DefectCatalog.EngineFailureEvent(engine));
                            _togglesApplied.Add(key);
                            OnEnforcementAction?.Invoke($"Pane reaplicada no simulador: {defect.Title}");
                        }
                        break;
                }
            }
        }

        private bool ShouldCorrect(string key, TimeSpan? throttle = null)
        {
            var now = _clock.Now;
            if (_lastCorrection.TryGetValue(key, out var last) && now - last < (throttle ?? CorrectionThrottle)) return false;
            _lastCorrection[key] = now;
            return true;
        }

        // ------------------------------------------------------------------ disjuntor do flap (F-3c)

        private void ResetFlapBreakerWatch()
        {
            _flapBreakerFault = null;
            _flapBreakerDefectId = null;
            _flapBreakerIndex = null;
            _flapBreakerPullSentAt = null;
            _flapBreakerLastReading = null;
            _flapBreakerNeedsInitialPull = false;
            _simConnect.WatchCircuitBreaker(null);
        }

        private void PullFlapBreaker(int index)
        {
            _flapBreakerPullSentAt = _clock.Now;
            _breakersOpenedInThisLoad.Add(index);
            _simConnect.SetCircuitBreaker(index, true);
        }

        private void EnsureFlapBreaker()
        {
            if (!_active) return;

            var defect = _openDefects.FirstOrDefault(d => d.Code == DefectCatalog.FlapCircuit);
            var map = defect == null ? null : _electricalMapProvider?.Invoke();
            int? index = map?.CircuitIndex(ElectricalMap.FlapMotor);
            if (defect == null || map == null || !index.HasValue)
            {
                ResetFlapBreakerWatch();
                return;
            }

            if (_reapplyAfter.HasValue) return;
            if (_flapBreakerHoldUntil.HasValue)
            {
                if (_clock.Now < _flapBreakerHoldUntil.Value) return;
                _flapBreakerHoldUntil = null;
            }

            if (_flapBreakerFault == null || _flapBreakerDefectId != defect.Id || _flapBreakerIndex != index.Value)
            {
                bool isFuse = !map.BreakersResettable;
                var cause = !isFuse && defect.Parameter >= 0.5 ? BreakerFaultCause.Transient : BreakerFaultCause.Persistent;
                _flapBreakerFault = new CircuitBreakerFault(_breakerSettings, _random, isFuse, cause);
                _flapBreakerDefectId = defect.Id;
                _flapBreakerIndex = index.Value;
                _flapBreakerLastReading = null;
                _flapBreakerPullSentAt = null;
                _flapBreakerNeedsInitialPull = true;
                _simConnect.WatchCircuitBreaker(index.Value);
            }

            if (_flapBreakerNeedsInitialPull)
            {
                _flapBreakerNeedsInitialPull = false;
                if (_flapBreakerFault.Update(null, 0).Pull)
                {
                    PullFlapBreaker(index.Value);
                    return;
                }
            }

            if (_flapBreakerPullSentAt.HasValue && _clock.Now - _flapBreakerPullSentAt.Value > BreakerPullRetryDelay)
            {
                PullFlapBreaker(index.Value);
            }
        }

        private void OnCircuitBreakerReceived(int index, bool open)
        {
            if (!_active) return;

            if (_reapplyAfter.HasValue)
            {
                if (_clock.Now < _reapplyAfter.Value) return;
                _reapplyAfter = null;
                ApplyAll();
                return;
            }

            if (_flapBreakerNeedsInitialPull) return; // quem manda o primeiro comando é o EnsureFlapBreaker
            if (_flapBreakerFault == null || _flapBreakerIndex != index || !_flapBreakerDefectId.HasValue) return;

            var defect = _openDefects.FirstOrDefault(d => d.Id == _flapBreakerDefectId.Value);
            if (defect == null)
            {
                ResetFlapBreakerWatch();
                return;
            }

            if (open) _flapBreakerPullSentAt = null;

            double simSeconds = 0.0;
            if (_flapBreakerLastReading.HasValue && !_simConnect.IsSimPaused)
            {
                double wallSeconds = (_clock.Now - _flapBreakerLastReading.Value).TotalSeconds;
                simSeconds = SimTimeStep.ToSimSeconds(wallSeconds, _simConnect.CurrentData.SimulationRate);
            }
            _flapBreakerLastReading = _clock.Now;

            var update = _flapBreakerFault.Update(open, simSeconds);
            if (update.Pull)
            {
                PullFlapBreaker(index);
            }

            foreach (var ev in update.Events)
            {
                OnEnforcementAction?.Invoke(DescribeBreakerEvent(ev, index));
                if (ev == BreakerFaultEvent.Cleared)
                {
                    HandleFlapBreakerCleared(defect, index);
                }
                OnBreakerEvent?.Invoke(ev, defect);
            }
        }

        private static string DescribeBreakerEvent(BreakerFaultEvent ev, int index) => ev switch
        {
            BreakerFaultEvent.PilotReset => $"Disjuntor do flap (circuito {index}) rearmado pelo piloto.",
            BreakerFaultEvent.Cleared => $"Disjuntor do flap (circuito {index}) manteve-se fechado: falha transitória resolvida.",
            BreakerFaultEvent.TrippedAgain => $"Disjuntor do flap (circuito {index}) saltou novamente: falha persistente.",
            BreakerFaultEvent.HarnessDamaged => $"Insistência no rearme do disjuntor do flap (circuito {index}) danificou o chicote elétrico.",
            BreakerFaultEvent.FuseNotResettable => $"Circuito do flap ({index}) sem rearme no cockpit: reaberto imediatamente.",
            _ => $"Evento no disjuntor do flap (circuito {index}): {ev}."
        };

        private void HandleFlapBreakerCleared(AircraftDefect defect, int index)
        {
            DateTime resolvedAtUtc = _clock.UtcNow;
            defect.IsResolved = true;
            defect.ResolvedAtUtc = resolvedAtUtc;
            _openDefects.RemoveAll(d => d.Id == defect.Id);
            _breakersOpenedInThisLoad.Remove(index);

            Task? pendingSave;
            lock (_dbPendingLock)
            {
                _resolving.Add(defect.Id);
                _saveTasks.TryGetValue(defect.Id, out pendingSave);
            }

            ResetFlapBreakerWatch();
            _ = ResolveDefectAsync(defect.Id, resolvedAtUtc, pendingSave);
        }

        private async Task ResolveDefectAsync(Guid defectId, DateTime resolvedAtUtc, Task? pendingSave)
        {
            try
            {
                if (pendingSave != null) await pendingSave;
                await using var context = await _contextFactory.CreateDbContextAsync();
                var dbDefect = await context.AircraftDefects.FirstOrDefaultAsync(d => d.Id == defectId);
                if (dbDefect != null && !dbDefect.IsResolved)
                {
                    dbDefect.IsResolved = true;
                    dbDefect.ResolvedAtUtc = resolvedAtUtc;
                    await context.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Defects] Falha ao resolver pane {defectId} após rearme: {ex.Message}");
            }
            finally
            {
                lock (_dbPendingLock)
                {
                    _resolving.Remove(defectId);
                    _unsaved.Remove(defectId);
                }
            }
        }

        // ------------------------------------------------------------------ panes nativas

        private void DetectNative(SimFailureState s)
        {
            if (_previous is not { } p) return; // primeira leitura = referência, só bordas contam

            if (Rising(p.EngineFailed, s.EngineFailed))
            {
                if (IsExpectingEngineFailure(1))
                {
                    _togglesApplied.Add(DefectKey(DefectCatalog.EngineFailure, 1));
                }
                else
                {
                    Record(DefectCatalog.EngineFailure, DefectOrigin.Native,
                        "ENG FAILED:1 passou de 0 para 1 (falha do simulador)",
                        description: "O simulador reportou o motor #1 como falhado.", alreadyInjected: true, engineIndex: 1);
                }
            }

            if (Rising(p.EngineOnFire, s.EngineOnFire))
                Record(DefectCatalog.EngineFire, DefectOrigin.Native, "ENG ON FIRE:1 ativo",
                    description: "Fogo no motor reportado pelo simulador.", engineIndex: 1);

            // Motor falhado no sim lê 100% de dano (testado no MSFS 2024): isso é a mesma pane, não um dano parcial.
            bool engineFailedNow = s.EngineFailed >= 0.5 || _openDefects.Any(d => SameDefectSlot(d, DefectCatalog.EngineFailure, 1))
                                   || IsExpectingEngineFailure(1);
            if (!engineFailedNow && p.EngineDamagePercent < EngineDamageThresholdPercent && s.EngineDamagePercent >= EngineDamageThresholdPercent)
                Record(DefectCatalog.EngineDamage, DefectOrigin.Native,
                    "GENERAL ENG DAMAGE PERCENT passou do limite de dano", parameter: Math.Round(s.EngineDamagePercent, 1),
                    description: "Dano interno de motor acumulado no simulador.", engineIndex: 1);

            if (Rising(p.FlapDamage, s.FlapDamage))
                Record(DefectCatalog.FlapDamage, DefectOrigin.Native, "FLAP DAMAGE BY SPEED (flaps estendidos acima da velocidade)",
                    parameter: Math.Round(s.FlapsHandleIndex),
                    description: "O dano de flap do simulador não degrada a aerodinâmica: o addon trava os flaps na posição do dano.");

            if (Rising(p.GearDamage, s.GearDamage))
                Record(DefectCatalog.GearDamage, DefectOrigin.Native, "GEAR DAMAGE BY SPEED (trem estendido acima da velocidade)",
                    description: "Trem de pouso danificado por excesso de velocidade.");

            double prevBrakes = Math.Min(p.BrakeLeftRemaining, p.BrakeRightRemaining);
            double brakes = Math.Min(s.BrakeLeftRemaining, s.BrakeRightRemaining);
            if (prevBrakes >= BrakesWornThresholdPercent && brakes < BrakesWornThresholdPercent)
                Record(DefectCatalog.BrakesWorn, DefectOrigin.Native, "BRAKE WEIGHT REMAINING abaixo do limite de serviço",
                    parameter: Math.Round(brakes, 1), description: "Pastilhas de freio abaixo do limite de serviço.");

            if (p.CrashFlag < 0.5 && s.CrashFlag >= 0.5)
                OnNativeCrash?.Invoke(DescribeCrashFlag(s.CrashFlag));

            DetectVacuumByEffect(s);
        }

        /// <summary>
        /// Pane do wear and tear nativo (plano › 0.1, regra 5; F4.2c): a borda 0 → 1 de WEAR AND TEAR IS FAILED:&lt;id&gt;
        /// vira discrepância. Não passa por ENG FAILED nem GENERAL ENG DAMAGE PERCENT (F1.4c), por isso a leitura própria.
        /// Só em voo monitorado; o modo vigia não detecta panes novas.
        /// </summary>
        private void OnSensorFrame(SensorFrame frame)
        {
            _lastSensorFrame = frame;

            if (frame.Values == null)
            {
                ClearSecondaryNativeReferences();
                return;
            }

            for (int engine = 2; engine <= 4; engine++)
            {
                if (TryRead(frame.Values, $"dmg-eng-failed:{engine}", out double failedVal))
                    _simConnect.ReportEngineFailed(engine, failedVal >= 0.5);
            }

            bool updated = false;
            for (int id = 5; id <= 8; id++)
            {
                string key = $"{NativeWearFailureMap.SensorKeyPrefix}{id}";
                if (frame.Values.TryGetValue(key, out double val) && !double.IsNaN(val))
                {
                    _nativeFlapFailedById[id] = val >= 0.5;
                    updated = true;
                }
            }
            if (updated)
            {
                _nativeFlapFailed = _nativeFlapFailedById.Values.Any(f => f);
            }

            if (!_active) return;

            if (_reapplyAfter.HasValue && _clock.Now >= _reapplyAfter.Value)
            {
                _reapplyAfter = null;
                ApplyAll();
            }

            if (!_detectNative && _clock.Now - _lastDbSync >= WatchModeDbSyncInterval)
            {
                SyncWithDatabase();
            }

            EnforceSecondaryEngines(frame);

            if (!_detectNative || _aircraft == null) return;

            DetectNativeSecondaryEngines(frame.Values);

            foreach (var e in _nativeWear.Update(frame.Values))
            {
                if (e.DefectCode == null)
                {
                    OnEnforcementAction?.Invoke($"Wear and tear do simulador: {e.NativeName} (ID {e.ComponentId}) quebrado, só registro");
                    continue;
                }

                var defect = Record(e.DefectCode, DefectOrigin.Native, NativeWearFailureMap.CauseFor(e.ComponentId, e.NativeName),
                    description: "O desgaste do próprio simulador (wear and tear) quebrou esta peça.");
                if (defect == null)
                    OnEnforcementAction?.Invoke($"Wear and tear do simulador: {e.NativeName} (ID {e.ComponentId}) quebrado; pane {e.DefectCode} já aberta");
            }
        }

        private void DetectNativeSecondaryEngines(IReadOnlyDictionary<string, double> values)
        {
            for (int engine = 2; engine <= 4; engine++)
            {
                bool engineFailedNow = _openDefects.Any(d => SameDefectSlot(d, DefectCatalog.EngineFailure, engine))
                                       || IsExpectingEngineFailure(engine);

                if (TryRead(values, $"dmg-eng-failed:{engine}", out double failedNow))
                {
                    if (failedNow >= 0.5) engineFailedNow = true;
                    if (_prevEngineFailed.TryGetValue(engine, out double prevFailed) && Rising(prevFailed, failedNow))
                    {
                        if (IsExpectingEngineFailure(engine))
                        {
                            _togglesApplied.Add(DefectKey(DefectCatalog.EngineFailure, engine));
                        }
                        else
                        {
                            Record(DefectCatalog.EngineFailure, DefectOrigin.Native,
                                $"ENG FAILED:{engine} passou de 0 para 1 (falha do simulador)",
                                description: $"O simulador reportou o motor #{engine} como falhado.",
                                alreadyInjected: true, engineIndex: engine);
                        }
                    }
                    _prevEngineFailed[engine] = failedNow;
                }
                else
                {
                    _prevEngineFailed.Remove(engine);
                }

                if (TryRead(values, $"dmg-eng-on-fire:{engine}", out double fireNow))
                {
                    if (_prevEngineOnFire.TryGetValue(engine, out double prevFire) && Rising(prevFire, fireNow))
                    {
                        Record(DefectCatalog.EngineFire, DefectOrigin.Native,
                            $"ENG ON FIRE:{engine} ativo",
                            description: $"Fogo no motor #{engine} reportado pelo simulador.",
                            engineIndex: engine);
                    }
                    _prevEngineOnFire[engine] = fireNow;
                }
                else
                {
                    _prevEngineOnFire.Remove(engine);
                }

                if (TryRead(values, $"dmg-general-eng-damage-percent:{engine}", out double dmgNow))
                {
                    if (_prevEngineDamage.TryGetValue(engine, out double prevDmg) &&
                        !engineFailedNow &&
                        prevDmg < EngineDamageThresholdPercent &&
                        dmgNow >= EngineDamageThresholdPercent)
                    {
                        Record(DefectCatalog.EngineDamage, DefectOrigin.Native,
                            $"GENERAL ENG DAMAGE PERCENT:{engine} passou do limite de dano",
                            parameter: Math.Round(dmgNow, 1),
                            description: $"Dano interno no motor #{engine} acumulado no simulador.",
                            engineIndex: engine);
                    }
                    _prevEngineDamage[engine] = dmgNow;
                }
                else
                {
                    _prevEngineDamage.Remove(engine);
                }
            }
        }

        /// <summary>
        /// Panes do menu de falhas não têm variável de leitura: detectar pelo efeito.
        /// Só vale para aeronaves que já mostraram sucção normal neste carregamento (glass cockpits ficam sempre em 0).
        /// </summary>
        private void DetectVacuumByEffect(SimFailureState s)
        {
            bool running = s.EngineCombustion > 0.5;
            if (running && s.SuctionPressure >= SuctionHealthyInHg) _suctionSeenHealthy = true;

            if (_suctionSeenHealthy && running && s.SuctionPressure < SuctionFailedInHg)
            {
                _suctionLowSince ??= _clock.Now;
                if (_clock.Now - _suctionLowSince.Value >= SuctionLowConfirmation)
                {
                    Record(DefectCatalog.Vacuum, DefectOrigin.Native,
                        $"SUCTION PRESSURE {s.SuctionPressure:F1} inHg com motor funcionando",
                        description: "Perda de vácuo detectada pelo efeito (falha do menu do simulador).", alreadyInjected: true);
                    _suctionLowSince = null;
                }
            }
            else
            {
                _suctionLowSince = null;
            }
        }

        private static bool Rising(double before, double now) => before < 0.5 && now >= 0.5;

        private static string DescribeCrashFlag(double flag) => (int)Math.Round(flag) switch
        {
            2 => "Colisão com montanha",
            4 => "Acidente (geral)",
            6 => "Colisão com prédio",
            8 => "Pouso/impacto na água",
            10 => "Pouso de barriga (trem recolhido)",
            11 => "Sobrecarga estrutural",
            12 => "Colisão com prédio",
            13 => "Colisão com aeronave",
            14 => "Colisão com caminhão de combustível",
            _ => $"Acidente (CRASH FLAG {flag:F0})"
        };
    }
}
