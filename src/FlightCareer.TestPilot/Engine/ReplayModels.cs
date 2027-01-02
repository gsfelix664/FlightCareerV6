using System;
using System.Collections.Generic;
using FlightCareer.Application.DTOs;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.TestPilot.Audit;
using FlightCareer.TestPilot.Scenarios.Chaos;
using FlightCareer.TestPilot.Scenarios.Mutations;

namespace FlightCareer.TestPilot.Engine
{
    public enum ExpectedOutcome
    {
        Concluido,
        Forcado,
        Perda
    }

    public sealed class ReplayOptions
    {
        public string InputPath { get; set; } = string.Empty;
        public List<string> RecPaths { get; set; } = new();
        public string? DbPath { get; set; }
        public string? WorkDbConnectionString { get; set; }
        public string? Pilot { get; set; }
        public string? Aircraft { get; set; }
        public string? Mission { get; set; }
        public string MissionPick { get; set; } = "melhor";
        public string Start { get; set; } = "auto";
        public string Cut { get; set; } = "auto";
        public string Expect { get; set; } = "auto";
        public string? BlackboxDir { get; set; }
        public int Seed { get; set; } = 1;
        public string? OutDir { get; set; }
        public bool UseOutDirDirectly { get; set; }
        public bool KeepDb { get; set; }
        public string? Mutations { get; set; }
        public string? Chaos { get; set; }
        public string? State { get; set; }
        public int Legs { get; set; } = 1;
        public string Refuel { get; set; } = "truck";
    }

    public sealed record ChainInfo(
        string RefuelMode,
        DateTime? TruckRequestedUtc,
        double RecordedRiseGallons,
        string IntermediateIcao,
        string FinalIcao,
        string FuelType,
        int AirportTierAtRefuel,
        DifficultyMode Difficulty,
        CareerSnapshot? ChainAfter);

    public sealed record CtdRecoveryInfo(
        double TriggerOffsetSeconds,
        bool RestartSucceeded,
        IReadOnlyList<string> RestartAlerts,
        string? ExceptionMessage,
        bool MissionStillExists,
        bool MissionStillAccepted,
        int NewFlightsCount);

    public sealed record PreparedFlight(
        Guid PilotId,
        Guid AircraftId,
        string AircraftPrefix,
        Guid MissionId,
        string MissionSubId,
        string MissionTitle,
        string OriginIcao,
        string ExpectedDestinationIcao,
        DateTime StartUtc,
        double StartFuelGallons,
        IReadOnlyList<string> Adjustments,
        bool MissionFitsTrack = true,
        string MissionFitReason = "",
        string MissionDestinationIcao = "");

    public sealed class ReplayResult
    {
        public int Seed { get; set; } = 1;
        public bool Started { get; set; }
        public string? StartBlockedReason { get; set; }
        public bool Finished { get; set; }
        public bool Cancelled { get; set; }
        public bool TotalLoss { get; set; }
        /// <summary><c>FlightMonitor.CurrentStatus</c> depois do encerramento: é o que o HUD relê a cada leitura.</summary>
        public string FinalMonitorStatus { get; set; } = string.Empty;
        public FlightOutcome? Outcome { get; set; }
        public PreparedFlight? Prepared { get; set; }
        public CareerSnapshot? Before { get; set; }
        public CareerSnapshot? After { get; set; }
        public CareerSnapshot? AfterRefinish { get; set; }
        public bool RefinishAttempted { get; set; }
        public string? RefinishError { get; set; }
        public long AppErrorsBytesBefore { get; set; }
        public string AppErrorsNewText { get; set; } = string.Empty;
        public double FinalOnboardFuelGallons { get; set; }
        public double UnpaidFuelGallons { get; set; }
        public List<string> Alerts { get; } = new();
        public List<(DateTime Utc, string Status)> StatusLog { get; } = new();
        public List<string> Marks { get; } = new();
        public List<string> ScenarioLog { get; } = new();
        public List<string> ActiveMutations { get; } = new();
        public List<ResolvedChaosEvent> ActiveChaos { get; } = new();
        public double PausedSeconds { get; set; }
        public CtdRecoveryInfo? CtdRecovery { get; set; }
        public RouteScenario? Route { get; set; }
        public bool HasScenario => ScenarioLog.Count > 0 || ActiveMutations.Count > 0 || ActiveChaos.Count > 0 || CtdRecovery != null || Route is { HasAny: true };
        public int EventsDelivered { get; set; }
        public double VirtualFlightSeconds { get; set; }
        /// <summary>Tempo de jogo do voo ativo (relógio × SIMULATION RATE, sem pausas), o mesmo que o logbook grava.</summary>
        public double SimFlightSeconds { get; set; }
        public double WallSeconds { get; set; }
        public string RunDirectory { get; set; } = string.Empty;
        public string? BlackboxPath { get; set; }
        public FlightTimeline? EffectiveTimeline { get; set; }
        public ExpectedOutcome ExpectedOutcome { get; set; } = ExpectedOutcome.Concluido;
        public string ExpectedOutcomeSource { get; set; } = "padrão (blackbox original não encontrado)";
        public string? LegSummary { get; set; }
        public int LegIndex { get; set; } = 1;
        public ReplayResult? NextLeg { get; set; }
        public ChainInfo? Chain { get; set; }
    }
}
