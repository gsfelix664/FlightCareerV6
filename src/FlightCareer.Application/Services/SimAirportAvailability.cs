using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Application.Interfaces;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.Application.Services
{
    public sealed record UnavailableContract(Mission Mission, IReadOnlyList<string> MissingIcaos);

    /// <summary>
    /// Consultas e filtros para garantir que apenas aeroportos presentes no simulador sejam usados
    /// quando a base está sincronizada.
    /// </summary>
    public static class SimAirportAvailability
    {
        public static List<Airport> OnlyInSimulator(IReadOnlyList<Airport> airports)
        {
            if (airports == null || airports.Count == 0)
            {
                return new List<Airport>();
            }

            bool hasSimScenery = false;
            for (int i = 0; i < airports.Count; i++)
            {
                if (airports[i].IsInSimulator)
                {
                    hasSimScenery = true;
                    break;
                }
            }

            if (!hasSimScenery)
            {
                return new List<Airport>(airports);
            }

            var filtered = new List<Airport>(airports.Count);
            for (int i = 0; i < airports.Count; i++)
            {
                if (airports[i].IsInSimulator)
                {
                    filtered.Add(airports[i]);
                }
            }
            return filtered;
        }

        public static async Task<IReadOnlySet<string>> FindMissingAsync(IAppDbContext db, IEnumerable<string> idents)
        {
            ArgumentNullException.ThrowIfNull(db);
            if (idents == null)
            {
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            var normalized = new HashSet<string>(StringComparer.Ordinal);
            foreach (var ident in idents)
            {
                if (string.IsNullOrWhiteSpace(ident)) continue;
                string trimmed = ident.Trim();
                normalized.Add(trimmed);
                normalized.Add(trimmed.ToUpperInvariant());
            }

            if (normalized.Count == 0)
            {
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            bool hasSimScenery = await db.Airports.AsNoTracking().AnyAsync(a => a.IsInSimulator);
            if (!hasSimScenery)
            {
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            var queryList = normalized.ToList();
            var missing = await db.Airports
                .AsNoTracking()
                .Where(a => !a.IsInSimulator && queryList.Contains(a.ICAO))
                .Select(a => a.ICAO)
                .ToListAsync();

            return new HashSet<string>(missing, StringComparer.OrdinalIgnoreCase);
        }

        public static async Task<IReadOnlyList<UnavailableContract>> FindUnavailableContractsAsync(
            IAppDbContext db,
            IReadOnlyList<Mission> accepted,
            string? aircraftLocationIcao)
        {
            ArgumentNullException.ThrowIfNull(db);
            if (accepted == null || accepted.Count == 0)
            {
                return Array.Empty<UnavailableContract>();
            }

            var byMission = new List<(Mission Mission, IReadOnlyList<string> Airports)>(accepted.Count);
            var allIdents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var mission in accepted)
            {
                if (mission == null) continue;
                var airports = MissionAirports.ForAccepted(mission, aircraftLocationIcao);
                if (airports.Count == 0) continue;

                byMission.Add((mission, airports));
                foreach (var icao in airports)
                {
                    allIdents.Add(icao);
                }
            }

            if (allIdents.Count == 0)
            {
                return Array.Empty<UnavailableContract>();
            }

            var missing = await FindMissingAsync(db, allIdents);
            if (missing.Count == 0)
            {
                return Array.Empty<UnavailableContract>();
            }

            var result = new List<UnavailableContract>();
            foreach (var (mission, airports) in byMission)
            {
                var missingForMission = airports.Where(missing.Contains).ToList();
                if (missingForMission.Count > 0)
                {
                    result.Add(new UnavailableContract(mission, missingForMission));
                }
            }

            return result;
        }

        public static int CountOutsideSimulator(IEnumerable<Mission> missions, IReadOnlySet<string> missingIcaos)
        {
            if (missions == null || missingIcaos == null || missingIcaos.Count == 0)
            {
                return 0;
            }

            var missingLookup = missingIcaos is HashSet<string> hs && Equals(hs.Comparer, StringComparer.OrdinalIgnoreCase)
                ? hs
                : new HashSet<string>(missingIcaos, StringComparer.OrdinalIgnoreCase);

            int count = 0;
            foreach (var mission in missions)
            {
                if (mission == null) continue;
                var airports = MissionAirports.ForBoard(mission);
                for (int i = 0; i < airports.Count; i++)
                {
                    if (missingLookup.Contains(airports[i]))
                    {
                        count++;
                        break;
                    }
                }
            }

            return count;
        }
    }
}
