using System;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Utils;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Repositories;
using FlightCareer.Infrastructure.Services;
using FlightCareer.UI.Services;

namespace FlightCareer.TestPilot.Engine
{
    /// <summary>
    /// Monta o pipeline real de voo em memória sem WPF (<see cref="SimConnectService"/> em DebugMode,
    /// <see cref="SensorFrameReader"/>, <see cref="FlightService"/> e <see cref="FlightMonitor"/> com <see cref="VirtualClock"/>).
    /// </summary>
    public sealed class FlightPipeline : IDisposable
    {
        private readonly AppDbContext _flightServiceContext;
        private bool _disposed;

        public VirtualClock Clock { get; }
        public SimConnectService Sim { get; }
        public SensorFrameReader Frames { get; }
        public FlightMonitor Monitor { get; }
        public WorkDbContextFactory Factory { get; }
        public PartCatalog PartCatalog { get; }

        public FlightPipeline(string workDbPath, DateTime startUtc, int seed)
        {
            Clock = new VirtualClock(startUtc);
            Sim = new SimConnectService { DebugMode = true };
            Frames = new SensorFrameReader(Sim);
            Factory = new WorkDbContextFactory(workDbPath);

            _flightServiceContext = Factory.CreateDbContext();
            var flightService = new FlightService(
                _flightServiceContext,
                new PilotRepository(_flightServiceContext),
                new MissionGenerator(_flightServiceContext));

            var componentCatalog = ComponentCatalog.LoadDefault();
            PartCatalog = PartCatalog.LoadDefault();
            var wearRules = WearRuleCatalog.LoadDefault();
            var limitResolver = new AircraftLimitCatalogLoader().CreateResolver();

            Monitor = new FlightMonitor(
                Sim,
                flightService,
                Factory,
                componentCatalog,
                Frames,
                PartCatalog,
                wearRules,
                limitResolver,
                Clock,
                new SystemRandomSource(seed));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (Monitor.IsMonitoring)
            {
                Monitor.StopMonitoring();
            }
            Monitor.WatchAircraft(null);
            Frames.Dispose();
            Sim.ResetDebugInjection();
            Sim.Shutdown();
            _flightServiceContext.Dispose();
        }

        /// <summary>Descarta o pipeline sem chamar StopMonitoring (simula CTD).</summary>
        public void DisposeAbruptly()
        {
            if (_disposed) return;
            _disposed = true;

            Frames.Dispose();
            Sim.ResetDebugInjection();
            Sim.Shutdown();
            _flightServiceContext.Dispose();
        }
    }
}
