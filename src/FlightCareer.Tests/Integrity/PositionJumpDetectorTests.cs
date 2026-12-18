using FlightCareer.Domain.Integrity;
using Xunit;

namespace FlightCareer.Tests.Integrity
{
    public class PositionJumpDetectorTests
    {
        private const double DegreesPerMeterAtEquator = 1.0 / 111120.0;

        [Fact]
        public void Update_CruiseAt120Kt_NeverDetects()
        {
            var detector = new PositionJumpDetector();
            double lat = -23.0;
            const double lon = -46.0;

            for (int i = 0; i < 60; i++)
            {
                var verdict = detector.Update(lat, lon, 120.0, 1.0, 1.0, slewActive: false);
                Assert.False(verdict.Detected);
                lat += 61.7 * DegreesPerMeterAtEquator;
            }
        }

        [Fact]
        public void Update_Jump50NmIn1s_Detects()
        {
            var detector = new PositionJumpDetector();
            const double lat = -23.0;
            const double lon = -46.0;

            var first = detector.Update(lat, lon, 120.0, 1.0, 1.0, slewActive: false);
            Assert.False(first.Detected);

            var jump = detector.Update(lat + 50.0 / 60.0, lon, 120.0, 1.0, 1.0, slewActive: false);
            Assert.True(jump.Detected);
            Assert.InRange(jump.DistanceMeters, 92400.0, 92800.0);
        }

        [Fact]
        public void Update_SimRate4x_NoDetection()
        {
            var detector = new PositionJumpDetector();
            double lat = -23.0;
            const double lon = -46.0;

            for (int i = 0; i < 10; i++)
            {
                var verdict = detector.Update(lat, lon, 120.0, 1.0, 4.0, slewActive: false);
                Assert.False(verdict.Detected);
                lat += 247.0 * DegreesPerMeterAtEquator;
            }
        }

        [Fact]
        public void Update_LongGap30s_NoDetection()
        {
            var detector = new PositionJumpDetector();
            const double lat = -23.0;
            const double lon = -46.0;

            detector.Update(lat, lon, 150.0, 1.0, 1.0, slewActive: false);
            var verdict = detector.Update(lat + 2315.0 * DegreesPerMeterAtEquator, lon, 150.0, 30.0, 1.0, slewActive: false);

            Assert.False(verdict.Detected);
        }

        [Fact]
        public void Update_SlewDuringMove_NoDetection()
        {
            var detector = new PositionJumpDetector();
            const double lat = -23.0;
            const double lon = -46.0;

            detector.Update(lat, lon, 0.0, 1.0, 1.0, slewActive: false);
            var duringSlew = detector.Update(lat + 5.0 / 60.0, lon, 0.0, 1.0, 1.0, slewActive: true);
            var afterSlew = detector.Update(lat + 5.01 / 60.0, lon, 120.0, 1.0, 1.0, slewActive: false);
            var nextNormal = detector.Update(lat + 5.01 / 60.0 + 60.0 * DegreesPerMeterAtEquator, lon, 120.0, 1.0, 1.0, slewActive: false);

            Assert.False(duringSlew.Detected);
            Assert.False(afterSlew.Detected);
            Assert.False(nextNormal.Detected);
        }

        [Fact]
        public void Update_LoadingScreenPacket_Ignored()
        {
            var detector = new PositionJumpDetector();
            const double lat = -23.0;
            const double lon = -46.0;

            detector.Update(lat, lon, 120.0, 1.0, 1.0, slewActive: false);

            var loading1 = detector.Update(0.0, 90.0, 0.0, 1.0, 1.0, slewActive: false);
            var back1 = detector.Update(lat + 60.0 * DegreesPerMeterAtEquator, lon, 120.0, 1.0, 1.0, slewActive: false);
            var loading2 = detector.Update(0.0, 0.0, 0.0, 1.0, 1.0, slewActive: false);
            var back2 = detector.Update(lat + 120.0 * DegreesPerMeterAtEquator, lon, 120.0, 1.0, 1.0, slewActive: false);

            Assert.False(loading1.Detected);
            Assert.False(back1.Detected);
            Assert.False(loading2.Detected);
            Assert.False(back2.Detected);
        }

        [Fact]
        public void Update_AfterDetection_ReanchorsToNewPosition()
        {
            var detector = new PositionJumpDetector();
            const double lat = -23.0;
            const double lon = -46.0;

            detector.Update(lat, lon, 120.0, 1.0, 1.0, slewActive: false);
            double jumpedLat = lat + 50.0 / 60.0;
            var jump = detector.Update(jumpedLat, lon, 120.0, 1.0, 1.0, slewActive: false);
            var next = detector.Update(jumpedLat + 60.0 * DegreesPerMeterAtEquator, lon, 120.0, 1.0, 1.0, slewActive: false);

            Assert.True(jump.Detected);
            Assert.False(next.Detected);
        }

        [Fact]
        public void Update_GroundJitter_SmallJumpAtZeroSpeed_NoDetection()
        {
            var detector = new PositionJumpDetector();
            const double lat = -23.0;
            const double lon = -46.0;

            detector.Update(lat, lon, 0.0, 1.0, 1.0, slewActive: false);

            double smallLat = lat + 500.0 * DegreesPerMeterAtEquator;
            var small = detector.Update(smallLat, lon, 0.0, 1.0, 1.0, slewActive: false);
            var big = detector.Update(smallLat + 2000.0 * DegreesPerMeterAtEquator, lon, 0.0, 1.0, 1.0, slewActive: false);

            Assert.False(small.Detected);
            Assert.True(big.Detected);
            Assert.InRange(big.AllowedMeters, 1030.0, 1032.0);
        }

        [Fact]
        public void Reset_ForgetsReference()
        {
            var detector = new PositionJumpDetector();
            const double lat = -23.0;
            const double lon = -46.0;

            detector.Update(lat, lon, 120.0, 1.0, 1.0, slewActive: false);
            detector.Reset();
            var afterReset = detector.Update(lat + 50.0 / 60.0, lon, 120.0, 1.0, 1.0, slewActive: false);

            Assert.False(afterReset.Detected);
        }
    }
}
