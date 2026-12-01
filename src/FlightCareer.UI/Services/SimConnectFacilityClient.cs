using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FlightCareer.Domain.Airports.Sim;
using Microsoft.FlightSimulator.SimConnect;

namespace FlightCareer.UI.Services
{
    /// <summary>
    /// Cliente SimConnect para leitura da lista mundial e detalhes de aeroportos (um por conexão).
    /// </summary>
    public sealed class SimConnectFacilityClient : ISimFacilityClient, IDisposable
    {
        public const int FacilityDefId = 3000;
        public const uint RequestAllId = 3001;
        public const uint RequestListFallbackId = 3002;
        public const int FirstDetailRequestId = 4000;

        private static readonly TimeSpan FirstPacketFallbackTimeout = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan ListInactivityTimeout = TimeSpan.FromSeconds(120);
        private static readonly TimeSpan DetailTimeout = TimeSpan.FromSeconds(30);

        private readonly SimConnect _simConnect;
        private readonly Action<string>? _log;
        private readonly CancellationTokenSource _disposeCts = new();
        private readonly Dictionary<uint, string> _defFieldBySendId = new();
        private readonly ConcurrentDictionary<uint, PendingDetail> _pendingDetails = new();
        private readonly ConcurrentDictionary<uint, uint> _detailReqBySendId = new();
        private readonly object _listLock = new();

        private ActiveListRequest? _activeList;
        private int _nextDetailRequestId = FirstDetailRequestId - 1;
        private int _disposed;
        private volatile bool _definitionFailed;

        private sealed class ActiveListRequest
        {
            public uint RequestId;
            public uint SendId;
            public SimAirportListAssembler Assembler = new();
            public bool FirstPacketReceived;
            public TaskCompletionSource<bool> FirstPacketOrErrorTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<IReadOnlyList<SimAirportListItem>?> CompletionTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public Timer? InactivityTimer;
        }

        private sealed class PendingDetail
        {
            public uint RequestId { get; init; }
            public string Ident { get; init; } = string.Empty;
            public string Region { get; init; } = string.Empty;
            public SimFacilityAssembler Assembler { get; } = new();
            public TaskCompletionSource<SimAirportDetail?> Tcs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public uint SendId { get; set; }
        }

        public SimConnectFacilityClient(SimConnect simConnect, Action<string>? log = null)
        {
            _simConnect = simConnect ?? throw new ArgumentNullException(nameof(simConnect));
            _log = log;

            _simConnect.OnRecvAirportList += HandleAirportList;
            _simConnect.OnRecvFacilityData += HandleFacilityData;
            _simConnect.OnRecvFacilityDataEnd += HandleFacilityDataEnd;
            _simConnect.OnRecvException += HandleException;

            foreach (var field in SimFacilityDefinition.Fields)
            {
                _simConnect.AddToFacilityDefinition((DEFINITIONS)FacilityDefId, field);
                try
                {
                    uint sendId = _simConnect.GetLastSentPacketID();
                    _defFieldBySendId[sendId] = field;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[SimConnectFacilityClient] GetLastSentPacketID falhou para {field}: {ex.Message}");
                }
            }

            _simConnect.RegisterFacilityDataDefineStruct<SimFacilityAirportData>(SIMCONNECT_FACILITY_DATA_TYPE.AIRPORT);
            _simConnect.RegisterFacilityDataDefineStruct<SimFacilityRunwayData>(SIMCONNECT_FACILITY_DATA_TYPE.RUNWAY);
            _simConnect.RegisterFacilityDataDefineStruct<SimFacilityApproachLightsData>(SIMCONNECT_FACILITY_DATA_TYPE.APPROACH_LIGHTS);
        }

        public async Task<IReadOnlyList<SimAirportListItem>?> RequestAirportListAsync(CancellationToken ct)
        {
            ThrowIfDisposedOrCancelled(ct);

            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _disposeCts.Token);
            var linkedCt = linkedCts.Token;

            var active = new ActiveListRequest { RequestId = RequestAllId };
            active.InactivityTimer = new Timer(_ => OnListInactivityTimeout(active), null, ListInactivityTimeout, Timeout.InfiniteTimeSpan);

            lock (_listLock)
            {
                _activeList = active;
            }

