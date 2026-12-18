using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace FlightCareer.TestPilot.Engine
{
    /// <summary>
    /// Mantém uma cópia mestre do banco em memória compartilhada (<c>Mode=Memory;Cache=Shared;Pooling=False</c>)
    /// e gera clones isolados para cada iteração do lote fuzz.
    /// </summary>
    public sealed class MemoryDatabaseMaster : IDisposable
    {
        private SqliteConnection? _guardian;
        private bool _disposed;

        public string ConnectionString { get; }

        private MemoryDatabaseMaster(string connectionString, SqliteConnection guardian)
        {
            ConnectionString = connectionString;
            _guardian = guardian;
        }

        public WorkDbContextFactory CreateFactory() => WorkDbContextFactory.FromConnectionString(ConnectionString);

        public static async Task<MemoryDatabaseMaster> LoadAsync(string sourceDbPath)
        {
            if (!File.Exists(sourceDbPath))
            {
                throw new FileNotFoundException($"Banco de origem não encontrado: {sourceDbPath}", sourceDbPath);
            }

            string srcCs = new SqliteConnectionStringBuilder
            {
                DataSource = sourceDbPath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ConnectionString;

            string masterCs = new SqliteConnectionStringBuilder
            {
                DataSource = $"fc-master-{Guid.NewGuid():N}",
                Mode = SqliteOpenMode.Memory,
                Cache = SqliteCacheMode.Shared,
                Pooling = false
            }.ConnectionString;

            var masterConn = new SqliteConnection(masterCs);
            try
            {
                await masterConn.OpenAsync();
                await using (var srcConn = new SqliteConnection(srcCs))
                {
                    await srcConn.OpenAsync();
                    srcConn.BackupDatabase(masterConn);
                }

                await using (var ctx = await WorkDbContextFactory.FromConnectionString(masterCs).CreateDbContextAsync())
                {
                    await ctx.EnsureSchemaUpdatedAsync();
                }

                return new MemoryDatabaseMaster(masterCs, masterConn);
            }
            catch
            {
                masterConn.Dispose();
                throw;
            }
        }

        public MemoryDatabaseLease Clone()
        {
            ObjectDisposedException.ThrowIf(_disposed || _guardian == null, this);

            string cloneCs = new SqliteConnectionStringBuilder
            {
                DataSource = $"fc-run-{Guid.NewGuid():N}",
                Mode = SqliteOpenMode.Memory,
                Cache = SqliteCacheMode.Shared,
                Pooling = false
            }.ConnectionString;

            var cloneConn = new SqliteConnection(cloneCs);
            try
            {
                cloneConn.Open();
                _guardian.BackupDatabase(cloneConn);
                return new MemoryDatabaseLease(cloneCs, cloneConn);
            }
            catch
            {
                cloneConn.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _guardian?.Dispose();
            _guardian = null;
        }
    }

    /// <summary>
    /// Clone isolado em memória cuja vida útil é garantida por uma conexão guardiã aberta até o <see cref="Dispose"/>.
    /// </summary>
    public sealed class MemoryDatabaseLease : IDisposable
    {
        private SqliteConnection? _guardian;
        private bool _disposed;

        public string ConnectionString { get; }

        internal MemoryDatabaseLease(string connectionString, SqliteConnection guardian)
        {
            ConnectionString = connectionString;
            _guardian = guardian;
        }

        public void SaveTo(string filePath)
        {
            ObjectDisposedException.ThrowIf(_disposed || _guardian == null, this);
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("Caminho de destino não informado.", nameof(filePath));
            }

            string? dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string dstCs = new SqliteConnectionStringBuilder
            {
                DataSource = filePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            }.ConnectionString;

            using var dst = new SqliteConnection(dstCs);
            dst.Open();
            _guardian.BackupDatabase(dst);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _guardian?.Dispose();
            _guardian = null;
        }
    }
}
