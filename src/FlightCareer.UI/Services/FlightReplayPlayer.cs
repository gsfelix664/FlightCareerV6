using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using FlightCareer.Infrastructure.Services;

namespace FlightCareer.UI.Services
{
    /// <summary>
    /// Reproduz no app um voo gravado pelo REC (<c>-input.jsonl.gz</c>) pelo modo Debug do
    /// <see cref="SimConnectService"/>: o <c>FlightMonitor</c> real recebe os mesmos pacotes do voo
    /// (TP-0 de docs/plans/piloto-teste-automatico.md).
    /// Fluxo: carregar → preparar (o avião fica parado no ponto escolhido, repetindo o estado a cada 1 s,
    /// para o piloto aceitar a missão e iniciar o voo no app) → reproduzir a k× → no fim, segura o último
    /// estado até parar (o fim de voo do app espera alguns segundos de relógio).
    /// A k×, os pacotes saem k× mais rápido e a SIMULATION RATE é multiplicada por k, como no MSFS acelerado.
    /// Roda na thread da interface, como as mensagens reais do SimConnect.
    /// </summary>
    public sealed class FlightReplayPlayer
    {
        private readonly SimConnectService _sim;
        private CancellationTokenSource? _cts;
        private TaskCompletionSource? _continue;

        // Último estado conhecido de cada tipo (repetido enquanto segura)
        private SimTelemetry? _lastTel;
        private SimFuelState? _lastFuel;
        private SimWeightState? _lastWeight;
        private SimIntegrityState? _lastIntegrity;

        /// <summary>
        /// Há uma reprodução em andamento: o briefing não bloqueia por combustível e carga, que vêm do
        /// voo gravado e não do hangar/missão atuais (avião e aeródromo continuam conferidos).
        /// </summary>
        public static bool IsReplayActive { get; private set; }

        public SimInputLog? Log { get; private set; }
        public string? FilePath { get; private set; }
        public bool IsRunning => _cts != null;
        public bool IsHolding { get; private set; }
        public double PositionSeconds { get; private set; }
        public string Status { get; private set; } = "Nenhum voo carregado";

        /// <summary>Mudou posição ou estado (chamado na thread da interface).</summary>
        public event Action? StateChanged;

        public FlightReplayPlayer(SimConnectService sim)
        {
            _sim = sim ?? throw new ArgumentNullException(nameof(sim));
        }

        public void Load(string path)
        {
            Stop();
            Log = SimInputLogReader.Read(path);
            FilePath = path;
            PositionSeconds = 0;
            Status = $"Carregado: {Log.Entries.Count} pacotes, {Log.DurationSeconds / 60.0:F1} min, {Log.Marks.Count} marcadores"
                     + (Log.SkippedLines > 0 ? $" ({Log.SkippedLines} linhas ilegíveis)" : string.Empty);
            StateChanged?.Invoke();
        }

        /// <summary>
        /// Começa segurando o estado em <paramref name="startOffset"/>; <see cref="Continue"/> solta a reprodução.
        /// </summary>
        public async Task RunAsync(double startOffset, double speed)
        {
            if (Log == null || IsRunning) return;
            if (_sim.IsSimLinked)
            {
                Status = "Feche o MSFS: a reprodução não pode misturar com a telemetria real.";
                StateChanged?.Invoke();
                return;
            }

            speed = Math.Clamp(speed, 1.0, 256.0);
            var cts = new CancellationTokenSource();
            _cts = cts;
            IsReplayActive = true;
            _sim.DebugMode = true;
            _lastTel = null; _lastFuel = null; _lastWeight = null; _lastIntegrity = null;

            try
            {
                int start = Log.IndexAt(startOffset);
                // Estado acumulado até o ponto de partida (sem disparar eventos pontuais)
                for (int i = 0; i < start; i++) Remember(Log.Entries[i]);
                // Sem pacote do avião antes do ponto escolhido (ex.: início da gravação): começa no primeiro
                // que existir, para o app já ver o avião enquanto segura.
                while (_lastTel == null && start < Log.Entries.Count)
                {
                    Remember(Log.Entries[start]);
                    start++;
                }
                if (_lastTel != null)
                {
                    PositionSeconds = start > 0 ? Log.Entries[start - 1].OffsetSeconds : 0;
                }

                _continue = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Status = _lastTel is { } h
                    ? $"Preparado: {h.Title} em {h.Latitude:F4}, {h.Longitude:F4} ({(h.IsOnGround ? "no solo" : "no ar")}). Aceite a missão, clique em Iniciar voo e depois em Reproduzir."
                    : "A gravação não tem pacotes do avião (tel).";
                await HoldAsync(_continue.Task, 1.0, cts.Token);

                Status = $"Reproduzindo a {speed:0.#}×";
                StateChanged?.Invoke();
                var clock = Stopwatch.StartNew();
                double baseOffset = start < Log.Entries.Count ? Log.Entries[start].OffsetSeconds : 0.0;
                double lastNotify = 0;

                for (int i = start; i < Log.Entries.Count; i++)
                {
                    var e = Log.Entries[i];
                    double wait = (e.OffsetSeconds - baseOffset) / speed - clock.Elapsed.TotalSeconds;
                    if (wait > 0.01) await Task.Delay(TimeSpan.FromSeconds(wait), cts.Token);
                    cts.Token.ThrowIfCancellationRequested();

                    Dispatch(e, speed);
                    PositionSeconds = e.OffsetSeconds;
                    if (clock.Elapsed.TotalSeconds - lastNotify >= 0.5)
                    {
                        lastNotify = clock.Elapsed.TotalSeconds;
                        StateChanged?.Invoke();
                    }
                }

                Status = "Fim da gravação: segurando o último estado (o app fecha o voo). Clique em Parar.";
                await HoldAsync(Task.Delay(Timeout.Infinite, cts.Token), 1.0, cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Parado pelo usuário
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FlightReplayPlayer] Erro na reprodução: {ex}");
                Status = $"Erro: {ex.Message}";
            }
            finally
            {
                IsHolding = false;
                IsReplayActive = false;
                _continue = null;
                _cts = null;
                cts.Dispose();
                _sim.ResetDebugInjection();
                _sim.DebugMode = false;
                if (!Status.StartsWith("Erro", StringComparison.Ordinal)) Status = "Parado";
                StateChanged?.Invoke();
            }
        }

