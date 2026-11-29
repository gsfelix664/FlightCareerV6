using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FlightCareer.Domain.Airports.Sim;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Airports.Sim
{
    public class SimAirportImportSessionTests : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly DbContextOptions<AppDbContext> _options;
        private readonly TestDbContextFactory _factory;

        public SimAirportImportSessionTests()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
            _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
            _factory = new TestDbContextFactory(_options);

            using var db = new AppDbContext(_options);
            db.Database.EnsureCreated();
        }

        public void Dispose()
        {
            _connection.Dispose();
        }

        private sealed class TestDbContextFactory : IDbContextFactory<AppDbContext>
        {
            private readonly DbContextOptions<AppDbContext> _options;
            public TestDbContextFactory(DbContextOptions<AppDbContext> options) => _options = options;
            public AppDbContext CreateDbContext() => new(_options);
            public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(new AppDbContext(_options));
        }

        private sealed class FakeSimFacilityClient : ISimFacilityClient
        {
            private readonly Func<CancellationToken, Task<IReadOnlyList<SimAirportListItem>?>> _listHandler;
            private readonly Func<string, string, CancellationToken, Task<SimAirportDetail?>> _detailHandler;

            public int ListCalls { get; private set; }
            public int DetailCalls { get; private set; }

            public FakeSimFacilityClient(
                Func<CancellationToken, Task<IReadOnlyList<SimAirportListItem>?>> listHandler,
                Func<string, string, CancellationToken, Task<SimAirportDetail?>> detailHandler)
            {
                _listHandler = listHandler;
                _detailHandler = detailHandler;
            }

            public Task<IReadOnlyList<SimAirportListItem>?> RequestAirportListAsync(CancellationToken ct)
            {
                ListCalls++;
                return _listHandler(ct);
            }

            public Task<SimAirportDetail?> RequestDetailAsync(string ident, string region, CancellationToken ct)
            {
                DetailCalls++;
                return _detailHandler(ident, region, ct);
            }
        }

        private static SimAirportDetail MakeDetail(string ident, string region = "SB") =>
            new(
                Ident: ident,
                Region: region,
                Name: $"Aeroporto {ident}",
                Latitude: -23.5,
                Longitude: -46.6,
                AltitudeM: 750,
                Approaches: 2,
                Jetways: 4,
                TowerLatitude: -23.5,
                TowerLongitude: -46.6,
                Runways: new List<SimRunwayData>
                {
                    new(LengthM: 2000, WidthM: 45, SurfaceCode: 4, "IXX", "", HasLights: true)
                });

        [Fact]
        public async Task SimAirportImportSession_ImportaTudo()
        {
            var store = new SimAirportSyncStore(_factory);
            var list = new List<SimAirportListItem>
            {
                new("SBSP", "SB", -23.62, -46.65, 802),
                new("SBGR", "SB", -23.43, -46.47, 750),
                new("SBKP", "SB", -23.00, -47.13, 661)
            };
            var client = new FakeSimFacilityClient(
                _ => Task.FromResult<IReadOnlyList<SimAirportListItem>?>(list),
                (ident, region, _) => Task.FromResult<SimAirportDetail?>(MakeDetail(ident, region)));

            int resolveCalls = 0;
            var progressEvents = new List<SimImportProgress>();
            var session = new SimAirportImportSession(
                store,
                client,
                resolveCountries: () => { resolveCalls++; return Task.CompletedTask; },
                options: new SimImportOptions(BatchSize: 2, MaxInFlight: 2),
                progress: p => progressEvents.Add(p));

            var result = await session.RunAsync("1.0.0.0", enqueueRotation: false, CancellationToken.None);

            Assert.Equal(SimImportStatus.Completed, result.Status);
            Assert.Equal(3, result.Inserted);
            Assert.Equal(0, result.Failed);
            Assert.Equal(1, resolveCalls);
            Assert.Equal(0, await store.PendingCountAsync());
            Assert.NotEmpty(progressEvents);
            Assert.Equal(0, progressEvents.Last().Pending);

            await using var db = await _factory.CreateDbContextAsync();
            Assert.Equal(3, await db.Airports.CountAsync(a => a.IsInSimulator));
        }

        [Fact]
        public async Task SimAirportImportSession_ListaNula_NaoGrava()
        {
            var store = new SimAirportSyncStore(_factory);
            var client = new FakeSimFacilityClient(
                _ => Task.FromResult<IReadOnlyList<SimAirportListItem>?>(null),
                (_, _, _) => Task.FromResult<SimAirportDetail?>(null));

            int resolveCalls = 0;
            var session = new SimAirportImportSession(
                store,
                client,
                resolveCountries: () => { resolveCalls++; return Task.CompletedTask; });

            var result = await session.RunAsync("1.0.0.0", enqueueRotation: true, CancellationToken.None);

            Assert.Equal(SimImportStatus.ListUnavailable, result.Status);
            Assert.Equal(0, resolveCalls);

            await using var db = await _factory.CreateDbContextAsync();
            Assert.Empty(db.Airports);
            Assert.Empty(db.SimAirportQueue);
            Assert.Empty(db.SimSyncStates);
        }

        [Fact]
        public async Task SimAirportImportSession_LoteSemResposta_ParaSemGastarTentativas()
        {
            var store = new SimAirportSyncStore(_factory);
            var list = new List<SimAirportListItem>
            {
                new("SBSP", "SB", -23.62, -46.65, 802),
                new("SBGR", "SB", -23.43, -46.47, 750)
            };
            var client = new FakeSimFacilityClient(
                _ => Task.FromResult<IReadOnlyList<SimAirportListItem>?>(list),
                (_, _, _) => Task.FromResult<SimAirportDetail?>(null));

            int resolveCalls = 0;
            var session = new SimAirportImportSession(
                store,
                client,
                resolveCountries: () => { resolveCalls++; return Task.CompletedTask; },
                options: new SimImportOptions(StallBatchSize: 2));

            var result = await session.RunAsync("1.0.0.0", enqueueRotation: false, CancellationToken.None);

            Assert.Equal(SimImportStatus.Stalled, result.Status);
            Assert.Equal(0, result.Failed);
            Assert.Equal(0, resolveCalls);

            await using var db = await _factory.CreateDbContextAsync();
            var queue = await db.SimAirportQueue.ToListAsync();
            Assert.Equal(2, queue.Count);
            Assert.All(queue, q => Assert.Equal(0, q.Attempts));
        }

        [Fact]
        public async Task SimAirportImportSession_FalhaParcial_RepeteEDescartaNa3a()
        {
            var store = new SimAirportSyncStore(_factory);
            var list = new List<SimAirportListItem>
            {
                new("SBSP", "SB", -23.62, -46.65, 802),
                new("SBXX", "SB", -23.43, -46.47, 750)
            };
            var client = new FakeSimFacilityClient(
                _ => Task.FromResult<IReadOnlyList<SimAirportListItem>?>(list),
                (ident, region, _) => Task.FromResult<SimAirportDetail?>(
                    ident == "SBSP" ? MakeDetail(ident, region) : null));

            int resolveCalls = 0;
            var session = new SimAirportImportSession(
                store,
                client,
                resolveCountries: () => { resolveCalls++; return Task.CompletedTask; });

            var result = await session.RunAsync("1.0.0.0", enqueueRotation: false, CancellationToken.None);

            Assert.Equal(SimImportStatus.Completed, result.Status);
            Assert.Equal(1, result.Inserted);
            Assert.Equal(3, result.Failed);
            Assert.Equal(1, result.Dropped);
            Assert.Equal(0, await store.PendingCountAsync());
            Assert.Equal(1, resolveCalls);
        }

        [Theory]
        [InlineData(true, SimImportStatus.Completed, 0)]
        [InlineData(false, SimImportStatus.Stalled, 2)]
        public async Task SimAirportImportSession_LoteSemRespostaDepoisDeSucesso_SondaOSimulador(
            bool simStillAnswers, SimImportStatus expected, int pendingAfter)
        {
            var store = new SimAirportSyncStore(_factory);
            var list = new List<SimAirportListItem>
            {
                new("SBSP", "SB", -23.62, -46.65, 802),
                new("SBX1", "SB", -23.43, -46.47, 750),
                new("SBX2", "SB", -23.00, -47.13, 661)
            };
            int goodCalls = 0;
            var client = new FakeSimFacilityClient(
                _ => Task.FromResult<IReadOnlyList<SimAirportListItem>?>(list),
                (ident, region, _) => Task.FromResult<SimAirportDetail?>(
                    ident == "SBSP" && (++goodCalls == 1 || simStillAnswers) ? MakeDetail(ident, region) : null));

            // SBSP primeiro, em lotes de 1: depois do sucesso só sobram os que falham
            await store.ApplyListAsync(list, "1.0.0.0", DateTime.UtcNow);
            await store.PrioritizeAsync(new[] { "SBSP" }, 5);
            var session = new SimAirportImportSession(store, client, options: new SimImportOptions(BatchSize: 1));

            var result = await session.RunAsync("1.0.0.0", enqueueRotation: false, CancellationToken.None);

            Assert.Equal(expected, result.Status);
            Assert.Equal(pendingAfter, await store.PendingCountAsync());
        }

        [Fact]
        public async Task SimAirportImportSession_DetalheLongeDaLista_NaoGrava()
        {
            var store = new SimAirportSyncStore(_factory);
            var list = new List<SimAirportListItem> { new("KJFK", "K6", 40.64, -73.78, 4) };
            var client = new FakeSimFacilityClient(
                _ => Task.FromResult<IReadOnlyList<SimAirportListItem>?>(list),
                (ident, region, _) => Task.FromResult<SimAirportDetail?>(MakeDetail(ident, region)));

            var result = await new SimAirportImportSession(store, client)
                .RunAsync("1.0.0.0", enqueueRotation: false, CancellationToken.None);

            Assert.Equal(0, result.Inserted);
            Assert.Equal(1, result.Dropped);
            await using var db = await _factory.CreateDbContextAsync();
            Assert.Empty(db.Airports);
        }

        [Fact]
        public async Task SimAirportImportSession_Cancelado_GravaSoOsRecebidos()
        {
            var store = new SimAirportSyncStore(_factory);
            var list = new List<SimAirportListItem>
            {
                new("SBSP", "SB", -23.62, -46.65, 802),
                new("SBGR", "SB", -23.43, -46.47, 750),
                new("SBKP", "SB", -23.00, -47.13, 661)
            };

            using var cts = new CancellationTokenSource();
            var sbspDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var client = new FakeSimFacilityClient(
                _ => Task.FromResult<IReadOnlyList<SimAirportListItem>?>(list),
                async (ident, region, ct) =>
                {
                    if (ident == "SBSP")
                    {
                        var detail = MakeDetail(ident, region);
                        sbspDone.TrySetResult();
                        return detail;
                    }

                    await sbspDone.Task;
                    cts.Cancel();
                    await Task.Delay(5000, ct);
                    return MakeDetail(ident, region);
                });

            var session = new SimAirportImportSession(
                store,
                client,
                options: new SimImportOptions(BatchSize: 3, MaxInFlight: 3));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => session.RunAsync("1.0.0.0", enqueueRotation: false, cts.Token));

            await using var db = await _factory.CreateDbContextAsync();
            Assert.True(await db.Airports.AnyAsync(a => a.ICAO == "SBSP"));
            var remaining = await db.SimAirportQueue.ToListAsync();
            Assert.Equal(2, remaining.Count);
            Assert.All(remaining, q => Assert.Equal(0, q.Attempts));
        }

        [Fact]
        public async Task SimAirportImportSession_RespeitaMaxInFlight()
        {
            var store = new SimAirportSyncStore(_factory);
            var list = Enumerable.Range(1, 20)
                .Select(i => new SimAirportListItem($"SB{i:00}", "SB", -23.0 - i * 0.01, -46.0, 500))
                .ToList();

            int inFlight = 0;
            int maxObserved = 0;

            var client = new FakeSimFacilityClient(
                _ => Task.FromResult<IReadOnlyList<SimAirportListItem>?>(list),
                async (ident, region, ct) =>
                {
                    int current = Interlocked.Increment(ref inFlight);
                    int prevMax;
                    do
                    {
                        prevMax = Volatile.Read(ref maxObserved);
                        if (current <= prevMax) break;
                    } while (Interlocked.CompareExchange(ref maxObserved, current, prevMax) != prevMax);

                    await Task.Delay(15, ct);
                    Interlocked.Decrement(ref inFlight);
                    return MakeDetail(ident, region);
                });

            var session = new SimAirportImportSession(
                store,
                client,
                options: new SimImportOptions(BatchSize: 20, MaxInFlight: 4));

            var result = await session.RunAsync("1.0.0.0", enqueueRotation: false, CancellationToken.None);

            Assert.Equal(SimImportStatus.Completed, result.Status);
            Assert.Equal(20, result.Inserted);
            Assert.InRange(maxObserved, 2, 4);
        }

        [Fact]
        public async Task SimAirportImportSession_SegundaExecucaoSemMudanca_NaoPedeDetalhes()
        {
            var store = new SimAirportSyncStore(_factory);
            var list = new List<SimAirportListItem>
            {
                new("SBSP", "SB", -23.62, -46.65, 802),
                new("SBGR", "SB", -23.43, -46.47, 750)
            };
            var client = new FakeSimFacilityClient(
                _ => Task.FromResult<IReadOnlyList<SimAirportListItem>?>(list),
                (ident, region, _) => Task.FromResult<SimAirportDetail?>(MakeDetail(ident, region)));

            var session = new SimAirportImportSession(store, client);

            var first = await session.RunAsync("1.0.0.0", enqueueRotation: false, CancellationToken.None);
            Assert.Equal(SimImportStatus.Completed, first.Status);
            Assert.Equal(2, client.DetailCalls);

            int detailCallsBeforeSecond = client.DetailCalls;
            var second = await session.RunAsync("1.0.0.0", enqueueRotation: false, CancellationToken.None);

            Assert.Equal(SimImportStatus.Completed, second.Status);
            Assert.True(second.NoChange);
            Assert.Equal(detailCallsBeforeSecond, client.DetailCalls);
        }
    }
}