            using var reg = linkedCt.Register(() =>
            {
                active.FirstPacketOrErrorTcs.TrySetCanceled(linkedCt);
                active.CompletionTcs.TrySetCanceled(linkedCt);
            });

            try
            {
                bool needFallback = false;
                try
                {
                    _simConnect.RequestAllFacilities(SIMCONNECT_FACILITY_LIST_TYPE.AIRPORT, (DATA_REQUESTS)RequestAllId);
                    lock (_listLock)
                    {
                        active.SendId = SafeGetLastSentPacketId();
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[SimConnectFacilityClient] RequestAllFacilities falhou: {ex.Message}");
                    _log?.Invoke($"RequestAllFacilities falhou ({ex.Message}); tentando RequestFacilitiesList.");
                    needFallback = true;
                }

                if (!needFallback)
                {
                    var delayTask = Task.Delay(FirstPacketFallbackTimeout, linkedCt);
                    var winner = await Task.WhenAny(active.FirstPacketOrErrorTcs.Task, active.CompletionTcs.Task, delayTask);

                    if (winner == active.CompletionTcs.Task)
                    {
                        return ValidList(await active.CompletionTcs.Task);
                    }

                    bool gotPacket = active.FirstPacketOrErrorTcs.Task.IsCompletedSuccessfully && active.FirstPacketOrErrorTcs.Task.Result;
                    if (!gotPacket)
                    {
                        needFallback = true;
                    }
                }

                if (needFallback)
                {
                    linkedCt.ThrowIfCancellationRequested();

                    lock (_listLock)
                    {
                        if (!active.FirstPacketReceived)
                        {
                            active.RequestId = RequestListFallbackId;
                            active.Assembler = new SimAirportListAssembler();
                            active.SendId = 0;
                            active.InactivityTimer?.Change(ListInactivityTimeout, Timeout.InfiniteTimeSpan);
                        }
                        else
                        {
                            needFallback = false;
                        }
                    }

                    if (needFallback)
                    {
                        _log?.Invoke("Fallback da lista de aeroportos para RequestFacilitiesList.");
                        try
                        {
                            _simConnect.RequestFacilitiesList(SIMCONNECT_FACILITY_LIST_TYPE.AIRPORT, (DATA_REQUESTS)RequestListFallbackId);
                            lock (_listLock)
                            {
                                active.SendId = SafeGetLastSentPacketId();
                            }
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"[SimConnectFacilityClient] RequestFacilitiesList falhou: {ex.Message}");
                            _log?.Invoke($"RequestFacilitiesList falhou: {ex.Message}");
                            return null;
                        }
                    }
                }

                return ValidList(await active.CompletionTcs.Task);
            }
            finally
            {
                lock (_listLock)
                {
                    if (ReferenceEquals(_activeList, active))
                    {
                        _activeList = null;
                    }
                }

                try
                {
                    active.InactivityTimer?.Dispose();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[SimConnectFacilityClient] Erro ao descartar timer da lista: {ex.Message}");
                }
            }
        }

        // Com um campo recusado, as structs chegam desalinhadas: nada é pedido nem gravado
        private IReadOnlyList<SimAirportListItem>? ValidList(IReadOnlyList<SimAirportListItem>? list) =>
            _definitionFailed ? null : list;

        public async Task<SimAirportDetail?> RequestDetailAsync(string ident, string region, CancellationToken ct)
        {
            ThrowIfDisposedOrCancelled(ct);
            if (_definitionFailed) return null;

            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _disposeCts.Token);
            var linkedCt = linkedCts.Token;

            uint reqId = (uint)Interlocked.Increment(ref _nextDetailRequestId);
            var pending = new PendingDetail
            {
                RequestId = reqId,
                Ident = ident ?? string.Empty,
                Region = region ?? string.Empty
            };

            _pendingDetails[reqId] = pending;

            using var timeoutTimer = new Timer(_ => pending.Tcs.TrySetResult(null), null, DetailTimeout, Timeout.InfiniteTimeSpan);
            using var reg = linkedCt.Register(() => pending.Tcs.TrySetCanceled(linkedCt));

