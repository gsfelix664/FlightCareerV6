using System;
using System.Threading.Tasks;

namespace FlightCareer.Application.Interfaces
{
    public interface IDataSeeder
    {
        Task SeedAsync(Action<string, double>? progressCallback = null);
        bool IsSeeded();

        /// <summary>Abertura do app: cria a base se estiver vazia; se já existe, recalcula os tiers quando a versão das regras mudou.</summary>
        Task EnsureReadyAsync(Action<string, double>? progressCallback = null);
        Task SyncAircraftSpecsAsync();
        Task<int> RepairAirportTextAsync();
    }
}
