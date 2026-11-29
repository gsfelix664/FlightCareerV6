using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FlightCareer.Domain.Airports.Sim
{
    public interface ISimFacilityClient
    {
        Task<IReadOnlyList<SimAirportListItem>?> RequestAirportListAsync(CancellationToken ct);
        Task<SimAirportDetail?> RequestDetailAsync(string ident, string region, CancellationToken ct);
    }
}
