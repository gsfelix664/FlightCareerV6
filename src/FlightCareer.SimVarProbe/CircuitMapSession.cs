using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using FlightCareer.Domain.Sensors.Probe;
using FlightCareer.Domain.Sensors.Probe.Circuits;
using Microsoft.FlightSimulator.SimConnect;

namespace FlightCareer.SimVarProbe
{
    public sealed class CircuitMapConfiguration
    {
        public int MaxCircuit { get; set; } = 60;
        public int SettleMs { get; set; } = 600;
        public string OutputDirectory { get; set; } = string.Empty;
        public bool ReadOnly { get; set; }
        public int? PullCircuit { get; set; }
        public bool Yes { get; set; }
    }

    public sealed class CircuitMapSession : IDisposable
    {
        private const int TitleDefId = 999;
        private const int TitleReqId = 999;

        private const int BaseDefId = 20000;
        private const int BaseWriteDefId = 40000;
        private const int BaseReqId = 100000;

        private readonly CircuitMapConfiguration _config;
        private readonly AutoResetEvent _waitHandle = new(false);
        private readonly CancellationTokenSource _stopCts = new();

        private SimConnect? _simConnect;
        private Thread? _messageLoopThread;
        private volatile bool _connected;
        private volatile bool _stopRequested;

        // Durante a restauração final, o Ctrl+C não pode cancelar as leituras de conferência.
        private volatile bool _restoring;
        private int _nextDefId = BaseDefId;
        private int _nextWriteDefId = BaseWriteDefId;
        private int _nextReqId = BaseReqId;

        private string _aircraftTitle = "MSFS";
        private readonly ManualResetEventSlim _titleReceived = new(false);

        // Definições de leitura (uma por SimVar) e de escrita (uma por variável gravada)
        private readonly Dictionary<string, (ProbeSimConnectId DefId, string Unit)> _readDefs = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ProbeSimConnectId> _writeDefs = new(StringComparer.OrdinalIgnoreCase);

        // Estado compartilhado de leitura fresca (sem cache entre rodadas)
        private readonly ConcurrentDictionary<int, PendingRequest> _pendingRequests = new();
        private readonly ConcurrentDictionary<uint, int> _sendIdToReqId = new();

        // Rastreamento de todas as variáveis alteradas para restauração garantida
        private readonly object _alteredLock = new();
        private readonly Dictionary<string, double> _alteredSimVars = new(StringComparer.OrdinalIgnoreCase);

        private sealed class PendingRequest
        {
            public required string SlotName { get; init; }
            public required RoundCapture Round { get; init; }
        }

        private sealed class RoundCapture : IDisposable
        {
            private readonly object _lock = new();
            private readonly Dictionary<string, double?> _values = new(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _completed = new(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _rejected = new(StringComparer.OrdinalIgnoreCase);
            private readonly ManualResetEventSlim _allDone = new(false);
            private readonly int _expectedCount;

            public RoundCapture(int expectedCount)
            {
                _expectedCount = expectedCount;
                if (expectedCount <= 0)
                {
                    _allDone.Set();
                }
            }

            public void Complete(string slotName, double? value, bool rejected)
            {
                lock (_lock)
                {
                    if (!_completed.Add(slotName))
                    {
                        return;
                    }

                    if (rejected)
                    {
                        _rejected.Add(slotName);
                    }

                    if (value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value))
                    {
                        _values[slotName] = value.Value;
                    }
                    else
                    {
                        _values[slotName] = null;
                    }

                    if (_completed.Count >= _expectedCount)
                    {
                        _allDone.Set();
                    }
                }
            }

            public bool Wait(int timeoutMs, CancellationToken ct)
            {
                try
                {
                    return _allDone.Wait(timeoutMs, ct);
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
            }

            public CircuitSnapshot ToSnapshot(IEnumerable<string> requestedSlots, out HashSet<string> rejectedSlots)
            {
                lock (_lock)
                {
                    var dict = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase);
                    foreach (string slot in requestedSlots)
                    {
                        dict[slot] = _values.TryGetValue(slot, out double? val) ? val : null;
                    }
                    rejectedSlots = new HashSet<string>(_rejected, StringComparer.OrdinalIgnoreCase);
                    return new CircuitSnapshot(dict);
                }
            }

            public HashSet<string> GetCompletedSlots()
            {
                lock (_lock)
                {
                    return new HashSet<string>(_completed, StringComparer.OrdinalIgnoreCase);
                }
            }

            public void Dispose()
            {
                _allDone.Dispose();
            }
        }

