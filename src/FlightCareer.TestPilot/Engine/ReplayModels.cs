using System;
using System.Collections.Generic;
using FlightCareer.Application.DTOs;
using FlightCareer.TestPilot.Audit;

namespace FlightCareer.TestPilot.Engine
{
    public sealed class ReplayOptions
    {
        public string InputPath { get; set; } = string.Empty;
        public List<string> RecPaths { get; set; } = new();
        public string? DbPath { get; set; }
        public string? Pilot { get; set; }
        public string? Aircraft { get; set; }
        public string? Mission { get; set; }
        public string Start { get; set; } = "auto";
        public int Seed { get; set; } = 1;
        public string? OutDir { get; set; }
        public bool KeepDb { get; set; }
    }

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
        string MissionFitReason = "");

    public sealed class ReplayResult
    {
        public bool Started { get; set; }
        public string? StartBlockedReason { get; set; }
        public bool Finished { get; set; }
        public bool Cancelled { get; set; }
        public bool TotalLoss { get; set; }
        public FlightOutcome? Outcome { get; set; }
        public PreparedFlight? Prepared { get; set; }
        public CareerSnapshot? Before { get; set; }
        public CareerSnapshot? After { get; set; }
        public long AppErrorsBytesBefore { get; set; }
        public string AppErrorsNewText { get; set; } = string.Empty;
        public double FinalOnboardFuelGallons { get; set; }
        public List<string> Alerts { get; } = new();
        public List<(DateTime Utc, string Status)> StatusLog { get; } = new();
        public List<string> Marks { get; } = new();
        public int EventsDelivered { get; set; }
        public double VirtualFlightSeconds { get; set; }
        public double WallSeconds { get; set; }
        public string RunDirectory { get; set; } = string.Empty;
        public string? BlackboxPath { get; set; }
    }
}
