using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using FlightCareer.Domain.Fuel;
using Microsoft.FlightSimulator.SimConnect;

namespace FlightCareer.UI.Services
{
    /// <summary>
    /// Leitor somente leitura das estações de peso (contagem e nomes UTF-8) e do CG/limites do avião carregado no MSFS.
    /// Usa definições SimConnect próprias (5000 e 5001) para não alterar WeightStateRead.
    /// </summary>
    public sealed class PayloadStationReader : IDisposable
    {
        public const int MetaDefId = 5000;
        public const int MetaRequestId = 5000;
        public const int NamesDefId = 5001;
        public const int NamesRequestId = 5001;

        private const int MaxStations = 15;
        private const int NameByteLength = 256;
        private const double DoubleEpsilon = 1e-4;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct PayloadMetaData
        {
            public double StationCount;
            public double CgPercent;
            public double CgFwdLimit;
            public double CgAftLimit;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct PayloadNamesData
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = MaxStations * NameByteLength)]
            public byte[] RawNames;
        }

        private readonly SimConnectService _simConnectService;
        private readonly object _sync = new();
        private readonly string[] _decodedNames = new string[MaxStations];

        private SimConnect? _currentSimConnect;
        private int? _stationCount;
        private bool _hasNames;
        private bool _disposed;

        public IReadOnlyList<PayloadStation> Stations { get; private set; } = Array.Empty<PayloadStation>();
        public double? CgPercent { get; private set; }
        public double? CgFwdLimit { get; private set; }
        public double? CgAftLimit { get; private set; }

        public event Action? Updated;

        public PayloadStationReader(SimConnectService simConnectService)
        {
            _simConnectService = simConnectService ?? throw new ArgumentNullException(nameof(simConnectService));

            for (int i = 0; i < MaxStations; i++)
                _decodedNames[i] = string.Empty;

            _simConnectService.OnSimConnectReady += HandleSimConnectReady;
            _simConnectService.OnDisconnected += HandleDisconnected;

            if (_simConnectService.Raw != null)
            {
                HandleSimConnectReady(_simConnectService.Raw);
            }
        }

        private void HandleSimConnectReady(SimConnect sc)
        {
            if (_disposed || sc == null || ReferenceEquals(_currentSimConnect, sc))
                return;

            DetachFromSimConnect();
            _currentSimConnect = sc;

            try
            {
                sc.OnRecvSimobjectData += OnRecvSimobjectData;

                // Definição 5000: contagem de estações e limites de CG
                sc.ClearDataDefinition((DEFINITIONS)MetaDefId);
                sc.AddToDataDefinition((DEFINITIONS)MetaDefId, "PAYLOAD STATION COUNT", "Number", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SimConnect.SIMCONNECT_UNUSED);
                sc.AddToDataDefinition((DEFINITIONS)MetaDefId, "CG PERCENT", "Percent", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SimConnect.SIMCONNECT_UNUSED);
                sc.AddToDataDefinition((DEFINITIONS)MetaDefId, "CG FWD LIMIT", "Percent", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SimConnect.SIMCONNECT_UNUSED);
                sc.AddToDataDefinition((DEFINITIONS)MetaDefId, "CG AFT LIMIT", "Percent", SIMCONNECT_DATATYPE.FLOAT64, 0.0f, SimConnect.SIMCONNECT_UNUSED);
                sc.RegisterDataDefineStruct<PayloadMetaData>((DEFINITIONS)MetaDefId);
                sc.RequestDataOnSimObject((DATA_REQUESTS)MetaRequestId, (DEFINITIONS)MetaDefId,
                    SimConnect.SIMCONNECT_OBJECT_ID_USER, SIMCONNECT_PERIOD.SECOND, SIMCONNECT_DATA_REQUEST_FLAG.CHANGED, 0, 0, 0);

                // Definição 5001: nomes das estações 1..15 (UTF-8 em bytes crus)
                sc.ClearDataDefinition((DEFINITIONS)NamesDefId);
                for (int i = 1; i <= MaxStations; i++)
                {
                    sc.AddToDataDefinition((DEFINITIONS)NamesDefId, $"PAYLOAD STATION NAME:{i}", null, SIMCONNECT_DATATYPE.STRING256, 0.0f, SimConnect.SIMCONNECT_UNUSED);
                }
                sc.RegisterDataDefineStruct<PayloadNamesData>((DEFINITIONS)NamesDefId);
                sc.RequestDataOnSimObject((DATA_REQUESTS)NamesRequestId, (DEFINITIONS)NamesDefId,
                    SimConnect.SIMCONNECT_OBJECT_ID_USER, SIMCONNECT_PERIOD.SECOND, SIMCONNECT_DATA_REQUEST_FLAG.CHANGED, 0, 0, 0);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PayloadStationReader] Erro ao registrar definições SimConnect: {ex.Message}");
            }
        }

        private void OnRecvSimobjectData(SimConnect sender, SIMCONNECT_RECV_SIMOBJECT_DATA data)
        {
            try
            {
                if (_disposed || data.dwData == null || data.dwData.Length == 0)
                    return;

                bool changed = false;

                if (data.dwRequestID == (uint)MetaRequestId && data.dwData[0] is PayloadMetaData meta)
                {
                    int count = double.IsFinite(meta.StationCount)
                        ? Math.Clamp((int)Math.Round(meta.StationCount), 0, MaxStations)
                        : 0;
                    double? cg = double.IsFinite(meta.CgPercent) ? meta.CgPercent : null;
                    double? fwd = double.IsFinite(meta.CgFwdLimit) ? meta.CgFwdLimit : null;
                    double? aft = double.IsFinite(meta.CgAftLimit) ? meta.CgAftLimit : null;

                    lock (_sync)
                    {
                        bool cgChanged = !AreClose(CgPercent, cg)
                            || !AreClose(CgFwdLimit, fwd)
                            || !AreClose(CgAftLimit, aft);
                        bool countChanged = _stationCount != count;

                        _stationCount = count;
                        CgPercent = cg;
                        CgFwdLimit = fwd;
                        CgAftLimit = aft;

                        if (countChanged)
                        {
                            var rebuilt = BuildStationsLocked();
                            if (!StationsEqual(Stations, rebuilt))
                            {
                                Stations = rebuilt;
                                changed = true;
                            }
                        }

                        if (cgChanged)
                            changed = true;
                    }
                }
                else if (data.dwRequestID == (uint)NamesRequestId && data.dwData[0] is PayloadNamesData names && names.RawNames != null)
                {
                    lock (_sync)
                    {
                        int totalBytes = names.RawNames.Length;
                        for (int i = 0; i < MaxStations; i++)
                        {
                            int offset = i * NameByteLength;
                            if (offset >= totalBytes)
                            {
                                _decodedNames[i] = string.Empty;
                                continue;
                            }

                            int available = Math.Min(NameByteLength, totalBytes - offset);
                            _decodedNames[i] = DecodeUtf8NullTerminated(names.RawNames, offset, available);
                        }

                        _hasNames = true;

                        if (_stationCount.HasValue)
                        {
                            var rebuilt = BuildStationsLocked();
                            if (!StationsEqual(Stations, rebuilt))
                            {
                                Stations = rebuilt;
                                changed = true;
                            }
                        }
                    }
                }
                else
                {
                    return;
                }

                if (changed)
                {
                    Updated?.Invoke();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PayloadStationReader] Erro ao processar pacote SimConnect: {ex.Message}");
            }
        }

        private void HandleDisconnected(object? sender, EventArgs e)
        {
            DetachFromSimConnect();

            lock (_sync)
            {
                _stationCount = null;
                _hasNames = false;
                for (int i = 0; i < MaxStations; i++)
                    _decodedNames[i] = string.Empty;
                Stations = Array.Empty<PayloadStation>();
                CgPercent = null;
                CgFwdLimit = null;
                CgAftLimit = null;
            }

            Updated?.Invoke();
        }

        private void DetachFromSimConnect(bool cancelRequests = false)
        {
            var sc = _currentSimConnect;
            if (sc == null) return;
            _currentSimConnect = null;

            if (cancelRequests)
            {
                try
                {
                    sc.RequestDataOnSimObject((DATA_REQUESTS)MetaRequestId, (DEFINITIONS)MetaDefId,
                        SimConnect.SIMCONNECT_OBJECT_ID_USER, SIMCONNECT_PERIOD.NEVER, SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
                    sc.RequestDataOnSimObject((DATA_REQUESTS)NamesRequestId, (DEFINITIONS)NamesDefId,
                        SimConnect.SIMCONNECT_OBJECT_ID_USER, SIMCONNECT_PERIOD.NEVER, SIMCONNECT_DATA_REQUEST_FLAG.DEFAULT, 0, 0, 0);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[PayloadStationReader] Erro ao cancelar requisições SimConnect: {ex.Message}");
                }
            }

            try
            {
                sc.OnRecvSimobjectData -= OnRecvSimobjectData;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PayloadStationReader] Erro ao desassociar handler SimConnect: {ex.Message}");
            }
        }

        private IReadOnlyList<PayloadStation> BuildStationsLocked()
        {
            if (!_stationCount.HasValue || _stationCount.Value <= 0 || !_hasNames)
                return Array.Empty<PayloadStation>();

            int count = _stationCount.Value;
            var list = new PayloadStation[count];
            for (int i = 0; i < count; i++)
            {
                list[i] = new PayloadStation(i + 1, _decodedNames[i]);
            }
            return list;
        }

        private static string DecodeUtf8NullTerminated(byte[] buffer, int offset, int length)
        {
            int zeroIdx = Array.IndexOf(buffer, (byte)0, offset, length);
            int byteCount = zeroIdx >= 0 ? zeroIdx - offset : length;
            if (byteCount <= 0)
                return string.Empty;

            return Encoding.UTF8.GetString(buffer, offset, byteCount).Trim();
        }

        private static bool AreClose(double? a, double? b)
        {
            if (a.HasValue != b.HasValue) return false;
            if (!a.HasValue) return true;
            return Math.Abs(a.Value - b!.Value) <= DoubleEpsilon;
        }

        private static bool StationsEqual(IReadOnlyList<PayloadStation> a, IReadOnlyList<PayloadStation> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].Index != b[i].Index || !string.Equals(a[i].Name, b[i].Name, StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _simConnectService.OnSimConnectReady -= HandleSimConnectReady;
            _simConnectService.OnDisconnected -= HandleDisconnected;
            DetachFromSimConnect(cancelRequests: true);
        }
    }
}
