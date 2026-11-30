using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class NearestMaintenanceShopTests
    {
        private static AirportCandidate Candidate(string icao, double latOffset) => new(
            new Airport { ICAO = icao, Country = "BR", Tier = 2, Latitude = -21.0 + latOffset, Longitude = -44.0 },
            new Runway { AirportIdent = icao, LengthFt = 5000, Surface = "Asphalt" });

        [Fact]
        public void TransladoDeManutencaoSoVaiAsTresOficinasMaisProximas()
        {
            var def = MissionCatalog.Shared.Get("translado_manutencao")!;
            var origin = new Airport { ICAO = "ORIG", Country = "BR", Tier = 4, Latitude = -21.0, Longitude = -44.0 };
            var candidates = new List<AirportCandidate>
            {
                Candidate("LONGE", 5.0),    // 300 NM
                Candidate("OFC3", 2.5),     // 150 NM
                Candidate("SEMOF", 0.5),    // 30 NM, sem oficina
                Candidate("OFC1", 1.0),     // 60 NM
                Candidate("OFC2", 2.0),     // 120 NM
            };
            IReadOnlySet<string> Tags(string icao) =>
                icao == "SEMOF" ? new HashSet<string>() : new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mro" };

            var result = MissionBoardCore.FilterCandidates(origin, def, def.Profiles[0], candidates, Tags);

            Assert.Equal(new[] { "OFC1", "OFC2", "OFC3" }, result.Select(c => c.Airport.ICAO).ToArray());
        }
    }
}
