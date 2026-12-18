using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlightCareer.Application.Interfaces;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;

namespace FlightCareer.Infrastructure.Services
{
    /// <summary>
    /// Grava tudo o que o addon recebe do simulador, pacote a pacote, para reproduzir o voo no app
    /// (modo Debug) e servir de base ao piloto de teste (docs/plans/piloto-teste-automatico.md).
    /// Formato: JSON Lines compactado (<c>-input.jsonl.gz</c>), uma linha por evento:
    /// <c>{"t":"UTC ISO","k":"tel|fuel|weight|integrity|crash|reload|mark|fast|failure|masked|observed","d":{...}}</c>.
    /// Liga e desliga junto com o REC do HUD.
    /// </summary>
    public sealed class SimInputRecorder : IDisposable
    {
        public const int FormatVersion = 1;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            IncludeFields = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        private readonly ISimConnectService _sim;
        private readonly object _lock = new();
        private StreamWriter? _writer;
        private DateTime _lastFlushUtc = DateTime.UtcNow;

        public string? CurrentFilePath { get; private set; }
        public long LinesWritten { get; private set; }

        public SimInputRecorder(ISimConnectService sim)
        {
            _sim = sim ?? throw new ArgumentNullException(nameof(sim));
        }

        public void Start(string filePath)
        {
            Stop();
            try
            {
                var gz = new GZipStream(new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.Read), CompressionLevel.Fastest);
                lock (_lock)
                {
                    _writer = new StreamWriter(gz, new UTF8Encoding(false));
                    CurrentFilePath = filePath;
                    LinesWritten = 0;
                }
                Write("meta", new { version = FormatVersion, app = "FlightCareer", debugMode = _sim.DebugMode });

                _sim.OnDataReceived += HandleTelemetry;
                _sim.OnFuelStateReceived += HandleFuel;
                _sim.OnWeightStateReceived += HandleWeight;
                _sim.OnIntegrityStateReceived += HandleIntegrity;
                _sim.OnCrashEvent += HandleCrash;
                _sim.OnAircraftReloaded += HandleReload;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SimInputRecorder] Falha ao iniciar '{filePath}': {ex.Message}");
                Stop();
            }
        }

        public void Mark(string text) => Write("mark", new { text });

        /// <summary>
        /// Grava um evento que não está em <see cref="ISimConnectService"/> (leitura rápida de toque,
        /// estado de panes, comandos do piloto). Sem gravação ativa, não faz nada.
        /// </summary>
        public void Record<T>(string kind, T payload) => Write(kind, payload);

        public void Stop()
        {
            _sim.OnDataReceived -= HandleTelemetry;
            _sim.OnFuelStateReceived -= HandleFuel;
            _sim.OnWeightStateReceived -= HandleWeight;
            _sim.OnIntegrityStateReceived -= HandleIntegrity;
            _sim.OnCrashEvent -= HandleCrash;
            _sim.OnAircraftReloaded -= HandleReload;

            lock (_lock)
            {
                if (_writer == null) return;
                try
                {
                    _writer.Flush();
                    _writer.Dispose();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[SimInputRecorder] Erro ao fechar: {ex.Message}");
                }
                finally
                {
                    _writer = null;
                }
            }
        }

        private void HandleTelemetry(object? sender, SimTelemetry data) => Write("tel", data);
        private void HandleFuel(SimFuelState s) => Write("fuel", s);
        private void HandleWeight(SimWeightState s) => Write("weight", s);
        private void HandleIntegrity(SimIntegrityState s) => Write("integrity", s);
        private void HandleCrash(object? sender, EventArgs e) => Write("crash", new { });
        private void HandleReload() => Write("reload", new { });

        private void Write<T>(string kind, T payload)
        {
            lock (_lock)
            {
                if (_writer == null) return;
                try
                {
                    string json = JsonSerializer.Serialize(payload, JsonOptions);
                    _writer.Write("{\"t\":\"");
                    _writer.Write(DateTime.UtcNow.ToString("O"));
                    _writer.Write("\",\"k\":\"");
                    _writer.Write(kind);
                    _writer.Write("\",\"d\":");
                    _writer.Write(json);
                    _writer.WriteLine("}");
                    LinesWritten++;

                    if ((DateTime.UtcNow - _lastFlushUtc).TotalSeconds >= 5)
                    {
                        _writer.Flush();
                        _lastFlushUtc = DateTime.UtcNow;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[SimInputRecorder] Erro ao gravar '{kind}': {ex.Message}");
                }
            }
        }

        public void Dispose() => Stop();
    }
}
