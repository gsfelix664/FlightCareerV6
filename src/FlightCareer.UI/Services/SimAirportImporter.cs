using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.FlightSimulator.SimConnect;

namespace FlightCareer.UI.Services
{
    /// <summary>
    /// Coordena a sincronização automática em segundo plano dos aeroportos do simulador ao conectar ao SimConnect.
    /// </summary>
    public sealed class SimAirportImporter : IDisposable
    {
        private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(10);

        private readonly SimConnectService _simConnectService;
        private readonly SimAirportSyncStore _syncStore;
        private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
        private readonly SemaphoreSlim _runGate = new(1, 1);
        private readonly object _logLock = new();
        private readonly string _logFilePath;

        private CancellationTokenSource? _runCts;
        private SimConnectFacilityClient? _activeClient;
        private bool _hasCompletedOnce;
        private bool _disposed;

        public event Action<string>? StatusChanged;
        public string CurrentStatus { get; private set; } = string.Empty;

        public SimAirportImporter(
            SimConnectService simConnectService,
            SimAirportSyncStore syncStore,
            IDbContextFactory<AppDbContext> dbContextFactory)
        {
            _simConnectService = simConnectService ?? throw new ArgumentNullException(nameof(simConnectService));
            _syncStore = syncStore ?? throw new ArgumentNullException(nameof(syncStore));
            _dbContextFactory = dbContextFactory ?? throw new ArgumentNullException(nameof(dbContextFactory));
            _logFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "airport-sync.log");

            _simConnectService.OnSimConnectReady += HandleSimConnectReady;
            _simConnectService.OnDisconnected += HandleDisconnected;

            if (_simConnectService.Raw != null)
            {
                HandleSimConnectReady(_simConnectService.Raw);
            }
        }

        private void HandleSimConnectReady(SimConnect sc)
        {
            if (_disposed) return;

            CancelActiveRun();
            var cts = new CancellationTokenSource();
            _runCts = cts;
            _ = RunForConnectionAsync(sc, cts.Token);
        }

        private void HandleDisconnected(object? sender, EventArgs e)
        {
            CancelActiveRun();
            SetStatus(string.Empty);
        }

        private void CancelActiveRun()
        {
            var cts = Interlocked.Exchange(ref _runCts, null);
            if (cts != null)
            {
                try
                {
                    cts.Cancel();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[SimAirportImporter] Erro ao cancelar CTS: {ex.Message}");
                }
                cts.Dispose();
            }

            var client = Interlocked.Exchange(ref _activeClient, null);
            if (client != null)
            {
                try
                {
                    client.Dispose();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[SimAirportImporter] Erro ao descartar cliente: {ex.Message}");
                }
            }
        }