        public CircuitMapSession(CircuitMapConfiguration config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        public void RequestStop()
        {
            _stopRequested = true;
            try
            {
                _stopCts.Cancel();
            }
            catch (ObjectDisposedException ex)
            {
                Debug.WriteLine($"[CircuitMap] Cancelamento após Dispose: {ex.Message}");
            }
        }

        public int Run()
        {
            Console.WriteLine("=================================================");
            Console.WriteLine("   FlightCareer SimVarProbe — Mapa de Circuitos  ");
            Console.WriteLine("=================================================");

            if (_config.ReadOnly)
            {
                Console.WriteLine("Modo: Somente leitura (--read-only)");
            }
            else if (_config.PullCircuit.HasValue)
            {
                Console.WriteLine($"Modo: Teste interativo de disjuntor (--pull {_config.PullCircuit.Value})");
            }
            else
            {
                Console.WriteLine($"Modo: Varredura completa (1..{_config.MaxCircuit}, settle {_config.SettleMs} ms)");
            }

            Console.WriteLine("Conectando ao Microsoft Flight Simulator...");
            try
            {
                _simConnect = new SimConnect("FlightCareer SimVarProbe Circuits", IntPtr.Zero, 0, _waitHandle, 0);
            }
            catch (COMException ex)
            {
                Console.Error.WriteLine($"Não foi possível conectar ao Microsoft Flight Simulator: {ex.Message} (HRESULT 0x{ex.ErrorCode:X8})");
                Console.Error.WriteLine("Verifique se o simulador está aberto e com uma aeronave carregada.");
                return 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Erro inesperado na conexão SimConnect: {ex.Message}");
                return 1;
            }

            _connected = true;
            _simConnect.OnRecvOpen += (_, _) => Debug.WriteLine("[CircuitMap] Conectado ao MSFS.");
            _simConnect.OnRecvQuit += (_, _) =>
            {
                Console.WriteLine("\n[SimConnect] O simulador foi encerrado.");
                _connected = false;
                RequestStop();
            };
            _simConnect.OnRecvException += SimConnect_OnRecvException;
            _simConnect.OnRecvSimobjectData += SimConnect_OnRecvSimobjectData;

            _messageLoopThread = new Thread(MessageLoop)
            {
                IsBackground = true,
                Name = "SimVarProbe-Circuits-Loop"
            };
            _messageLoopThread.Start();

            int exitCode;
            bool restoreOk = true;
            try
            {
                RequestAircraftTitle();
                _titleReceived.Wait(500, _stopCts.Token);
                Console.WriteLine($"Aeronave: {_aircraftTitle}");
                Console.WriteLine();

                if (_config.ReadOnly)
                {
                    exitCode = RunReadOnly();
                }
                // Trava de segurança obrigatória antes de qualquer escrita (inclusive --pull)
                else if (!CheckSafety())
                {
                    exitCode = 2;
                }
                else if (_config.PullCircuit.HasValue)
                {
                    exitCode = RunPullSingle(_config.PullCircuit.Value);
                }
                else
                {
                    exitCode = RunFullScan();
                }
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("\n[Circuits] Operação interrompida pelo usuário.");
                exitCode = 0;
            }
            finally
            {
                if (!_config.ReadOnly)
                {
                    restoreOk = RestoreAllPending();
                }

                DisconnectSimConnect();
                if (!restoreOk)
                {
                    Console.Error.WriteLine("[Circuits] ERRO: Nem todas as variáveis alteradas puderam ser confirmadas como restauradas (código 3).");
                }
            }

            return restoreOk ? exitCode : 3;
        }

        private int RunReadOnly()
        {
            var existingTypes = ReadExistingCircuitTypes();
            Console.WriteLine($"Tipos declarados por ELECTRICAL CIRCUIT EXISTS: {existingTypes.Count}");
            foreach (int t in existingTypes)
            {
                string label = CircuitTypeCatalog.ByNumber.TryGetValue(t, out var ct)
                    ? $"{ct.SdkName} ({ct.MapKey})"
                    : $"TIPO_{t}";
                Console.WriteLine($"  - [{t:D2}] {label}");
            }

            Console.WriteLine();
            Console.WriteLine($"Estado atual dos circuitos 1..{_config.MaxCircuit}:");
            Console.WriteLine("Circ | Pulled | Conn | Switch | On  | Volts  | Amps");
            Console.WriteLine("-----+--------+------+--------+-----+--------+-------");

            bool anyVoltage = false;
            for (int n = 1; n <= _config.MaxCircuit && !_stopRequested && _connected; n++)
            {
                var snap = ReadSnapshotFresh(GetCircuitSlots(n), 1000);
                double? pulled = snap.Get($"CIRCUIT BREAKER PULLED:{n}");
                double? conn = snap.Get($"CIRCUIT CONNECTION ON:{n}");
                double? sw = snap.Get($"CIRCUIT SWITCH ON:{n}");
                double? on = snap.Get($"CIRCUIT ON:{n}");
                double? volts = snap.Get($"ELECTRICAL CIRCUIT VOLTAGE:{n}");
                double? amps = snap.Get($"ELECTRICAL CIRCUIT AMPS:{n}");

                if (volts.HasValue && volts.Value > 0.1)
                {
                    anyVoltage = true;
                }

                Console.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0,4} | {1,6} | {2,4} | {3,6} | {4,3} | {5,6} | {6,6}",
                    n,
                    FmtBool(pulled),
                    FmtBool(conn),
                    FmtBool(sw),
                    FmtBool(on),
                    FmtNum(volts, "F1"),
                    FmtNum(amps, "F2")));
            }

