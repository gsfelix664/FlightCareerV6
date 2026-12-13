using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FlightCareer.Domain.Utils;
using FlightCareer.Domain.Weather;
using Xunit;

namespace FlightCareer.Tests.Weather
{
    public class NearestStationSearchTests
    {
        private const double EarthRadiusNm = 3440.1;

        [Fact]
        public void FindNearest_EscolheAMaisProxima()
        {
            var airport = new GeoPoint("SDCO", -23.483, -47.486); // Sorocaba
            var stations = new[]
            {
                new GeoPoint("SBKP", -23.007, -47.134), // Campinas (~34.6 NM)
                new GeoPoint("SBSP", -23.627, -46.655), // Congonhas (~46.7 NM)
                new GeoPoint("SBRJ", -22.910, -43.163), // Santos Dumont (~241 NM)
            };

            var expectedDistance = LocationUtils.CalculateDistance(airport.Latitude, airport.Longitude, -23.007, -47.134);
            var result = NearestStationSearch.FindNearest(airport, stations, NearestStationSearch.MaxDistanceNm);

            Assert.NotNull(result);
            Assert.Equal("SBKP", result.Value.Station.Icao);
            Assert.InRange(result.Value.DistanceNm, expectedDistance - 1.0, expectedDistance + 1.0);
        }

        [Fact]
        public void FindNearest_AlemDoLimite_RetornaNull()
        {
            var airport = new GeoPoint("ORIG", 0.0, 0.0);
            // 1 grau no Equador = ~60.04 NM; 4.17 graus = ~250 NM; 3.16 graus = ~190 NM
            var farStation = new GeoPoint("FAR1", 0.0, 4.17);
            var withinLimitStation = new GeoPoint("IN19", 0.0, 3.16);

            var outOfRange = NearestStationSearch.FindNearest(airport, new[] { farStation }, NearestStationSearch.MaxDistanceNm);
            Assert.Null(outOfRange);

            var inRange = NearestStationSearch.FindNearest(airport, new[] { farStation, withinLimitStation }, NearestStationSearch.MaxDistanceNm);
            Assert.NotNull(inRange);
            Assert.Equal("IN19", inRange.Value.Station.Icao);
        }

        [Fact]
        public void FindNearest_CruzaAntimeridiano()
        {
            var airport = new GeoPoint("NFFN", 0.0, 179.5);
            var station = new GeoPoint("NGTA", 0.0, -179.5);

            var result = NearestStationSearch.FindNearest(airport, new[] { station }, NearestStationSearch.MaxDistanceNm);

            Assert.NotNull(result);
            Assert.Equal("NGTA", result.Value.Station.Icao);
            Assert.InRange(result.Value.DistanceNm, 59.0, 61.0);
        }

        [Fact]
        public void FindNearest_Empate_DesempataPorIcaoOrdinal()
        {
            var airport = new GeoPoint("ORIG", 0.0, 0.0);
            var stations = new[]
            {
                new GeoPoint("ZZZZ", 0.0, 0.5),
                new GeoPoint("AAAA", 0.0, -0.5),
            };

            var result = NearestStationSearch.FindNearest(airport, stations, NearestStationSearch.MaxDistanceNm);

            Assert.NotNull(result);
            Assert.Equal("AAAA", result.Value.Station.Icao);
        }

        [Fact]
        public void Cluster_SeparaRegioesDistantes()
        {
            var sp = new GeoPoint("SBSP", -23.627, -46.655);
            var rj = new GeoPoint("SBRJ", -22.910, -43.163);
            var ny = new GeoPoint("KJFK", 40.640, -73.779);

            var clustersOrder1 = NearestStationSearch.Cluster(new[] { sp, rj, ny });
            var clustersOrder2 = NearestStationSearch.Cluster(new[] { ny, rj, sp });

            Assert.Equal(2, clustersOrder1.Count);
            Assert.Contains(clustersOrder1, g => g.Count == 2 && g.Any(p => p.Icao == "SBSP") && g.Any(p => p.Icao == "SBRJ"));
            Assert.Contains(clustersOrder1, g => g.Count == 1 && g[0].Icao == "KJFK");

            foreach (var group in clustersOrder1)
            {
                double latSpan = group.Max(p => p.Latitude) - group.Min(p => p.Latitude);
                double lonSpan = group.Max(p => p.Longitude) - group.Min(p => p.Longitude);
                Assert.True(latSpan <= NearestStationSearch.MaxClusterSpanDeg);
                Assert.True(lonSpan <= NearestStationSearch.MaxClusterSpanDeg);
            }

            var flat1 = clustersOrder1.SelectMany(g => g).Select(p => p.Icao).ToList();
            Assert.Equal(3, flat1.Count);
            Assert.Equal(3, flat1.Distinct().Count());

            Assert.Equal(clustersOrder1.Count, clustersOrder2.Count);
            for (int i = 0; i < clustersOrder1.Count; i++)
                Assert.Equal(clustersOrder1[i], clustersOrder2[i]);
        }

