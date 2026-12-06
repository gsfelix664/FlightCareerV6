using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlightCareer.UI.Services;

namespace FlightCareer.UI.ViewModels
{
    /// <summary>Ponto de partida da reprodução: início da gravação ou um marcador do piloto.</summary>
    public sealed record ReplayStartPoint(double OffsetSeconds, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>
    /// Painel "Reproduzir voo gravado" da janela de Debug (TP-0 de docs/plans/piloto-teste-automatico.md).
    /// </summary>
    public partial class DebugViewModel
    {
        private FlightReplayPlayer? _replay;

        [ObservableProperty] private string _replayFile = string.Empty;
        [ObservableProperty] private string _replayStatus = "Nenhum voo carregado";
        [ObservableProperty] private string _replayPosition = string.Empty;
        [ObservableProperty] private double _replaySpeed = 16;
        [ObservableProperty] private ReplayStartPoint? _replayStart;
        [ObservableProperty] private bool _replayRunning;
        [ObservableProperty] private bool _replayHolding;

        public ObservableCollection<ReplayStartPoint> ReplayStartPoints { get; } = new();
        public double[] ReplaySpeeds { get; } = { 1, 4, 8, 16, 32, 64 };

        private FlightReplayPlayer Replay
        {
            get
            {
                if (_replay == null)
                {
                    _replay = new FlightReplayPlayer(_simConnect);
                    _replay.StateChanged += OnReplayStateChanged;
                }
                return _replay;
            }
        }

        [RelayCommand]
        private void LoadReplay()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Voo gravado pelo REC (-input.jsonl.gz)",
                Filter = "Entrada do addon (*-input.jsonl.gz)|*-input.jsonl.gz|Todos (*.*)|*.*",
                InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlightCareer", "sensor-logs")
            };
            if (dialog.ShowDialog() != true) return;

            try
            {
                Replay.Load(dialog.FileName);
                ReplayFile = Path.GetFileName(dialog.FileName);
                ReplayStartPoints.Clear();
                ReplayStartPoints.Add(new ReplayStartPoint(0, "00:00 — início da gravação"));
                foreach (var (offset, text) in Replay.Log!.Marks)
                {
                    ReplayStartPoints.Add(new ReplayStartPoint(offset, $"{(int)(offset / 60):00}:{(int)(offset % 60):00} — {text}"));
                }
                ReplayStart = ReplayStartPoints[0];
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Debug/Replay] Falha ao carregar {dialog.FileName}: {ex}");
                ReplayStatus = $"Erro ao carregar: {ex.Message}";
            }
        }

        [RelayCommand]
        private async System.Threading.Tasks.Task PrepareReplay()
        {
            if (Replay.Log == null || Replay.IsRunning) return;
            // A injeção manual não pode disputar os pacotes com a reprodução
            _timer?.Stop();
            await Replay.RunAsync(ReplayStart?.OffsetSeconds ?? 0, ReplaySpeed);
        }

        [RelayCommand]
        private void PlayReplay() => _replay?.Continue();

        [RelayCommand]
        private void StopReplay() => _replay?.Stop();

        private void OnReplayStateChanged()
        {
            if (_replay == null) return;
            ReplayStatus = _replay.Status;
            ReplayRunning = _replay.IsRunning;
            ReplayHolding = _replay.IsHolding;
            double total = _replay.Log?.DurationSeconds ?? 0;
            ReplayPosition = $"{Fmt(_replay.PositionSeconds)} / {Fmt(total)}";
        }

        private static string Fmt(double seconds) => $"{(int)(seconds / 60):00}:{(int)(seconds % 60):00}";
    }
}