        private async Task RunForConnectionAsync(SimConnect sc, CancellationToken ct)
        {
            bool acquired = false;
            try
            {
                await _runGate.WaitAsync(ct);
                acquired = true;

                await Task.Delay(InitialDelay, ct);
                ct.ThrowIfCancellationRequested();

                if (_disposed || !ReferenceEquals(_simConnectService.Raw, sc))
                {
                    return;
                }

                string simVersion = _simConnectService.SimVersion ?? string.Empty;
                LogLine($"Início da sincronização (versão sim: {(string.IsNullOrEmpty(simVersion) ? "desconhecida" : simVersion)}).");
                SetStatus("Aeroportos do simulador: lendo lista…");

                using var client = new SimConnectFacilityClient(sc, msg => LogLine($"[SimConnect] {msg}"));
                Interlocked.Exchange(ref _activeClient, client);

                bool isPaused = false;
                string lastProgressText = "Aeroportos do simulador: lendo lista…";
                int nextLogMilestone = 1000;

                bool ShouldPause()
                {
                    var d = _simConnectService.CurrentData;
                    // A velocidade evita pausar no menu principal, onde "no solo" e posição não são confiáveis
                    bool airborne = d.OnGround < 0.5 && d.GroundSpeed > 30.0;
                    if (airborne && !isPaused)
                    {
                        isPaused = true;
                        SetStatus("Aeroportos do simulador: pausado em voo");
                    }
                    else if (!airborne && isPaused)
                    {
                        isPaused = false;
                        SetStatus(lastProgressText);
                    }
                    return airborne;
                }

                (double Lat, double Lon)? GetPosition()
                {
                    var d = _simConnectService.CurrentData;
                    // Perto de 0,0 = menu principal
                    if (Math.Abs(d.Latitude) > 0.1 || Math.Abs(d.Longitude) > 0.1)
                    {
                        return (d.Latitude, d.Longitude);
                    }
                    return null;
                }

                void ReportProgress(SimImportProgress p)
                {
                    int total = p.Done + p.Pending;
                    lastProgressText = $"Aeroportos do simulador: {p.Done}/{total}";
                    if (!isPaused)
                    {
                        SetStatus(lastProgressText);
                    }

                    while (p.Done >= nextLogMilestone)
                    {
                        LogLine($"Progresso: {p.Done}/{total} (pendentes: {p.Pending}).");
                        nextLogMilestone += 1000;
                    }
                }

                void OnListApplied(int count, SimListApplyResult listResult)
                {
                    LogLine($"Lista aplicada: {count} aeroportos, noChange={listResult.NoChange}, enfileirados={listResult.Enqueued}, ausentes={listResult.MarkedMissing}, versionChanged={listResult.VersionChanged}.");
                }

                Task ResolveCountriesAsync() => Task.Run(async () =>
                {
                    await using var ctx = await _dbContextFactory.CreateDbContextAsync();
                    var res = await new DataSeeder(ctx).ResolveMissingCountriesAsync();
                    LogLine($"Países resolvidos para novos aeroportos: fronteira={res.ByBorder}, vizinho={res.ByNeighbor}, vazios={res.RemainedEmpty}.");
                });

                var session = new SimAirportImportSession(
                    _syncStore,
                    client,
                    resolveCountries: ResolveCountriesAsync,
                    shouldPause: ShouldPause,
                    position: GetPosition,
                    progress: ReportProgress,
                    onListApplied: OnListApplied);

                bool enqueueRotation = !_hasCompletedOnce;
                var result = await session.RunAsync(simVersion, enqueueRotation, ct);

                LogLine(
                    $"Fim ({result.Status}): lista={result.ListCount}, noChange={result.NoChange}, enfileirados={result.Enqueued}, " +
                    $"ausentes={result.MarkedMissing}, inseridos={result.Inserted}, atualizados={result.Updated}, " +
                    $"excluídos={result.Excluded}, falhas={result.Failed}, descartados={result.Dropped}, tempo={result.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)}s.");

                if (result.Status == SimImportStatus.Completed)
                {
                    _hasCompletedOnce = true;
                    SetStatus(string.Empty);
                }
                else if (result.Status == SimImportStatus.ListUnavailable)
                {
                    SetStatus("Aeroportos do simulador: lista indisponível");
                }
                else if (result.Status == SimImportStatus.Stalled)
                {
                    SetStatus("Aeroportos do simulador: sem resposta do simulador");
                }
            }
            catch (OperationCanceledException)
            {
                LogLine("Sincronização cancelada.");
                SetStatus(string.Empty);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimAirportImporter] Falha na sincronização: {ex}");
                LogLine($"Erro na sincronização: {ex.GetType().Name}: {ex.Message}");
                SetStatus("Aeroportos do simulador: falha na sincronização");
            }
            finally
            {
                Interlocked.Exchange(ref _activeClient, null);
                if (acquired)
                {
                    _runGate.Release();
                }
            }
        }

        private void SetStatus(string status)
        {
            CurrentStatus = status;
            StatusChanged?.Invoke(status);
        }

        private void LogLine(string message)
        {
            try
            {
                lock (_logLock)
                {
                    var dir = Path.GetDirectoryName(_logFilePath);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}";
                    File.AppendAllText(_logFilePath, line);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimAirportImporter] Falha ao gravar log em '{_logFilePath}': {ex.Message}");
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _simConnectService.OnSimConnectReady -= HandleSimConnectReady;
            _simConnectService.OnDisconnected -= HandleDisconnected;
            CancelActiveRun();
            _runGate.Dispose();
        }
    }
}
