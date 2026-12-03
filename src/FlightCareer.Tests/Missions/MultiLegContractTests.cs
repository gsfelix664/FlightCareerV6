using System;
using System.Collections.Generic;
using System.Text.Json;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Utils;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class MultiLegContractTests
    {
        private static readonly StopPoint StopSbst = new() { Icao = "SBST", Lat = -23.9250, Lon = -46.2981, ElevationFt = 10 };
        private static readonly StopPoint StopSdwl = new() { Icao = "SDWL", Lat = -23.7500, Lon = -45.4000, ElevationFt = 15 };

        [Theory]
        [InlineData("multi_stop", true)]
        [InlineData("vfr_triangle", true)]
        [InlineData("round_trip", true)]
        [InlineData("cargo", false)]
        [InlineData(null, false)]
        public void IsMultiLeg_ReconheceGeradores(string? generator, bool expected)
        {
            Assert.Equal(expected, MultiLegContract.IsMultiLeg(generator));
        }

        [Theory]
        [InlineData("cargo", true, true)]
        [InlineData("cargo", false, false)]
        [InlineData("vfr_triangle", true, false)]
        [InlineData("vfr_triangle", false, false)]
        [InlineData("multi_stop", true, false)]
        [InlineData("round_trip", true, false)]
        [InlineData(null, true, true)]
        [InlineData(null, false, false)]
        public void FollowsAircraft_AvaliaAceiteETipo(string? generator, bool isAcceptedInDb, bool expected)
        {
            Assert.Equal(expected, MultiLegContract.FollowsAircraft(generator, isAcceptedInDb));
        }

        [Fact]
        public void ResolveOriginalOrigin_UsaSnapshot()
        {
            var progress = new MissionProgress(1, Array.Empty<string>(), 20.0, OriginalOriginIcao: "SBSJ", OriginalDistanceNm: 120.0);
            string resolved = MultiLegContract.ResolveOriginalOrigin("multi_stop", "SBST", "SBGR", progress);
            Assert.Equal("SBSJ", resolved);
        }

        [Theory]
        [InlineData("vfr_triangle")]
        [InlineData("round_trip")]
        public void ResolveOriginalOrigin_TrianguloSemSnapshot_UsaDestino(string generator)
        {
            string resolved = MultiLegContract.ResolveOriginalOrigin(generator, "SBJD", "SBSJ", progress: null);
            Assert.Equal("SBSJ", resolved);
        }

        [Fact]
        public void ResolveOriginalOrigin_MultiStopSemSnapshot_UsaAtual()
        {
            string resolved = MultiLegContract.ResolveOriginalOrigin("multi_stop", "SBST", "SBGR", progress: null);
            Assert.Equal("SBST", resolved);
        }

        [Fact]
        public void RouteDistanceNm_SomaAsPernas()
        {
            const double sbsjLat = -23.2289;
            const double sbsjLon = -45.8625;

            double expected =
                LocationUtils.CalculateDistance(sbsjLat, sbsjLon, StopSbst.Lat, StopSbst.Lon) +
                LocationUtils.CalculateDistance(StopSbst.Lat, StopSbst.Lon, StopSdwl.Lat, StopSdwl.Lon) +
                LocationUtils.CalculateDistance(StopSdwl.Lat, StopSdwl.Lon, sbsjLat, sbsjLon);

            double actual = MultiLegContract.RouteDistanceNm(
                sbsjLat,
                sbsjLon,
                new[] { StopSbst, StopSdwl },
                sbsjLat,
                sbsjLon);

            Assert.InRange(Math.Abs(actual - expected), 0, 0.01);

            double directExpected = LocationUtils.CalculateDistance(sbsjLat, sbsjLon, StopSdwl.Lat, StopSdwl.Lon);
            double directActual = MultiLegContract.RouteDistanceNm(
                sbsjLat,
                sbsjLon,
                Array.Empty<StopPoint>(),
                StopSdwl.Lat,
                StopSdwl.Lon);

            Assert.InRange(Math.Abs(directActual - directExpected), 0, 0.01);
        }

        [Fact]
        public void RemainingStops_Limita()
        {
            var stops = new List<StopPoint> { StopSbst, StopSdwl };

            var afterOne = MultiLegContract.RemainingStops(stops, 1);
            Assert.Single(afterOne);
            Assert.Equal("SDWL", afterOne[0].Icao);

            Assert.Empty(MultiLegContract.RemainingStops(stops, 5));

            var clampedLow = MultiLegContract.RemainingStops(stops, -1);
            Assert.Equal(2, clampedLow.Count);
            Assert.Equal("SBST", clampedLow[0].Icao);
            Assert.Equal("SDWL", clampedLow[1].Icao);
        }

        [Fact]
        public void ApplyCancellation_ZeraEDevolve()
        {
            DateTime now = new(2026, 12, 2, 10, 0, 0);
            var mission = new Mission
            {
                Id = Guid.NewGuid(),
                IsAccepted = true,
                PilotId = Guid.NewGuid(),
                OriginICAO = "SBJD",
                DestinationICAO = "SBSJ",
                DistanceNM = 42.0,
                RewardMoney = 1500.0,
                ExperienceGain = 350,
                ProgressData = "{\"CompletedStops\":1}",
                ExpirationTime = now.AddHours(-2)
            };

            MultiLegContract.ApplyCancellation(mission, "SBSJ", 123.6, now, maxExpHours: 24);

            Assert.False(mission.IsAccepted);
            Assert.Null(mission.PilotId);
            Assert.Null(mission.ProgressData);
            Assert.Equal("SBSJ", mission.OriginICAO);
            Assert.Equal(124.0, mission.DistanceNM);
            Assert.Equal(1500.0, mission.RewardMoney);
            Assert.Equal(350, mission.ExperienceGain);
            Assert.Equal(now.AddHours(24), mission.ExpirationTime);

            // Validade maior que now + maxExpHours é preservada; distanceNm nulo mantém DistanceNM
            DateTime longerExpiration = now.AddHours(72);
            mission.ExpirationTime = longerExpiration;
            MultiLegContract.ApplyCancellation(mission, "SBSJ", null, now, maxExpHours: 24);
            Assert.Equal(longerExpiration, mission.ExpirationTime);
            Assert.Equal(124.0, mission.DistanceNM);
        }

        [Theory]
        [InlineData("multi_stop", true, 1, true)]
        [InlineData("multi_stop", false, 1, false)]
        [InlineData("multi_stop", true, 0, false)]
        [InlineData("cargo", true, 1, false)]
        public void RefuelBreaksContract_AvaliaCondicoes(
            string generator,
            bool requireNoRefuel,
            int completedStops,
            bool expected)
        {
            string contractJson = JsonSerializer.Serialize(new MultiStopContractData
            {
                Stops = new List<StopPoint> { StopSbst, StopSdwl },
                RequireNoRefuel = requireNoRefuel
            });
            string progressJson = MissionProgressCodec.Serialize(
                new MissionProgress(completedStops, Array.Empty<string>(), 20.0));

            Assert.Equal(expected, MultiLegContract.RefuelBreaksContract(generator, contractJson, progressJson));
        }
    }
}
