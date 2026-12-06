using System;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.UI.Services;

namespace FlightCareer.TestPilot.Engine
{
    public static class InputDispatcher
    {
        public static void Dispatch(FlightPipeline pipeline, TimelineEvent evt, ReplayResult result)
        {
            if (evt.Frame != null)
            {
                pipeline.Frames.InjectDebugFrame(evt.Frame);
                return;
            }

            if (evt.Input == null) return;

            var entry = evt.Input;
            switch (entry.Kind)
            {
                case "tel":
                    pipeline.Sim.SetDebugData(entry.As<SimTelemetry>());
                    break;
                case "fuel":
                    pipeline.Sim.InjectDebugFuel(entry.As<SimFuelState>());
                    break;
                case "weight":
                    pipeline.Sim.InjectDebugWeight(entry.As<SimWeightState>());
                    break;
                case "integrity":
                    pipeline.Sim.InjectDebugIntegrity(entry.As<SimIntegrityState>());
                    break;
                case "failure":
                    pipeline.Sim.InjectDebugFailure(entry.As<SimFailureState>());
                    break;
                case "fast":
                    pipeline.Sim.InjectDebugFast(entry.As<SimFastFlightState>());
                    break;
                case "crash":
                    pipeline.Sim.InjectDebugCrash();
                    break;
                case "reload":
                    pipeline.Sim.InjectDebugReload();
                    break;
                case "masked":
                case "observed":
                {
                    string name = entry.Data.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                    uint data = entry.Data.TryGetProperty("data", out var d) && d.TryGetUInt32(out var v) ? v : 0u;
                    if (name.Length > 0)
                    {
                        pipeline.Sim.InjectDebugPilotEvent(name, data, masked: entry.Kind == "masked");
                    }
                    break;
                }
                case "mark":
                {
                    string text = entry.Data.TryGetProperty("text", out var t)
                        ? t.GetString() ?? string.Empty
                        : entry.Data.ToString();
                    result.Marks.Add($"{evt.Utc:HH:mm:ss}Z {text}");
                    break;
                }
                case "meta":
                    break;
            }
        }
    }
}