            try
            {
                _simConnect.RequestFacilityData(
                    (DEFINITIONS)FacilityDefId,
                    (DATA_REQUESTS)reqId,
                    pending.Ident,
                    pending.Region);

                uint sendId = SafeGetLastSentPacketId();
                if (sendId != 0)
                {
                    pending.SendId = sendId;
                    _detailReqBySendId[sendId] = reqId;
                }

                return await pending.Tcs.Task;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimConnectFacilityClient] RequestFacilityData falhou para {pending.Ident}: {ex.Message}");
                return null;
            }
            finally
            {
                _pendingDetails.TryRemove(reqId, out _);
                if (pending.SendId != 0)
                {
                    _detailReqBySendId.TryRemove(pending.SendId, out _);
                }
            }
        }

        private void HandleAirportList(SimConnect sender, SIMCONNECT_RECV_AIRPORT_LIST data)
        {
            try
            {
                ActiveListRequest? active;
                bool completed = false;
                IReadOnlyList<SimAirportListItem>? result = null;

                lock (_listLock)
                {
                    active = _activeList;
                    if (active == null || data.dwRequestID != active.RequestId)
                    {
                        return;
                    }

                    active.InactivityTimer?.Change(ListInactivityTimeout, Timeout.InfiniteTimeSpan);

                    if (!active.FirstPacketReceived)
                    {
                        active.FirstPacketReceived = true;
                        active.FirstPacketOrErrorTcs.TrySetResult(true);
                    }

                    var items = new List<SimAirportListItem>(data.rgData?.Length ?? 0);
                    if (data.rgData != null)
                    {
                        foreach (var raw in data.rgData)
                        {
                            if (raw is SIMCONNECT_DATA_FACILITY_AIRPORT ap)
                            {
                                items.Add(new SimAirportListItem(
                                    ap.Ident?.Trim() ?? string.Empty,
                                    ap.Region?.Trim() ?? string.Empty,
                                    ap.Latitude,
                                    ap.Longitude,
                                    ap.Altitude));
                            }
                        }
                    }

                    if (active.Assembler.Add(data.dwEntryNumber, data.dwOutOf, items))
                    {
                        completed = true;
                        result = active.Assembler.Items;
                    }
                }

                if (completed && active != null)
                {
                    active.CompletionTcs.TrySetResult(result);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimConnectFacilityClient] Erro em HandleAirportList: {ex.Message}");
            }
        }

        private void HandleFacilityData(SimConnect sender, SIMCONNECT_RECV_FACILITY_DATA data)
        {
            try
            {
                if (!_pendingDetails.TryGetValue(data.UserRequestId, out var pending))
                {
                    return;
                }

                if (data.Data == null || data.Data.Length == 0)
                {
                    return;
                }

                var dataType = (SIMCONNECT_FACILITY_DATA_TYPE)data.Type;
                lock (pending.Assembler)
                {
                    foreach (var item in data.Data)
                    {
                        switch (dataType)
                        {
                            case SIMCONNECT_FACILITY_DATA_TYPE.AIRPORT when item is SimFacilityAirportData airport:
                                pending.Assembler.SetAirport(airport);
                                break;
                            case SIMCONNECT_FACILITY_DATA_TYPE.RUNWAY when item is SimFacilityRunwayData runway:
                                pending.Assembler.AddRunway(runway);
                                break;
                            case SIMCONNECT_FACILITY_DATA_TYPE.APPROACH_LIGHTS when item is SimFacilityApproachLightsData lights:
                                pending.Assembler.AddApproachLights(lights);
                                break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimConnectFacilityClient] Erro em HandleFacilityData: {ex.Message}");
            }
        }

        private void HandleFacilityDataEnd(SimConnect sender, SIMCONNECT_RECV_FACILITY_DATA_END data)
        {
            try
            {
                if (_pendingDetails.TryRemove(data.RequestId, out var pending))
                {
                    if (pending.SendId != 0)
                    {
                        _detailReqBySendId.TryRemove(pending.SendId, out _);
                    }

                    SimAirportDetail? detail;
                    lock (pending.Assembler)
                    {
                        detail = pending.Assembler.Build(pending.Ident, pending.Region);
                    }

                    pending.Tcs.TrySetResult(detail);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimConnectFacilityClient] Erro em HandleFacilityDataEnd: {ex.Message}");
            }
        }

        private void HandleException(SimConnect sender, SIMCONNECT_RECV_EXCEPTION data)
        {
            try
            {
                if (_defFieldBySendId.TryGetValue(data.dwSendID, out var field))
                {
                    var msg = $"Erro de definição de campo '{field}': {(SIMCONNECT_EXCEPTION)data.dwException} (SendID={data.dwSendID}, Index={data.dwIndex})";
                    Debug.WriteLine($"[SimConnectFacilityClient] {msg}");
                    _log?.Invoke(msg);
                    _definitionFailed = true;
                    return;
                }

                ActiveListRequest? listToCompleteNull = null;
                ActiveListRequest? listToFallback = null;
                lock (_listLock)
                {
                    if (_activeList != null && _activeList.SendId != 0 && _activeList.SendId == data.dwSendID)
                    {
                        if (_activeList.RequestId == RequestAllId && !_activeList.FirstPacketReceived)
                        {
                            listToFallback = _activeList;
                        }
                        else
                        {
                            listToCompleteNull = _activeList;
                        }
                    }
                }

                if (listToFallback != null)
                {
                    _log?.Invoke($"RequestAllFacilities retornou exceção {(SIMCONNECT_EXCEPTION)data.dwException}; alternando para RequestFacilitiesList.");
                    listToFallback.FirstPacketOrErrorTcs.TrySetResult(false);
                    return;
                }

                if (listToCompleteNull != null)
                {
                    _log?.Invoke($"Requisição da lista falhou com {(SIMCONNECT_EXCEPTION)data.dwException}.");
                    listToCompleteNull.CompletionTcs.TrySetResult(null);
                    return;
                }

                if (_detailReqBySendId.TryRemove(data.dwSendID, out var reqId) &&
                    _pendingDetails.TryRemove(reqId, out var pending))
                {
                    Debug.WriteLine($"[SimConnectFacilityClient] Detalhe {pending.Ident} falhou com {(SIMCONNECT_EXCEPTION)data.dwException} (SendID={data.dwSendID}).");
                    pending.Tcs.TrySetResult(null);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimConnectFacilityClient] Erro em HandleException: {ex.Message}");
            }
        }

        private void OnListInactivityTimeout(ActiveListRequest active)
        {
            try
            {
                bool matches;
                lock (_listLock)
                {
                    matches = ReferenceEquals(_activeList, active);
                }

                if (matches)
                {
                    _log?.Invoke("Tempo limite de 120 s sem novos pacotes na lista de aeroportos.");
                    active.CompletionTcs.TrySetResult(null);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimConnectFacilityClient] Erro no timeout da lista: {ex.Message}");
            }
        }

        private uint SafeGetLastSentPacketId()
        {
            try
            {
                return _simConnect.GetLastSentPacketID();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimConnectFacilityClient] GetLastSentPacketID falhou: {ex.Message}");
                return 0;
            }
        }

        private void ThrowIfDisposedOrCancelled(CancellationToken ct)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new OperationCanceledException("SimConnectFacilityClient descartado.");
            }
            ct.ThrowIfCancellationRequested();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                _simConnect.OnRecvAirportList -= HandleAirportList;
                _simConnect.OnRecvFacilityData -= HandleFacilityData;
                _simConnect.OnRecvFacilityDataEnd -= HandleFacilityDataEnd;
                _simConnect.OnRecvException -= HandleException;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimConnectFacilityClient] Erro ao desassinar eventos: {ex.Message}");
            }

            try
            {
                _disposeCts.Cancel();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimConnectFacilityClient] Erro ao cancelar CTS: {ex.Message}");
            }

            lock (_listLock)
            {
                if (_activeList != null)
                {
                    _activeList.FirstPacketOrErrorTcs.TrySetCanceled();
                    _activeList.CompletionTcs.TrySetCanceled();
                    _activeList.InactivityTimer?.Dispose();
                    _activeList = null;
                }
            }

            foreach (var kvp in _pendingDetails)
            {
                if (_pendingDetails.TryRemove(kvp.Key, out var pending))
                {
                    pending.Tcs.TrySetCanceled();
                }
            }
            _detailReqBySendId.Clear();
            _disposeCts.Dispose();
        }
    }
}
