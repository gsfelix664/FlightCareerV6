using System.Collections.Generic;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Utils;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class AirportLandingResolverTests
    {
        private static AirportPosition OffsetEast(string icao, double baseLat, double baseLon, double nm, int longestRunwayFt)
        {
            // 1 grau de longitude em lat = -23.5 ~ 60 * cos(-23.5) NM
            double cosLat = System.Math.Cos(baseLat * System.Math.PI / 180.0);
            double dLon = nm / (60.0 * cosLat);
            return new AirportPosition(icao, baseLat, baseLon + dLon, longestRunwayFt);
        }

        [Theory]
        [InlineData(1.0, false)]
        [InlineData(1.4, false)]
        [InlineData(1.6, true)]
        public void Resolve_AerodromoPequeno_RespeitaRaioDe15Nm(double distanceNm, bool expectedOffField)
        {
            const double lat = -23.50;
            const double lon = -46.50;
            var airport = OffsetEast("SDPE", lat, lon, distanceNm, longestRunwayFt: 4000);

            var result = AirportLandingResolver.Resolve(lat, lon, new[] { airport });

            Assert.NotNull(result);
            Assert.Equal("SDPE", result!.Icao);
            Assert.Equal(expectedOffField, result.IsOffField);
            Assert.Equal(1.5, result.RadiusNm);
            Assert.InRange(LocationUtils.CalculateDistance(lat, lon, airport.Latitude, airport.Longitude), distanceNm - 0.02, distanceNm + 0.02);
        }

        [Theory]
        [InlineData(1.4, false)]
        [InlineData(1.6, true)]
        public void Resolve_SemDadosDePista_UsaRaioPequeno(double distanceNm, bool expectedOffField)
        {
            const double lat = -23.50;
            const double lon = -46.50;
            var airport = OffsetEast("SDND", lat, lon, distanceNm, longestRunwayFt: 0);

            var result = AirportLandingResolver.Resolve(lat, lon, new[] { airport });

            Assert.NotNull(result);
            Assert.Equal(expectedOffField, result!.IsOffField);
            Assert.Equal(1.5, result.RadiusNm);
        }

        [Theory]
        [InlineData(2.9, 8000, false)]
        [InlineData(3.1, 8000, true)]
        [InlineData(2.9, 12000, false)]
        [InlineData(3.1, 12000, true)]
        public void Resolve_AerodromoGrande_RespeitaRaioDe30Nm(double distanceNm, int runwayFt, bool expectedOffField)
        {
            const double lat = -23.50;
            const double lon = -46.50;
            var airport = OffsetEast("SBGR", lat, lon, distanceNm, longestRunwayFt: runwayFt);

            var result = AirportLandingResolver.Resolve(lat, lon, new[] { airport });

            Assert.NotNull(result);
            Assert.Equal("SBGR", result!.Icao);
            Assert.Equal(expectedOffField, result.IsOffField);
            Assert.Equal(3.0, result.RadiusNm);
        }

        [Fact]
        public void Resolve_MultiplosAerodromos_MaisProximoQueContemOuGrandeVizinhoVence()
        {
            const double lat = -23.50;
            const double lon = -46.50;

            // Pequeno mais próximo (1.8 NM > 1.5 NM), mas grande vizinho a 2.2 NM (<= 3.0 NM) contém o ponto
            var small = OffsetEast("SDPQ", lat, lon, 1.8, longestRunwayFt: 4500);
            var large = OffsetEast("SBGD", lat, lon, 2.2, longestRunwayFt: 9500);

            var contained = AirportLandingResolver.Resolve(lat, lon, new List<AirportPosition> { small, large });
            Assert.NotNull(contained);
            Assert.Equal("SBGD", contained!.Icao);
            Assert.False(contained.IsOffField);

            // Quando os dois contêm, o mais próximo vence
            var smallInside = OffsetEast("SDIN", lat, lon, 1.0, longestRunwayFt: 4500);
            var nearestInside = AirportLandingResolver.Resolve(lat, lon, new List<AirportPosition> { large, smallInside });
            Assert.NotNull(nearestInside);
            Assert.Equal("SDIN", nearestInside!.Icao);
            Assert.False(nearestInside.IsOffField);

            // Quando nenhum contém, o mais próximo geral vence como fora de pista
            var farLarge = OffsetEast("SBFG", lat, lon, 3.5, longestRunwayFt: 9500);
            var offField = AirportLandingResolver.Resolve(lat, lon, new List<AirportPosition> { farLarge, small });
            Assert.NotNull(offField);
            Assert.Equal("SDPQ", offField!.Icao);
            Assert.True(offField.IsOffField);
        }

        [Fact]
        public void ComponentCatalog_LoadDefault_CarregaRaiosDePouso()
        {
            var catalog = ComponentCatalog.LoadDefault();
            Assert.Equal(1.5, catalog.Landing.AirportRadiusNm);
            Assert.Equal(3.0, catalog.Landing.LargeAirportRadiusNm);
            Assert.Equal(8000, catalog.Landing.LargeAirportRunwayFt);
        }

        [Fact]
        public void ObjectiveCardBuilder_ResolveLandedIcao_RespeitaRaioPequenoEGrande()
        {
            const double lat = -23.50;
            const double lon = -46.50;
            var smallAt2Nm = OffsetEast("SDPQ", lat, lon, 2.0, longestRunwayFt: 4000);
            var largeAt25Nm = OffsetEast("SBGD", lat, lon, 2.5, longestRunwayFt: 9000);

            Assert.Null(ObjectiveCardBuilder.ResolveLandedIcao(
                isOnGround: true, hasTouchedDown: true, isFlightInvalidated: false,
                lat, lon, new[] { smallAt2Nm }));

            Assert.Equal("SBGD", ObjectiveCardBuilder.ResolveLandedIcao(
                isOnGround: true, hasTouchedDown: true, isFlightInvalidated: false,
                lat, lon, new[] { smallAt2Nm, largeAt25Nm }));
        }
    }
}