        [Theory]
        [InlineData(0.0, 60.0)]
        [InlineData(0.0, 200.0)]
        [InlineData(-23.0, 60.0)]
        [InlineData(-23.0, 200.0)]
        [InlineData(60.0, 60.0)]
        [InlineData(60.0, 200.0)]
        [InlineData(78.0, 60.0)]
        [InlineData(78.0, 200.0)]
        public void BuildBoxes_ContemOCirculo(double lat, double radiusNm)
        {
            var center = new GeoPoint("TEST", lat, -45.0);
            var boxes = NearestStationSearch.BuildBoxes(new[] { center }, radiusNm);

            Assert.NotEmpty(boxes);
            AssertCircleContained(center, radiusNm, boxes);
        }

        [Fact]
        public void BuildBoxes_Antimeridiano_DivideEmDuas()
        {
            var center = new GeoPoint("NFNA", -17.0, 179.5);

            foreach (double radius in new[] { NearestStationSearch.NearRadiusNm, NearestStationSearch.MaxDistanceNm })
            {
                var boxes = NearestStationSearch.BuildBoxes(new[] { center }, radius);

                Assert.Equal(2, boxes.Count);
                Assert.All(boxes, b =>
                {
                    Assert.True(b.LonMin < b.LonMax);
                    Assert.InRange(b.LonMin, -180.0, 180.0);
                    Assert.InRange(b.LonMax, -180.0, 180.0);
                    Assert.InRange(b.LatMin, -90.0, 90.0);
                    Assert.InRange(b.LatMax, -90.0, 90.0);
                });

                AssertCircleContained(center, radius, boxes);
            }
        }

        [Fact]
        public void BuildBoxes_PertoDoPolo()
        {
            var center = new GeoPoint("CYLT", 89.0, -62.0);

            foreach (double radius in new[] { NearestStationSearch.NearRadiusNm, NearestStationSearch.MaxDistanceNm })
            {
                var boxes = NearestStationSearch.BuildBoxes(new[] { center }, radius);

                Assert.Single(boxes);
                Assert.Equal(-180.0, boxes[0].LonMin);
                Assert.Equal(180.0, boxes[0].LonMax);
                Assert.True(boxes[0].LatMax <= 90.0);
                Assert.True(boxes[0].LatMin >= -90.0);
                AssertCircleContained(center, radius, boxes);
            }
        }

        [Fact]
        public void ToQuery_UsaPonto()
        {
            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
                var box = new SearchBox(-24.5, -47.0, -22.0, -43.0);

                Assert.Equal("-24.5,-47,-22,-43", box.ToQuery());
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }

        private static void AssertCircleContained(GeoPoint center, double radiusNm, IReadOnlyList<SearchBox> boxes)
        {
            double testDistance = radiusNm * 0.999;
            for (int bearing = 0; bearing < 360; bearing += 10)
            {
                var (pLat, pLon) = DestinationPoint(center.Latitude, center.Longitude, bearing, testDistance);
                bool insideAny = boxes.Any(b =>
                    pLat >= b.LatMin && pLat <= b.LatMax &&
                    ((pLon >= b.LonMin && pLon <= b.LonMax) ||
                     (Math.Abs(Math.Abs(pLon) - 180.0) < 1e-9 && (b.LonMin == -180.0 || b.LonMax == 180.0))));

                Assert.True(insideAny, $"Ponto ({pLat:F4}, {pLon:F4}) no rumo {bearing}° (dist {testDistance:F2} NM) fora das caixas.");
            }
        }

        private static (double Lat, double Lon) DestinationPoint(double latDeg, double lonDeg, double bearingDeg, double distanceNm)
        {
            double lat1 = latDeg * Math.PI / 180.0;
            double lon1 = lonDeg * Math.PI / 180.0;
            double brng = bearingDeg * Math.PI / 180.0;
            double ad = distanceNm / EarthRadiusNm;

            double sinLat2 = Math.Sin(lat1) * Math.Cos(ad) + Math.Cos(lat1) * Math.Sin(ad) * Math.Cos(brng);
            sinLat2 = Math.Clamp(sinLat2, -1.0, 1.0);
            double lat2 = Math.Asin(sinLat2);

            double y = Math.Sin(brng) * Math.Sin(ad) * Math.Cos(lat1);
            double x = Math.Cos(ad) - Math.Sin(lat1) * Math.Sin(lat2);
            double lon2 = lon1 + Math.Atan2(y, x);

            double lon2Deg = ((lon2 * 180.0 / Math.PI + 540.0) % 360.0) - 180.0;
            return (lat2 * 180.0 / Math.PI, lon2Deg);
        }
    }
}