        public void Continue() => _continue?.TrySetResult();

        public void Stop() => _cts?.Cancel();

        private async Task HoldAsync(Task until, double rate, CancellationToken ct)
        {
            IsHolding = true;
            StateChanged?.Invoke();
            while (!until.IsCompleted)
            {
                ct.ThrowIfCancellationRequested();
                if (_lastFuel is { } f) _sim.InjectDebugFuel(f);
                if (_lastWeight is { } w) _sim.InjectDebugWeight(w);
                if (_lastIntegrity is { } g) _sim.InjectDebugIntegrity(g);
                if (_lastTel is { } t)
                {
                    t.SimulationRate = rate;
                    _sim.SetDebugData(t);
                }
                await Task.WhenAny(until, Task.Delay(1000, ct));
            }
            IsHolding = false;
        }

        private void Remember(SimInputEntry e)
        {
            switch (e.Kind)
            {
                case "tel": _lastTel = e.As<SimTelemetry>(); break;
                case "fuel": _lastFuel = e.As<SimFuelState>(); break;
                case "weight": _lastWeight = e.As<SimWeightState>(); break;
                case "integrity": _lastIntegrity = e.As<SimIntegrityState>(); break;
            }
        }

        private void Dispatch(SimInputEntry e, double speed)
        {
            switch (e.Kind)
            {
                case "tel":
                    var tel = e.As<SimTelemetry>();
                    _lastTel = tel;
                    tel.SimulationRate = Math.Max(1.0, tel.SimulationRate) * speed;
                    _sim.SetDebugData(tel);
                    break;
                case "fuel":
                    var fuel = e.As<SimFuelState>();
                    _lastFuel = fuel;
                    _sim.InjectDebugFuel(fuel);
                    break;
                case "weight":
                    var weight = e.As<SimWeightState>();
                    _lastWeight = weight;
                    _sim.InjectDebugWeight(weight);
                    break;
                case "integrity":
                    var integrity = e.As<SimIntegrityState>();
                    _lastIntegrity = integrity;
                    _sim.InjectDebugIntegrity(integrity);
                    break;
                case "failure":
                    _sim.InjectDebugFailure(e.As<SimFailureState>());
                    break;
                case "fast":
                    _sim.InjectDebugFast(e.As<SimFastFlightState>());
                    break;
                case "crash":
                    _sim.InjectDebugCrash();
                    break;
                case "reload":
                    _sim.InjectDebugReload();
                    break;
                case "masked":
                case "observed":
                    string name = e.Data.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                    uint data = e.Data.TryGetProperty("data", out var d) && d.TryGetUInt32(out var v) ? v : 0u;
                    if (name.Length > 0) _sim.InjectDebugPilotEvent(name, data, masked: e.Kind == "masked");
                    break;
                case "mark":
                    Debug.WriteLine($"[FlightReplayPlayer] Marcador {e.OffsetSeconds:F0}s: {e.Data}");
                    break;
            }
        }
    }
}