            if (!anyVoltage)
            {
                Console.WriteLine();
                Console.WriteLine("AVISO: Tensão 0 em todos os circuitos. Ligue bateria/aviônicos antes da varredura real.");
            }

            return 0;
        }

        private int RunPullSingle(int circuit)
        {
            string breakerSlot = $"CIRCUIT BREAKER PULLED:{circuit}";
            string onSlot = $"CIRCUIT ON:{circuit}";
            string ampsSlot = $"ELECTRICAL CIRCUIT AMPS:{circuit}";

            var initial = ReadSnapshotFresh(new (string, string)[]
            {
                (breakerSlot, "Bool"),
                (onSlot, "Bool"),
                (ampsSlot, "amperes"),
                ($"ELECTRICAL CIRCUIT VOLTAGE:{circuit}", "volts")
            }, 1500);

            double? origPulled = initial.Get(breakerSlot);
            if (!origPulled.HasValue)
            {
                Console.Error.WriteLine($"Não foi possível ler {breakerSlot} do simulador.");
                return 1;
            }

            Console.WriteLine($"Estado inicial do circuito {circuit}: Pulled={FmtBool(origPulled)}, On={FmtBool(initial.Get(onSlot))}, Volts={FmtNum(initial.Get($"ELECTRICAL CIRCUIT VOLTAGE:{circuit}"), "F1")}, Amps={FmtNum(initial.Get(ampsSlot), "F2")}");

            if (!ConfirmProceed("Certifique-se de que bateria, aviônicos, luzes e pitot estão ligados para observar o circuito e pressione Enter..."))
            {
                return 0;
            }

            // O piloto pode ter mexido no avião enquanto o console esperava o Enter.
            if (!CheckSafety())
            {
                return 2;
            }

            WriteAndTrack(breakerSlot, "Bool", origPulled.Value, 1.0);
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {breakerSlot} gravado para 1. Rearme no cockpit 3D para testar; Enter restaura e sai.");

            double? lastPulled = null;
            double? lastOn = null;
            double? lastAmps = null;

            using var enterSignal = new ManualResetEventSlim(false);
            var inputThread = new Thread(() =>
            {
                try
                {
                    Console.ReadLine();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[CircuitMap] ReadLine no --pull: {ex.Message}");
                }
                finally
                {
                    enterSignal.Set();
                }
            })
            {
                IsBackground = true,
                Name = "SimVarProbe-Pull-Enter"
            };
            inputThread.Start();

            while (!_stopRequested && _connected && !enterSignal.IsSet)
            {
                var snap = ReadSnapshotFresh(new (string, string)[]
                {
                    (breakerSlot, "Bool"),
                    (onSlot, "Bool"),
                    (ampsSlot, "amperes")
                }, 500);

                double? p = snap.Get(breakerSlot);
                double? o = snap.Get(onSlot);
                double? a = snap.Get(ampsSlot);

                if (Changed(lastPulled, p, 0.5) || Changed(lastOn, o, 0.5) || Changed(lastAmps, a, 0.01))
                {
                    Console.WriteLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "[{0:HH:mm:ss.fff}] Pulled={1} | On={2} | Amps={3}",
                        DateTime.Now,
                        FmtBool(p),
                        FmtBool(o),
                        FmtNum(a, "F2")));
                    lastPulled = p;
                    lastOn = o;
                    lastAmps = a;
                }

