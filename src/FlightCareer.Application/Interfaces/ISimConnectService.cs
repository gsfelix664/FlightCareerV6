using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using System;
using System.Collections.Generic;

namespace FlightCareer.Application.Interfaces
{
    public interface ISimConnectService
    {
        event EventHandler? OnConnected;
        event EventHandler? OnDisconnected;
        event EventHandler<SimTelemetry>? OnDataReceived;
        event EventHandler? OnCrashEvent;
        event Action? OnAircraftReloaded;
        event Action<SimFuelState>? OnFuelStateReceived;
        event Action<SimWeightState>? OnWeightStateReceived;
        event Action<SimIntegrityState>? OnIntegrityStateReceived;

        bool IsCrashed { get; set; }
        bool DebugMode { get; set; }
        bool IsConnected { get; }
        SimTelemetry CurrentData { get; }
        SimFuelState CurrentFuelState { get; }
        SimWeightState CurrentWeightState { get; }
        bool HasWeightState { get; }
        SimIntegrityState CurrentIntegrityState { get; }
        int TurbineEngineCount { get; }

        void ResetCrashState();
        void SetDebugData(SimTelemetry data);
        void Initialize(IntPtr windowHandle);
        void Connect();
        void Disconnect();
        void SetFailure(string eventName);
        void SendEvent(string eventName, uint data = 0);
        void ClearSimFailures();
        void SetEngineFire(bool isOnFire, int engineIndex = 1);
        void SetOilLeakedPercent(double percent, int engineIndex = 1);
        void SetAlternatorConnected(int alternatorIndex, bool connected);
        void WriteFlapSurfacePercent(double fraction);
        void SetTurbineLosses(int engineIndex, Domain.Components.TurbineLosses losses);
        Domain.Components.TurbineLosses GetTurbineLosses(int engineIndex);
        IReadOnlyList<FuelTank> GetActiveFuelTanks();
        void SetFuelTanks(IReadOnlyList<(string simVar, double gallons)> tanks);
    }
}
