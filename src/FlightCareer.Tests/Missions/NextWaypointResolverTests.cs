using System;
using System.Collections.Generic;
using System.Text.Json;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class NextWaypointResolverTests
    {
        private const string Reporte = "Ponto de Reporte VFR";

        private static GeoPoint? Lookup(string icao) => icao.ToUpperInvariant() switch
        {
            "SDZH" => new GeoPoint(-22.90, -45.45),
            "SBSJ" => new GeoPoint(-23.23, -45.87),
            _ => null
        };

        private static Mission Triangulo() => new()
        {
            OriginICAO = "SDZH",
            DestinationICAO = "SDZH",
            OverflyWaypoints = OverflyWaypointCodec.FormatCoordinatePoint(Reporte, -22.80, -45.90),
            ContractData = JsonSerializer.Serialize(new MultiStopContractData
            {
                Stops = new List<StopPoint>
                {
                    new() { Icao = "SDFT", Lat = -22.43, Lon = -46.80 },
                    new() { Icao = "SBPC", Lat = -21.84, Lon = -46.57 }
                }
            })
        };

        private static MissionTrackerResults Results(int completedStops, params string[] visited)
        {
            var tracker = new MultiStopTracker();
            tracker.Configure(JsonSerializer.Deserialize<MultiStopContractData>(Triangulo().ContractData!));
            tracker.RestoreProgress(completedStops, null);
            return new MissionTrackerResults(
                VisitedWaypoints: new HashSet<string>(visited, StringComparer.OrdinalIgnoreCase),
                MultiStop: tracker);
        }

        [Fact]
        public void Resolve_SemProgresso_ApontaParaOPontoDeReporte()
        {
            var next = NextWaypointResolver.Resolve(new[] { Triangulo() }, null, Lookup);
            Assert.Equal(Reporte, next!.Ident);
        }

        [Fact]
        public void Resolve_ReportePassado_ApontaParaPrimeiraEscala()
        {
            var next = NextWaypointResolver.Resolve(new[] { Triangulo() }, Results(0, Reporte), Lookup);
            Assert.Equal("SDFT", next!.Ident);
        }

        [Fact]
        public void Resolve_PrimeiraEscalaValidada_ApontaParaSegundaMesmoSemReporte()
        {
            var next = NextWaypointResolver.Resolve(new[] { Triangulo() }, Results(1), Lookup);
            Assert.Equal("SBPC", next!.Ident);
        }

        [Fact]
        public void Resolve_TodasAsEscalas_ApontaParaODestinoFinal()
        {
            var next = NextWaypointResolver.Resolve(new[] { Triangulo() }, Results(2, Reporte), Lookup);
            Assert.Equal("SDZH", next!.Ident);
            Assert.Equal(-22.90, next.Lat, 2);
        }

        [Fact]
        public void Resolve_VooDiretoSemContrato_ApontaParaODestino()
        {
            var mission = new Mission { OriginICAO = "SDZH", DestinationICAO = "SBSJ" };
            var next = NextWaypointResolver.Resolve(new[] { mission }, null, Lookup);
            Assert.Equal("SBSJ", next!.Ident);
        }

        [Fact]
        public void Resolve_SemMissoes_Nulo()
        {
            Assert.Null(NextWaypointResolver.Resolve(Array.Empty<Mission>(), null, Lookup));
        }
    }
}