                Thread.Sleep(100);
            }

            // A restauração e o código 3 ficam no finally de Run (vale também para Ctrl+C).
            return 0;
        }

        private int RunFullScan()
        {
            var existingTypes = ReadExistingCircuitTypes();
            Console.WriteLine($"Tipos declarados por ELECTRICAL CIRCUIT EXISTS: {existingTypes.Count}");

            // Verifica tensão inicial para orientar o piloto
            bool anyVoltage = false;
            var voltageSlots = Enumerable.Range(1, _config.MaxCircuit)
                .Select(n => ($"ELECTRICAL CIRCUIT VOLTAGE:{n}", "volts"))
                .ToList();
            var voltageSnap = ReadSnapshotBatched(voltageSlots, batchSize: 40, timeoutMs: 1200);
            foreach (var item in voltageSlots)
            {
                double? v = voltageSnap.Get(item.Item1);
                if (v.HasValue && v.Value > 0.1)
                {
                    anyVoltage = true;
                    break;
                }
            }

            Console.WriteLine();
            Console.WriteLine("ATENÇÃO: Ligue bateria, aviônicos, luzes externas/internas e aquecimento do pitot");
            Console.WriteLine("(sem energia não há evidência em CIRCUIT ... ON / LIGHT ... ON).");
            if (!anyVoltage)
            {
                Console.WriteLine("AVISO: Tensão 0 em todos os circuitos agora — se continuar sem energia, o mapa sairá pobre.");
            }

            if (!ConfirmProceed("Pressione Enter para iniciar a varredura dos circuitos (Ctrl+C aborta e restaura)..."))
            {
                return 0;
            }

            // Valida uma única vez quais SimVars de evidência o simulador aceita
            Console.WriteLine("Validando SimVars de evidência...");
            var candidateEvidenceSlots = CircuitTypeCatalog.BuildEvidenceSlotNames(maxLocalIndex: 4)
                .Select(s => (Slot: s, Unit: "Bool"))
                .ToList();
            var acceptedEvidenceSlots = ValidateAcceptedSlots(candidateEvidenceSlots);
            Console.WriteLine($"Slots de evidência aceitos pelo simulador: {acceptedEvidenceSlots.Count}/{candidateEvidenceSlots.Count}");

            var trialResults = new List<CircuitTrialResult>();
            int exitCode = 0;

            for (int n = 1; n <= _config.MaxCircuit && !_stopRequested && _connected; n++)
            {
                if (!CheckSafety())
                {
                    exitCode = 2;
                    break;
                }

                var circuitSlots = GetCircuitSlots(n);
                var allRoundSlots = new List<(string Slot, string Unit)>(circuitSlots.Count + acceptedEvidenceSlots.Count);
                allRoundSlots.AddRange(circuitSlots);
                allRoundSlots.AddRange(acceptedEvidenceSlots);

                // --- Método 1: Breaker ---
                var beforeBreaker = ReadSnapshotBatched(allRoundSlots, batchSize: 60, timeoutMs: 1200);
                double? origPulled = beforeBreaker.Get($"CIRCUIT BREAKER PULLED:{n}");
                double? origConn = beforeBreaker.Get($"CIRCUIT CONNECTION ON:{n}");
                double? origSwitch = beforeBreaker.Get($"CIRCUIT SWITCH ON:{n}");
                double? origVolt = beforeBreaker.Get($"ELECTRICAL CIRCUIT VOLTAGE:{n}");

                bool breakerTested = false;
                bool breakerAccepted = false;

                if (origPulled.HasValue && origPulled.Value < 0.5)
                {
                    breakerTested = true;
                    var res = ExecuteSingleTrial(
                        n,
                        CircuitTrialMethod.Breaker,
                        $"CIRCUIT BREAKER PULLED:{n}",
                        origPulled.Value,
                        targetValue: 1.0,
                        beforeBreaker,
                        allRoundSlots);
                    trialResults.Add(res);
                    breakerAccepted = res.WriteAccepted;
                    PrintTrialLine(res);
                    if (!EnsureRestored(res, $"CIRCUIT BREAKER PULLED:{n}", origPulled.Value))
                    {
                        break;
                    }
                }
                else
                {
                    Console.WriteLine($"[Circuito {n,2}] Breaker: pulado (já puxado ou sem leitura).");
                }

                if (_stopRequested || !_connected)
                {
                    break;
                }

                // Se Breaker não pegou e tensão=0, conexão=0, chave=0 -> circuito inexistente
                bool looksNonExistent =
                    (!breakerTested || !breakerAccepted) &&
                    (!origVolt.HasValue || origVolt.Value < 0.1) &&
                    (!origConn.HasValue || origConn.Value < 0.5) &&
                    (!origSwitch.HasValue || origSwitch.Value < 0.5);

                if (looksNonExistent)
                {
                    Console.WriteLine($"[Circuito {n,2}] Inexistente (escrita recusada e V/Conn/Switch = 0); Connection pulado.");
                    continue;
                }

                // --- Método 2: Connection ---
                var beforeConn = ReadSnapshotBatched(allRoundSlots, batchSize: 60, timeoutMs: 1200);
                double? connNow = beforeConn.Get($"CIRCUIT CONNECTION ON:{n}");

                if (connNow.HasValue && connNow.Value >= 0.5)
                {
                    var res = ExecuteSingleTrial(
                        n,
                        CircuitTrialMethod.Connection,
                        $"CIRCUIT CONNECTION ON:{n}",
                        connNow.Value,
                        targetValue: 0.0,
                        beforeConn,
                        allRoundSlots);
                    trialResults.Add(res);
                    PrintTrialLine(res);
                    if (!EnsureRestored(res, $"CIRCUIT CONNECTION ON:{n}", connNow.Value))
                    {
                        break;
                    }
                }
                else
                {
                    Console.WriteLine($"[Circuito {n,2}] Connection: pulado (já desconectado ou sem leitura).");
                }
            }

            var buildResult = ElectricalMapBuilder.Build(trialResults, existingTypes);
            string outputDir = SetupOutputDirectory();

            string csvPath = Path.Combine(outputDir, "circuits-report.csv");
            string jsonPath = Path.Combine(outputDir, "electrical-map.json");

            string csvContent = CircuitMapReportWriter.GenerateCsv(trialResults);
            File.WriteAllText(csvPath, csvContent, ProbeCsvWriter.Utf8WithBom);

            string jsonContent = CircuitMapReportWriter.GenerateElectricalMapJson(
                buildResult,
                _aircraftTitle,
                DateOnly.FromDateTime(DateTime.Now));
            File.WriteAllText(jsonPath, jsonContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            PrintSummary(trialResults, buildResult, outputDir, csvPath, jsonPath);

            return exitCode;
        }

        /// <summary>
        /// Se a variável não voltou, tenta de novo; se ainda assim não voltar, a varredura para
        /// (não deixa outros disjuntores puxados). O código 3 sai da restauração final.
        /// </summary>
        private bool EnsureRestored(CircuitTrialResult result, string controlSlot, double originalValue)
        {
            if (result.Restored)
            {
                return true;
            }

            // Ctrl+C ou simulador fechado: quem restaura e confere é o finally de Run.
            if (_stopRequested || !_connected)
            {
                return false;
            }

            if (RestoreAndVerify(controlSlot, originalValue))
            {
                return true;
            }

            Console.Error.WriteLine("[Circuits] Varredura interrompida: o simulador não aceitou restaurar o circuito.");
            return false;
        }

        private CircuitTrialResult ExecuteSingleTrial(
            int circuit,
            CircuitTrialMethod method,
            string controlSlot,
            double originalValue,
            double targetValue,
            CircuitSnapshot beforeSnapshot,
            IReadOnlyList<(string Slot, string Unit)> allRoundSlots)
        {
            WriteAndTrack(controlSlot, "Bool", originalValue, targetValue);

            // Espera a mudança até 1 s, depois settle-ms
            WaitUntilControlValue(controlSlot, expectedHigh: targetValue >= 0.5, timeoutMs: 1000);
            SleepInterruptible(_config.SettleMs);

            var duringSnapshot = _connected
                ? ReadSnapshotBatched(allRoundSlots, batchSize: 60, timeoutMs: 1200)
                : CircuitSnapshot.Empty;

            // Restaura o valor original lido
            if (_connected)
            {
                WriteSimVar(controlSlot, "Bool", originalValue);
                WaitUntilControlValue(controlSlot, expectedHigh: originalValue >= 0.5, timeoutMs: 1000);
                SleepInterruptible(_config.SettleMs);
            }

            var afterSnapshot = _connected
                ? ReadSnapshotBatched(allRoundSlots, batchSize: 60, timeoutMs: 1200)
                : CircuitSnapshot.Empty;

            var trial = new CircuitTrial(circuit, method, beforeSnapshot, duringSnapshot, afterSnapshot);
            var result = CircuitMapAnalyzer.Analyze(trial);

            if (result.Restored)
            {
                lock (_alteredLock)
                {
                    _alteredSimVars.Remove(controlSlot);
                }
            }

            return result;
        }

        private void WaitUntilControlValue(string slot, bool expectedHigh, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs && (!_stopRequested || _restoring) && _connected)
            {
                var snap = ReadSnapshotFresh(new[] { (slot, "Bool") }, 300);
                double? val = snap.Get(slot);
                if (val.HasValue && (val.Value >= 0.5) == expectedHigh)
                {
                    return;
                }
                Thread.Sleep(50);
            }
        }

        private void SleepInterruptible(int ms)
        {
            if (ms <= 0) return;
            if (_restoring)
            {
                Thread.Sleep(ms);
                return;
            }
            try
            {
                _stopCts.Token.WaitHandle.WaitOne(ms);
            }
            catch (ObjectDisposedException ex)
            {
                Debug.WriteLine($"[CircuitMap] Sleep após Dispose: {ex.Message}");
            }
        }

        private bool CheckSafety()
        {
            var snap = ReadSnapshotFresh(CircuitSafetyEvaluator.RequiredSlots, 2000);
            var safety = CircuitSafetyEvaluator.Evaluate(snap);
            if (!safety.IsSafe)
            {
                Console.Error.WriteLine("CONDIÇÃO DE SEGURANÇA NÃO ATENDIDA — nada mais será gravado:");
                foreach (string reason in safety.Reasons)
                {
                    Console.Error.WriteLine($"  - {reason}");
                }
                return false;
            }

            return true;
        }

        private IReadOnlyList<int> ReadExistingCircuitTypes()
        {
            var slots = Enumerable.Range(2, 69)
                .Select(t => ($"ELECTRICAL CIRCUIT EXISTS:{t}", "Bool"))
                .ToList();

            var snap = ReadSnapshotBatched(slots, batchSize: 40, timeoutMs: 1200);
            var existing = new List<int>();
            for (int t = 2; t <= 70; t++)
            {
                double? val = snap.Get($"ELECTRICAL CIRCUIT EXISTS:{t}");
                if (val.HasValue && val.Value >= 0.5)
                {
                    existing.Add(t);
                }
            }
            return existing;
        }

        private IReadOnlyList<(string Slot, string Unit)> ValidateAcceptedSlots(
            IReadOnlyList<(string Slot, string Unit)> candidates)
        {
            var accepted = new List<(string Slot, string Unit)>();
            const int batchSize = 80;

            for (int i = 0; i < candidates.Count && !_stopRequested && _connected; i += batchSize)
            {
                var batch = candidates.Skip(i).Take(batchSize).ToList();
                var snap = ReadSnapshotFreshWithRejected(batch, 1500, out var rejected, out var completed);
                foreach (var item in batch)
                {
                    if (completed.Contains(item.Slot) &&
                        !rejected.Contains(item.Slot) &&
                        snap.Get(item.Slot).HasValue)
                    {
                        accepted.Add(item);
                    }
                }
            }

            return accepted;
        }

        private CircuitSnapshot ReadSnapshotBatched(
            IReadOnlyList<(string Slot, string Unit)> slots,
            int batchSize,
            int timeoutMs)
        {
            var merged = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < slots.Count && _connected; i += batchSize)
            {
                var batch = slots.Skip(i).Take(batchSize).ToList();
                var part = ReadSnapshotFresh(batch, timeoutMs);
                foreach (var kvp in part.Values)
                {
                    merged[kvp.Key] = kvp.Value;
                }
            }
            return new CircuitSnapshot(merged);
        }

        private CircuitSnapshot ReadSnapshotFresh(
            IReadOnlyList<(string Slot, string Unit)> slots,
            int timeoutMs)
        {
            return ReadSnapshotFreshWithRejected(slots, timeoutMs, out _, out _);
        }

        private CircuitSnapshot ReadSnapshotFreshWithRejected(
            IReadOnlyList<(string Slot, string Unit)> slots,
            int timeoutMs,
            out HashSet<string> rejectedSlots,
            out HashSet<string> completedSlots)
        {
            rejectedSlots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            completedSlots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (_simConnect == null || !_connected || slots.Count == 0)
            {
                return CircuitSnapshot.Empty;
            }

            using var round = new RoundCapture(slots.Count);
            var reqIds = new List<int>(slots.Count);

            foreach (var (slotName, unit) in slots)
            {
                ProbeSimConnectId defId;
                try
                {
                    defId = GetOrRegisterReadDef(slotName, unit);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[CircuitMap] Falha ao registrar leitura '{slotName}': {ex.Message}");
                    round.Complete(slotName, null, rejected: true);
                    continue;
                }

                int reqId = Interlocked.Increment(ref _nextReqId);
                reqIds.Add(reqId);
                _pendingRequests[reqId] = new PendingRequest { SlotName = slotName, Round = round };

                try
                {
                    _simConnect.RequestDataOnSimObject(
                        (ProbeSimConnectId)reqId,
                        defId,
                        SimConnect.SIMCONNECT_OBJECT_ID_USER,
                        SIMCONNECT_PERIOD.ONCE,
                        SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT,
                        0, 0, 0);

                    uint sendId = _simConnect.GetLastSentPacketID();
                    if (sendId != 0)
                    {
                        _sendIdToReqId[sendId] = reqId;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[CircuitMap] Falha ao requisitar '{slotName}': {ex.Message}");
                    _pendingRequests.TryRemove(reqId, out _);
                    round.Complete(slotName, null, rejected: true);
                }
            }

            round.Wait(timeoutMs, _restoring ? CancellationToken.None : _stopCts.Token);

            foreach (int reqId in reqIds)
            {
                _pendingRequests.TryRemove(reqId, out _);
            }

            completedSlots = round.GetCompletedSlots();
            return round.ToSnapshot(slots.Select(s => s.Slot), out rejectedSlots);
        }

        private ProbeSimConnectId GetOrRegisterReadDef(string slotName, string unit)
        {
            if (_readDefs.TryGetValue(slotName, out var existing))
            {
                return existing.DefId;
            }

            if (_simConnect == null)
            {
                throw new InvalidOperationException("SimConnect não inicializado.");
            }

            var defId = (ProbeSimConnectId)Interlocked.Increment(ref _nextDefId);
            _simConnect.ClearDataDefinition(defId);
            _simConnect.AddToDataDefinition(defId, slotName, unit, SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SimConnect.SIMCONNECT_UNUSED);
            _simConnect.RegisterDataDefineStruct<ProbeSingleFloatData>(defId);
            _readDefs[slotName] = (defId, unit);
            return defId;
        }

        private ProbeSimConnectId GetOrRegisterWriteDef(string slotName, string unit)
        {
            if (_writeDefs.TryGetValue(slotName, out var existing))
            {
                return existing;
            }

            if (_simConnect == null)
            {
                throw new InvalidOperationException("SimConnect não inicializado.");
            }

            var defId = (ProbeSimConnectId)Interlocked.Increment(ref _nextWriteDefId);
            _simConnect.ClearDataDefinition(defId);
            _simConnect.AddToDataDefinition(defId, slotName, unit, SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SimConnect.SIMCONNECT_UNUSED);
            _simConnect.RegisterDataDefineStruct<ProbeSingleFloatData>(defId);
            _writeDefs[slotName] = defId;
            return defId;
        }

        private void WriteAndTrack(string slotName, string unit, double originalValue, double newValue)
        {
            lock (_alteredLock)
            {
                if (!_alteredSimVars.ContainsKey(slotName))
                {
                    _alteredSimVars[slotName] = originalValue;
                }
            }

            WriteSimVar(slotName, unit, newValue);
        }

        private void WriteSimVar(string slotName, string unit, double value)
        {
            if (_simConnect == null || !_connected)
            {
                return;
            }

            try
            {
                var defId = GetOrRegisterWriteDef(slotName, unit);
                _simConnect.SetDataOnSimObject(
                    defId,
                    SimConnect.SIMCONNECT_OBJECT_ID_USER,
                    SIMCONNECT_DATA_SET_FLAG.DEFAULT,
                    new ProbeSingleFloatData { Value = value });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[CircuitMap] Falha em SetDataOnSimObject('{slotName}', {value}): {ex.Message}");
                Console.Error.WriteLine($"[Circuits] Erro ao gravar {slotName}: {ex.Message}");
            }
        }

        private bool RestoreAndVerify(string slotName, double originalValue)
        {
            if (_simConnect == null || !_connected)
            {
                Console.Error.WriteLine($"ATENÇÃO: NÃO RESTAURADO (sim desconectado): {slotName} (valor original: {originalValue})");
                return false;
            }

            WriteSimVar(slotName, "Bool", originalValue);
            WaitUntilControlValue(slotName, expectedHigh: originalValue >= 0.5, timeoutMs: 1000);
            SleepInterruptible(_config.SettleMs);

            var check = ReadSnapshotFresh(new[] { (slotName, "Bool") }, 1000);
            double? current = check.Get(slotName);
            bool ok = current.HasValue && (current.Value >= 0.5) == (originalValue >= 0.5);

            if (ok)
            {
                lock (_alteredLock)
                {
                    _alteredSimVars.Remove(slotName);
                }
                return true;
            }

            Console.Error.WriteLine($"ATENÇÃO: NÃO RESTAURADO: {slotName} | esperado={originalValue} | atual={FmtNum(current, "G")}");
            return false;
        }

        private bool RestoreAllPending()
        {
            List<KeyValuePair<string, double>> pending;
            lock (_alteredLock)
            {
                pending = _alteredSimVars.ToList();
            }

            if (pending.Count == 0)
            {
                return true;
            }

            Console.WriteLine();
            Console.WriteLine($"[Circuits] Restaurando {pending.Count} variável(is) pendente(s)...");
            _restoring = true;
            bool allOk = true;
            foreach (var kvp in pending)
            {
                if (!RestoreAndVerify(kvp.Key, kvp.Value))
                {
                    allOk = false;
                }
            }
            return allOk;
        }

        private bool ConfirmProceed(string prompt)
        {
            if (_config.Yes)
            {
                return true;
            }

            Console.WriteLine(prompt);
            string? line = Console.ReadLine();
            if (_stopRequested || !_connected || line == null)
            {
                return false;
            }
            return true;
        }

        private void RequestAircraftTitle()
        {
            if (_simConnect == null) return;
            try
            {
                var defId = (ProbeSimConnectId)TitleDefId;
                var reqId = (ProbeSimConnectId)TitleReqId;

                _simConnect.ClearDataDefinition(defId);
                _simConnect.AddToDataDefinition(defId, "TITLE", null, SIMCONNECT_DATATYPE.STRING256, 0.0f, SimConnect.SIMCONNECT_UNUSED);
                _simConnect.RegisterDataDefineStruct<ProbeStringData>(defId);
                _simConnect.RequestDataOnSimObject(reqId, defId,
                    SimConnect.SIMCONNECT_OBJECT_ID_USER, SIMCONNECT_PERIOD.ONCE, SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[CircuitMap] Falha ao solicitar TITLE: {ex.Message}");
            }
        }

        private void MessageLoop()
        {
            while (_connected && _simConnect != null)
            {
                try
                {
                    if (_waitHandle.WaitOne(50))
                    {
                        _simConnect.ReceiveMessage();
                    }
                }
                catch (COMException ex)
                {
                    Debug.WriteLine($"[CircuitMap] COMException em ReceiveMessage: {ex.Message}");
                    _connected = false;
                    RequestStop();
                    break;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[CircuitMap] Exceção em ReceiveMessage: {ex.Message}");
                }
            }
        }

        private void SimConnect_OnRecvException(SimConnect sender, SIMCONNECT_RECV_EXCEPTION data)
        {
            var exceptionType = (SIMCONNECT_EXCEPTION)data.dwException;

            if (_sendIdToReqId.TryRemove(data.dwSendID, out int reqId) &&
                _pendingRequests.TryRemove(reqId, out var pending))
            {
                pending.Round.Complete(pending.SlotName, null, rejected: exceptionType == SIMCONNECT_EXCEPTION.NAME_UNRECOGNIZED);
                return;
            }

            Debug.WriteLine($"[CircuitMap EXCEPTION] Tipo={exceptionType}, SendID={data.dwSendID}, Index={data.dwIndex}");
        }

        private void SimConnect_OnRecvSimobjectData(SimConnect sender, SIMCONNECT_RECV_SIMOBJECT_DATA data)
        {
            int reqId = (int)data.dwRequestID;

            if (reqId == TitleReqId)
            {
                if (data.dwData != null && data.dwData.Length > 0 && data.dwData[0] is ProbeStringData strData &&
                    !string.IsNullOrWhiteSpace(strData.Value))
                {
                    _aircraftTitle = strData.Value.Trim();
                }
                _titleReceived.Set();
                return;
            }

            if (_pendingRequests.TryRemove(reqId, out var pending))
            {
                double? value = null;
                if (data.dwData != null && data.dwData.Length > 0 && data.dwData[0] is ProbeSingleFloatData fData)
                {
                    value = fData.Value;
                }
                pending.Round.Complete(pending.SlotName, value, rejected: false);
            }
        }

        private static IReadOnlyList<(string Slot, string Unit)> GetCircuitSlots(int circuit) => new (string, string)[]
        {
            ($"CIRCUIT BREAKER PULLED:{circuit}", "Bool"),
            ($"CIRCUIT CONNECTION ON:{circuit}", "Bool"),
            ($"CIRCUIT SWITCH ON:{circuit}", "Bool"),
            ($"CIRCUIT ON:{circuit}", "Bool"),
            ($"ELECTRICAL CIRCUIT AMPS:{circuit}", "amperes"),
            ($"ELECTRICAL CIRCUIT VOLTAGE:{circuit}", "volts")
        };

        private string SetupOutputDirectory()
        {
            string baseDir = string.IsNullOrWhiteSpace(_config.OutputDirectory)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightCareer", "probe-logs")
                : _config.OutputDirectory;

            string timestamp = DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
            string safeTitle = SanitizeFileName(_aircraftTitle);
            string dir = Path.Combine(baseDir, $"{timestamp}-circuits-{safeTitle}");

            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void PrintTrialLine(CircuitTrialResult res)
        {
            string types = res.Types.Count == 0
                ? "-"
                : string.Join(", ", res.Types.Select(t => t.LocalIndex.HasValue ? $"{t.Type.MapKey}:{t.LocalIndex.Value}" : t.Type.MapKey));
            Console.WriteLine($"[Circuito {res.Circuit,2}] {res.Method,-10} | aceita={res.WriteAccepted} | restaurou={res.Restored} | tipos=[{types}] | ruído={res.Noise.Count}");
        }

        private static void PrintSummary(
            IReadOnlyList<CircuitTrialResult> trials,
            CircuitMapBuildResult build,
            string outputDir,
            string csvPath,
            string jsonPath)
        {
            int breakerOk = trials.Count(t => t.Method == CircuitTrialMethod.Breaker && t.WriteAccepted);
            int breakerTotal = trials.Count(t => t.Method == CircuitTrialMethod.Breaker);
            int connOk = trials.Count(t => t.Method == CircuitTrialMethod.Connection && t.WriteAccepted);
            int connTotal = trials.Count(t => t.Method == CircuitTrialMethod.Connection);

            Console.WriteLine();
            Console.WriteLine("=================================================");
            Console.WriteLine("            Resumo do Mapa de Circuitos          ");
            Console.WriteLine("=================================================");
            Console.WriteLine($"Breaker funciona?    {(breakerOk > 0 ? "SIM" : "NÃO")} ({breakerOk}/{breakerTotal} aceitas)");
            Console.WriteLine($"Connection funciona? {(connOk > 0 ? "SIM" : "NÃO")} ({connOk}/{connTotal} aceitas)");
            Console.WriteLine($"Mapeados:  {build.Circuits.Count}");
            foreach (var kvp in build.Circuits)
            {
                Console.WriteLine($"  - {kvp.Key} -> circuito {kvp.Value}");
            }
            Console.WriteLine($"Ambíguos:  {build.Ambiguous.Count}");
            foreach (var a in build.Ambiguous)
            {
                Console.WriteLine($"  - circuito {a.Circuit}: [{string.Join(", ", a.Types)}]");
            }
            Console.WriteLine($"Sem mapa:  {build.Unmapped.Count}");
            if (build.Unmapped.Count > 0)
            {
                Console.WriteLine($"  - {string.Join(", ", build.Unmapped)}");
            }
            Console.WriteLine();
            Console.WriteLine($"Pasta: {outputDir}");
            Console.WriteLine($"  - {csvPath}");
            Console.WriteLine($"  - {jsonPath}");
        }

        private static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder();
            foreach (char c in name)
            {
                sb.Append(invalid.Contains(c) || c == ' ' ? '_' : c);
            }
            string result = sb.ToString().Trim('_');
            return string.IsNullOrWhiteSpace(result) ? "MSFS" : result;
        }

        private static bool Changed(double? previous, double? current, double tolerance)
        {
            if (!previous.HasValue && !current.HasValue) return false;
            if (!previous.HasValue || !current.HasValue) return true;
            return Math.Abs(previous.Value - current.Value) >= tolerance;
        }

        private static string FmtBool(double? val) =>
            val.HasValue ? (val.Value >= 0.5 ? "1" : "0") : "-";

        private static string FmtNum(double? val, string fmt) =>
            val.HasValue ? val.Value.ToString(fmt, CultureInfo.InvariantCulture) : "-";

        private void DisconnectSimConnect()
        {
            _connected = false;
            if (_simConnect != null)
            {
                try
                {
                    _simConnect.Dispose();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[CircuitMap] Falha ao fechar SimConnect: {ex.Message}");
                }
                _simConnect = null;
            }
        }

        public void Dispose()
        {
            RequestStop();
            DisconnectSimConnect();
            _titleReceived.Dispose();
            _waitHandle.Dispose();
            _stopCts.Dispose();
        }
    }
}
