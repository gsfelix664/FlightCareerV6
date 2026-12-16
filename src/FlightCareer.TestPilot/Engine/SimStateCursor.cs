using System;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Fuel;
using FlightCareer.Domain.Integrity;
using FlightCareer.Domain.Sensors;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.UI.Services;

namespace FlightCareer.TestPilot.Engine
{
    /// <summary>
    /// Mantém o último estado conhecido de cada tipo de entrada da linha do tempo para injeção e métricas de perna.
    /// </summary>
    internal sealed class SimStateCursor
    {
        public SimTelemetry? LastTel { get; set; }
        public SimFuelState? LastFuel { get; set; }
        public SimWeightState? LastWeight { get; set; }
        public SimIntegrityState? LastIntegrity { get; set; }
        public SimFailureState? LastFailure { get; set; }
        public SensorFrame? LastFrame { get; set; }

        public bool IsMotionFrozen =>
            LastIntegrity is { } ig
            && (ig.IsSlewActive > 0.5 || ig.IsAltitudeFreezeOn > 0.5 || ig.IsAttitudeFreezeOn > 0.5 || ig.IsLatitudeLongitudeFreezeOn > 0.5);

        public void Update(TimelineEvent e)
        {
            if (e.Frame != null)
            {
                LastFrame = e.Frame;
                return;
            }

            if (e.Input == null) return;

            switch (e.Input.Kind)
            {
                case "tel": LastTel = e.Input.As<SimTelemetry>(); break;
                case "fuel": LastFuel = e.Input.As<SimFuelState>(); break;
                case "weight": LastWeight = e.Input.As<SimWeightState>(); break;
                case "integrity": LastIntegrity = e.Input.As<SimIntegrityState>(); break;
                case "failure": LastFailure = e.Input.As<SimFailureState>(); break;
            }
        }

        /// <summary>
        /// Coleta estados auxiliares anteriores ao corte da linha do tempo, descartando o <c>tel</c> pré-recorte.
        /// </summary>
        public void AdvancePreSlice(FlightTimeline fullTimeline, DateTime sliceFromUtc)
        {
            for (int i = 0; i < fullTimeline.Events.Count && fullTimeline.Events[i].Utc < sliceFromUtc; i++)
            {
                Update(fullTimeline.Events[i]);
            }

            LastTel = null;
        }

        /// <summary>
        /// Avança os estados até <paramref name="startUtc"/> e retorna o índice do primeiro evento em ou após esse instante.
        /// </summary>
        public int AdvanceToStart(FlightTimeline timeline, DateTime startUtc)
        {
            int firstIdx = 0;
            while (firstIdx < timeline.Events.Count && timeline.Events[firstIdx].Utc < startUtc)
            {
                Update(timeline.Events[firstIdx]);
                firstIdx++;
            }

            if (!LastTel.HasValue)
            {
                for (int i = firstIdx; i < timeline.Events.Count && timeline.Events[i].Utc == startUtc; i++)
                {
                    Update(timeline.Events[i]);
                }

                LastTel ??= timeline.LastTelAtOrBefore(startUtc);
            }

            if (!LastTel.HasValue)
            {
                throw new InvalidOperationException($"Nenhum pacote 'tel' encontrado até {startUtc:O}.");
            }

            return firstIdx;
        }

        public SimStateCursor Clone() => new()
        {
            LastTel = LastTel,
            LastFuel = LastFuel,
            LastWeight = LastWeight,
            LastIntegrity = LastIntegrity,
            LastFailure = LastFailure,
            LastFrame = LastFrame
        };

        public void InjectInto(
            FlightPipeline pipeline,
            bool includeFailure = true,
            bool includeFrame = true,
            DateTime? restampFrameUtc = null)
        {
            if (LastFuel.HasValue) pipeline.Sim.InjectDebugFuel(LastFuel.Value);
            if (LastWeight.HasValue) pipeline.Sim.InjectDebugWeight(LastWeight.Value);
            if (LastIntegrity.HasValue) pipeline.Sim.InjectDebugIntegrity(LastIntegrity.Value);
            if (includeFailure && LastFailure.HasValue) pipeline.Sim.InjectDebugFailure(LastFailure.Value);
            if (includeFrame && LastFrame != null)
            {
                var frame = restampFrameUtc.HasValue
                    ? new SensorFrame(LastFrame.Values, restampFrameUtc.Value, LastFrame.SimulationRate)
                    : LastFrame;
                pipeline.Frames.InjectDebugFrame(frame);
            }

            if (LastTel.HasValue) pipeline.Sim.SetDebugData(LastTel.Value);
        }

        public double? ComputeTotalOnboardFuelGallons()
        {
            if (!LastTel.HasValue) return null;

            double finalEx1 = LastWeight.HasValue ? LastWeight.Value.FuelTotalGallonsEx1 : 0.0;
            return SimLoadMath.TotalFuelGallons(
                finalEx1,
                LastTel.Value.FuelTotalGallons,
                LastTel.Value.UnusableFuelGallons);
        }
    }
}
