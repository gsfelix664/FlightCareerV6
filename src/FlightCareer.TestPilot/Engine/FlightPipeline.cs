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
        public RecordingFlightService FlightService { get; }
        public ComponentCatalog ComponentCatalog { get; }
        public PartCatalog PartCatalog { get; }
        public AircraftLimitResolver LimitResolver { get; }

        public FlightPipeline(string workDbPath, DateTime startUtc, int seed)
            : this(new WorkDbContextFactory(workDbPath), startUtc, seed)
        {
        }

        public FlightPipeline(WorkDbContextFactory factory, DateTime startUtc, int seed)
        {
            ArgumentNullException.ThrowIfNull(factory);

            Clock = new VirtualClock(startUtc);
            Sim = new SimConnectService { DebugMode = true };
            Frames = new SensorFrameReader(Sim);
            Factory = factory;

            _flightServiceContext = Factory.CreateDbContext();
            FlightService = new RecordingFlightService(
                _flightServiceContext,
                new PilotRepository(_flightServiceContext),
                new MissionGenerator(_flightServiceContext),
                Clock);

            ComponentCatalog = ComponentCatalog.LoadDefault();
            PartCatalog = PartCatalog.LoadDefault();
            var wearRules = WearRuleCatalog.LoadDefault();
            LimitResolver = new AircraftLimitCatalogLoader().CreateResolver();

            Monitor = new FlightMonitor(
                Sim,
                FlightService,
                Factory,
                ComponentCatalog,
                Frames,
                PartCatalog,
                wearRules,
                LimitResolver,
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
