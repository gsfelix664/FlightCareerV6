using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace FlightCareer.TestPilot.Engine
{
    /// <summary>
    /// Cria uma cópia isolada do banco SQLite (incluindo alterações em WAL) via backup online em modo somente leitura,
    /// garantindo que o banco original do usuário nunca seja alterado.
    /// </summary>
    public static class DatabaseCopy
    {
        public static async Task<string> CreateAsync(string sourceDb, string workDir)
        {
            if (!File.Exists(sourceDb))
            {
                throw new FileNotFoundException($"Banco de origem não encontrado: {sourceDb}", sourceDb);
            }

            Directory.CreateDirectory(workDir);
            string destDb = Path.Combine(workDir, "flightcareer.db");

            var srcCs = new SqliteConnectionStringBuilder
            {
                DataSource = sourceDb,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ConnectionString;

            var dstCs = new SqliteConnectionStringBuilder
            {
                DataSource = destDb,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            }.ConnectionString;

            await using (var src = new SqliteConnection(srcCs))
            await using (var dst = new SqliteConnection(dstCs))
            {
                await src.OpenAsync();
                await dst.OpenAsync();
                src.BackupDatabase(dst);
            }

            var factory = new WorkDbContextFactory(destDb);
            await using (var ctx = await factory.CreateDbContextAsync())
            {
                await ctx.EnsureSchemaUpdatedAsync();
            }

            return destDb;
        }

        public static void Cleanup(string workDir, string workDbPath, bool keepDb, string runDir, Action<string>? log = null)
        {
            SqliteConnection.ClearAllPools();

            if (keepDb && File.Exists(workDbPath))
            {
                try
                {
                    Directory.CreateDirectory(runDir);
                    string savedDb = Path.Combine(runDir, "flightcareer.db");
                    var srcCs = new SqliteConnectionStringBuilder
                    {
                        DataSource = workDbPath,
                        Mode = SqliteOpenMode.ReadOnly,
                        Pooling = false
                    }.ConnectionString;
                    var dstCs = new SqliteConnectionStringBuilder
                    {
                        DataSource = savedDb,
                        Mode = SqliteOpenMode.ReadWriteCreate,
                        Pooling = false
                    }.ConnectionString;

                    using var src = new SqliteConnection(srcCs);
                    using var dst = new SqliteConnection(dstCs);
                    src.Open();
                    dst.Open();
                    src.BackupDatabase(dst);
                    SqliteConnection.ClearAllPools();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[DatabaseCopy] Falha ao preservar banco em '{runDir}': {ex.Message}");
                    log?.Invoke($"[AVISO] Falha ao preservar banco em '{runDir}': {ex.Message}");
                }
            }

            try
            {
                if (Directory.Exists(workDir))
                {
                    Directory.Delete(workDir, recursive: true);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DatabaseCopy] Falha ao apagar pasta temporária '{workDir}': {ex.Message}");
                log?.Invoke($"[AVISO] Falha ao apagar pasta temporária '{workDir}': {ex.Message}");
            }
        }
    }
}
