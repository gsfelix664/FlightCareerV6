using System.Threading;
using System.Threading.Tasks;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.TestPilot.Engine
{
    public sealed class WorkDbContextFactory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options;

        public WorkDbContextFactory(string dbPath)
            : this(BuildOptions(new SqliteConnectionStringBuilder { DataSource = dbPath }.ConnectionString))
        {
        }

        private WorkDbContextFactory(DbContextOptions<AppDbContext> options)
        {
            _options = options;
        }

        public static WorkDbContextFactory FromConnectionString(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentException("Connection string não informada.", nameof(connectionString));
            }

            return new WorkDbContextFactory(BuildOptions(connectionString));
        }

        private static DbContextOptions<AppDbContext> BuildOptions(string connectionString) =>
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connectionString)
                .Options;

        public AppDbContext CreateDbContext() => new(_options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(_options));
    }
}
