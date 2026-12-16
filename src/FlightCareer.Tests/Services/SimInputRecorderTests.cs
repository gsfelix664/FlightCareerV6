using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlightCareer.Application.Interfaces;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using FlightCareer.Infrastructure.Services;
using Xunit;

namespace FlightCareer.Tests.Services
{
    /// <summary>
    /// A gravação da entrada do addon (-input.jsonl.gz) precisa voltar exatamente ao struct original,
    /// porque é a base da reprodução no modo Debug e do piloto de teste.
    /// </summary>
    public class SimInputRecorderTests
    {
        private static readonly JsonSerializerOptions ReadOptions = new()
        {
            IncludeFields = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        [Fact]
        public void GravaEReconstroiTelemetriaCombustivelEMarcadores()
        {
            var sim = new EventSim();
            var recorder = new SimInputRecorder(sim);
            string path = Path.Combine(Path.GetTempPath(), $"fc-input-{Guid.NewGuid():N}.jsonl.gz");
            try
            {
                var tel = new SimTelemetry
                {
                    Title = "Cessna 152",
                    Latitude = -23.5,
                    Longitude = -46.6,
                    VerticalSpeed = -312.5,
                    PlanePitch = 10.3,
                    LightLanding = 1,
                    SimulationRate = 16,
                    GForce = double.NaN
                };

                recorder.Start(path);
                sim.RaiseTelemetry(tel);
                sim.RaiseFuel(new SimFuelState());
                recorder.Mark("pouso duro");
                sim.RaiseCrash();
                recorder.Stop();
                sim.RaiseTelemetry(tel); // depois do Stop não grava

                var lines = ReadLines(path);
                Assert.Equal(new[] { "meta", "tel", "fuel", "mark", "crash" }, lines.Select(l => l.GetProperty("k").GetString()).ToArray());

                var back = lines[1].GetProperty("d").Deserialize<SimTelemetry>(ReadOptions);
                Assert.Equal("Cessna 152", back.Title);
                Assert.Equal(-312.5, back.VerticalSpeed);
                Assert.Equal(10.3, back.PlanePitch);
                Assert.Equal(1, back.LightLanding);
                Assert.Equal(16, back.SimulationRate);
                Assert.True(double.IsNaN(back.GForce));
                Assert.True(DateTime.TryParse(lines[1].GetProperty("t").GetString(), out _));
                Assert.Equal("pouso duro", lines[3].GetProperty("d").GetProperty("text").GetString());
                Assert.Equal(5, recorder.LinesWritten);
            }
            finally
            {
                recorder.Dispose();
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Fact]
        public void LeitorDevolveEntradasEmOrdemComMarcadores()
        {
            var sim = new EventSim();
            var recorder = new SimInputRecorder(sim);
            string path = Path.Combine(Path.GetTempPath(), $"fc-input-{Guid.NewGuid():N}.jsonl.gz");
            try
            {
                recorder.Start(path);
                sim.RaiseTelemetry(new SimTelemetry { Title = "C172", Altitude = 1999 });
                recorder.Mark("decolando");
                recorder.Record("fast", new { OnGround = 1.0, VerticalSpeed = -137.0 });
                recorder.Stop();

                var log = SimInputLogReader.Read(path);
                Assert.Equal(0, log.SkippedLines);
                Assert.Equal(new[] { "meta", "tel", "mark", "fast" }, log.Entries.Select(e => e.Kind).ToArray());
                Assert.Equal(0.0, log.Entries[0].OffsetSeconds);
                Assert.True(log.Entries.Zip(log.Entries.Skip(1)).All(p => p.Second.OffsetSeconds >= p.First.OffsetSeconds));
                Assert.Equal(1999, log.Entries[1].As<SimTelemetry>().Altitude);
                Assert.Equal("decolando", Assert.Single(log.Marks).Text);
                Assert.Equal(0, log.IndexAt(0));
                Assert.Equal(log.Entries.Count, log.IndexAt(9999));
            }
            finally
            {
                recorder.Dispose();
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Fact]
        public void LeitorIgnoraLinhaQuebradaSemPerderAsOutras()
        {
            string text =
                "{\"t\":\"2026-12-06T12:00:00.0000000Z\",\"k\":\"meta\",\"d\":{}}\n" +
                "{\"t\":\"2026-12-06T12:00:01.5000000Z\",\"k\":\"tel\",\"d\":{\"Altitude\":2000}}\n" +
                "{\"t\":\"2026-12-06T12:00:02";
            var log = SimInputLogReader.Read(new StringReader(text));
            Assert.Equal(2, log.Entries.Count);
            Assert.Equal(1, log.SkippedLines);
            Assert.Equal(1.5, log.Entries[1].OffsetSeconds, 3);
            Assert.Equal(1.5, log.DurationSeconds, 3);
        }

        [Fact]
        public void Read_SetsUtcOfEachEntryAndStartUtc()
        {
            string text =
                "{\"t\":\"2026-12-06T12:18:17.2500000Z\",\"k\":\"meta\",\"d\":{}}\n" +
                "{\"t\":\"2026-12-06T12:18:19.7500000Z\",\"k\":\"tel\",\"d\":{\"Altitude\":2050}}\n";

            var log = SimInputLogReader.Read(new StringReader(text));

            var expected0 = new DateTime(2026, 12, 6, 12, 18, 17, 250, DateTimeKind.Utc);
            var expected1 = new DateTime(2026, 12, 6, 12, 18, 19, 750, DateTimeKind.Utc);

            Assert.Equal(2, log.Entries.Count);
            Assert.Equal(expected0, log.Entries[0].Utc);
            Assert.Equal(DateTimeKind.Utc, log.Entries[0].Utc.Kind);
            Assert.Equal(expected1, log.Entries[1].Utc);
            Assert.Equal(DateTimeKind.Utc, log.Entries[1].Utc.Kind);
            Assert.Equal(expected0, log.StartUtc);
            Assert.Equal(DateTimeKind.Utc, log.StartUtc.Kind);
        }

        private static List<JsonElement> ReadLines(string path)
        {
            using var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
            using var reader = new StreamReader(gz);
            var result = new List<JsonElement>();
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length > 0) result.Add(JsonDocument.Parse(line).RootElement.Clone());
            }
            return result;
        }

        private sealed class EventSim : ISimConnectService
        {
            public event EventHandler? OnConnected { add { } remove { } }
            public event EventHandler? OnDisconnected { add { } remove { } }
            public event EventHandler<SimTelemetry>? OnDataReceived;
            public event EventHandler? OnCrashEvent;
            public event Action? OnAircraftReloaded { add { } remove { } }
            public event Action<SimFuelState>? OnFuelStateReceived;
            public event Action<SimWeightState>? OnWeightStateReceived { add { } remove { } }
            public event Action<SimIntegrityState>? OnIntegrityStateReceived { add { } remove { } }

            public void RaiseTelemetry(SimTelemetry t) => OnDataReceived?.Invoke(this, t);
            public void RaiseFuel(SimFuelState f) => OnFuelStateReceived?.Invoke(f);
            public void RaiseCrash() => OnCrashEvent?.Invoke(this, EventArgs.Empty);

            public bool IsCrashed { get; set; }
            public bool DebugMode { get; set; }
            public bool IsConnected => true;
            public SimTelemetry CurrentData => default;
            public SimFuelState CurrentFuelState => default;
            public SimWeightState CurrentWeightState => default;
            public bool HasWeightState => false;
            public SimIntegrityState CurrentIntegrityState => default;
            public int TurbineEngineCount => 0;
            public void ResetCrashState() { }
            public void SetDebugData(SimTelemetry data) { }
            public void Initialize(IntPtr windowHandle) { }
            public void Connect() { }
            public void Disconnect() { }
            public void SetFailure(string eventName) { }
            public void SendEvent(string eventName, uint data = 0) { }
            public void ClearSimFailures() { }
            public void SetEngineFire(bool isOnFire, int engineIndex = 1) { }
            public void SetOilLeakedPercent(double percent, int engineIndex = 1) { }
            public void SetAlternatorConnected(int alternatorIndex, bool connected) { }
            public void WriteFlapSurfacePercent(double fraction) { }
            public void SetTurbineLosses(int engineIndex, TurbineLosses losses) { }
            public TurbineLosses GetTurbineLosses(int engineIndex) => TurbineLosses.None;
            public IReadOnlyList<FuelTank> GetActiveFuelTanks() => Array.Empty<FuelTank>();
            public void SetFuelTanks(IReadOnlyList<(string simVar, double gallons)> tanks) { }
        }
    }
}
