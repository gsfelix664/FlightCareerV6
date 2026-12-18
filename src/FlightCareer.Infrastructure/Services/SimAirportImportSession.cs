using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FlightCareer.Domain.Airports.Sim;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Infrastructure.Services
{
    public sealed record SimImportOptions(
        int BatchSize = 200,
        int MaxInFlight = 50,
        int RotationPerSession = 200,
        int PauseCheckMs = 5000,
        int StallBatchSize = 20);

    public sealed record SimImportProgress(int Done, int Pending);

    public enum SimImportStatus
    {
        Completed,
        ListUnavailable,
        Stalled
    }

    public sealed record SimImportResult(
        SimImportStatus Status,
        bool NoChange,
        int ListCount,
        int Enqueued,
        int MarkedMissing,
        int Inserted,
        int Updated,
        int Excluded,
        int Failed,
        int Dropped,
        TimeSpan Elapsed);

    /// <summary>
    /// Orquestra uma sessão de importação incremental de aeroportos do simulador para o SimAirportSyncStore.
    /// Todas as chamadas ao cliente SimConnect ocorrem no contexto de chamada; gravações em banco rodam via Task.Run.
    /// </summary>
    public sealed class SimAirportImportSession
    {
        private readonly SimAirportSyncStore _store;
        private readonly ISimFacilityClient _client;
        private readonly Func<Task>? _resolveCountries;
        private readonly SimImportOptions _options;
        private readonly Func<bool>? _shouldPause;
        private readonly Func<(double Lat, double Lon)?>? _position;
        private readonly Action<SimImportProgress>? _progress;
        private readonly Action<int, SimListApplyResult>? _onListApplied;
        private readonly Func<DateTime> _utcNow;

        public SimAirportImportSession(
            SimAirportSyncStore store,
            ISimFacilityClient client,
            Func<Task>? resolveCountries = null,
            SimImportOptions? options = null,
            Func<bool>? shouldPause = null,
            Func<(double Lat, double Lon)?>? position = null,
            Action<SimImportProgress>? progress = null,
            Action<int, SimListApplyResult>? onListApplied = null,
            Func<DateTime>? utcNow = null)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _resolveCountries = resolveCountries;
            _options = options ?? new SimImportOptions();
            _shouldPause = shouldPause;
            _position = position;
            _progress = progress;
            _onListApplied = onListApplied;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        public async Task<SimImportResult> RunAsync(string simVersion, bool enqueueRotation, CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();

            // Chamado no contexto de quem chamou (thread da UI para SimConnect; sem Task.Run nem ConfigureAwait(false))
            var list = await _client.RequestAirportListAsync(ct);
            if (list == null || list.Count == 0)
            {
                return new SimImportResult(
                    SimImportStatus.ListUnavailable,
                    NoChange: false,
                    ListCount: 0,
                    Enqueued: 0,
                    MarkedMissing: 0,
                    Inserted: 0,
                    Updated: 0,
                    Excluded: 0,
                    Failed: 0,
                    Dropped: 0,
                    Elapsed: sw.Elapsed);
            }

            var listResult = await Task.Run(() => _store.ApplyListAsync(list, simVersion, _utcNow()), ct);
            int totalEnqueued = listResult.Enqueued;

            if (enqueueRotation && !listResult.VersionChanged && _options.RotationPerSession > 0)
            {
                totalEnqueued += await Task.Run(
                    () => _store.EnqueueRotationAsync(_options.RotationPerSession, _utcNow()),
                    ct);
            }

            _onListApplied?.Invoke(list.Count, listResult);

            int totalInserted = 0;
            int totalUpdated = 0;
            int totalExcluded = 0;
            int totalFailed = 0;
            int totalDropped = 0;
            int done = 0;

            int pending = await Task.Run(() => _store.PendingCountAsync(), ct);
            if (pending > 0)
            {
                _progress?.Invoke(new SimImportProgress(done, pending));
            }

            int batchSize = Math.Max(1, _options.BatchSize);
            int maxInFlight = Math.Max(1, _options.MaxInFlight);
            int pauseDelayMs = Math.Max(10, _options.PauseCheckMs);

            SimAirportQueueItem? lastGood = null;

            while (pending > 0)
            {
                while (_shouldPause != null && _shouldPause())
                {
                    ct.ThrowIfCancellationRequested();
                    await Task.Delay(pauseDelayMs, ct);
                }

                ct.ThrowIfCancellationRequested();

                var pos = _position?.Invoke();
                var batch = await Task.Run(() => _store.TakeBatchAsync(batchSize, pos?.Lat, pos?.Lon), ct);
                if (batch.Count == 0)
                {
                    pending = 0;
                    break;
                }

                var details = await RequestBatchDetailsAsync(batch, maxInFlight, ct);

                int firstReceived = Array.FindIndex(details, d => d != null);
                bool simAlive = true;
                if (firstReceived >= 0)
                {
                    lastGood = batch[firstReceived];
                }
                else if (lastGood != null)
                {
                    // Lote inteiro sem resposta: repete um aeroporto que já respondeu para separar
                    // "o simulador parou" de "estes aeroportos falham" (fim da fila).
                    simAlive = await _client.RequestDetailAsync(lastGood.Ident, lastGood.Region, ct) != null;
                }
                else
                {
                    // Sem referência: só um lote grande sem nenhuma resposta indica simulador parado
                    simAlive = batch.Count < _options.StallBatchSize;
                }

                if (!simAlive)
                {
                    return new SimImportResult(
                        SimImportStatus.Stalled,
                        listResult.NoChange,
                        list.Count,
                        totalEnqueued,
                        listResult.MarkedMissing,
                        totalInserted,
                        totalUpdated,
                        totalExcluded,
                        totalFailed,
                        totalDropped,
                        sw.Elapsed);
                }

                var pairs = new List<(SimAirportQueueItem Item, SimAirportDetail? Detail)>(batch.Count);
                for (int i = 0; i < batch.Count; i++)
                {
                    pairs.Add((batch[i], details[i]));
                }

                var applyResult = await Task.Run(() => _store.ApplyDetailsAsync(pairs, _utcNow()), ct);
                totalInserted += applyResult.Inserted;
                totalUpdated += applyResult.Updated;
                totalExcluded += applyResult.Excluded;
                totalFailed += applyResult.Failed;
                totalDropped += applyResult.Dropped;
                done += applyResult.Inserted + applyResult.Updated + applyResult.Excluded + applyResult.Dropped;

                pending = await Task.Run(() => _store.PendingCountAsync(), ct);
                _progress?.Invoke(new SimImportProgress(done, pending));
            }

            // done (e não só inseridos): uma sessão interrompida pode ter deixado aeroportos novos sem país
            if (pending == 0 && done > 0 && _resolveCountries != null)
            {
                await _resolveCountries();
            }

            return new SimImportResult(
                SimImportStatus.Completed,
                listResult.NoChange,
                list.Count,
                totalEnqueued,
                listResult.MarkedMissing,
                totalInserted,
                totalUpdated,
                totalExcluded,
                totalFailed,
                totalDropped,
                sw.Elapsed);
        }

        private async Task<SimAirportDetail?[]> RequestBatchDetailsAsync(
            IReadOnlyList<SimAirportQueueItem> batch,
            int maxInFlight,
            CancellationToken ct)
        {
            var results = new SimAirportDetail?[batch.Count];
            using var gate = new SemaphoreSlim(maxInFlight, maxInFlight);
            var tasks = new Task[batch.Count];

            for (int i = 0; i < batch.Count; i++)
            {
                int idx = i;
                var item = batch[i];
                tasks[i] = RequestSingleAsync(idx, item, gate, results, ct);
            }

            OperationCanceledException? cancelEx = null;
            try
            {
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException ex)
            {
                cancelEx = ex;
            }

            if (cancelEx != null || ct.IsCancellationRequested)
            {
                var receivedOnly = new List<(SimAirportQueueItem Item, SimAirportDetail? Detail)>();
                for (int i = 0; i < batch.Count; i++)
                {
                    if (results[i] != null)
                    {
                        receivedOnly.Add((batch[i], results[i]));
                    }
                }

                if (receivedOnly.Count > 0)
                {
                    await Task.Run(() => _store.ApplyDetailsAsync(receivedOnly, _utcNow()));
                }

                if (cancelEx != null)
                {
                    throw cancelEx;
                }

                ct.ThrowIfCancellationRequested();
            }

            return results;
        }

        /// <summary>
        /// Um detalhe a mais de 1° da posição da lista indica resposta trocada ou struct desalinhada:
        /// gravá-lo apagaria as pistas do aeroporto.
        /// </summary>
        private static bool IsPlausible(SimAirportQueueItem item, SimAirportDetail detail)
        {
            double dLat = Math.Abs(detail.Latitude - item.Latitude);
            double dLon = Math.Abs(Math.IEEERemainder(detail.Longitude - item.Longitude, 360.0));
            return dLat <= 1.0 && dLon * Math.Cos(item.Latitude * Math.PI / 180.0) <= 1.0;
        }

        private async Task RequestSingleAsync(
            int index,
            SimAirportQueueItem item,
            SemaphoreSlim gate,
            SimAirportDetail?[] results,
            CancellationToken ct)
        {
            await gate.WaitAsync(ct);
            try
            {
                ct.ThrowIfCancellationRequested();
                var detail = await _client.RequestDetailAsync(item.Ident, item.Region, ct);
                if (detail != null && !IsPlausible(item, detail))
                {
                    Debug.WriteLine($"[SimAirportImportSession] Detalhe de {item.Ident} longe da posição da lista; descartado.");
                    detail = null;
                }
                results[index] = detail;
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
