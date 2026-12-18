using System;
using FlightCareer.Domain.Utils;
using Xunit;

namespace FlightCareer.Tests.Utils
{
    public class ClockTests
    {
        [Fact]
        public void VirtualClock_Advance_MovesUtcNowNowAndElapsed()
        {
            var start = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
            var clock = new VirtualClock(start);

            clock.Advance(TimeSpan.FromSeconds(90));

            Assert.Equal(new DateTime(2026, 12, 6, 12, 1, 30, DateTimeKind.Utc), clock.UtcNow);
            Assert.Equal(DateTimeKind.Utc, clock.UtcNow.Kind);
            Assert.Equal(TimeSpan.FromSeconds(90), clock.Elapsed);
            Assert.Equal(clock.UtcNow.ToLocalTime(), clock.Now);
        }

        [Fact]
        public void VirtualClock_AdvanceTo_Earlier_DoesNotGoBack()
        {
            var start = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
            var clock = new VirtualClock(start);

            clock.AdvanceTo(new DateTime(2026, 12, 6, 12, 5, 0, DateTimeKind.Utc));
            clock.AdvanceTo(new DateTime(2026, 12, 6, 12, 1, 0, DateTimeKind.Utc));

            Assert.Equal(new DateTime(2026, 12, 6, 12, 5, 0, DateTimeKind.Utc), clock.UtcNow);
            Assert.Equal(TimeSpan.FromSeconds(300), clock.Elapsed);
        }

        [Fact]
        public void VirtualClock_Advance_Negative_Throws()
        {
            var clock = new VirtualClock(new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc));

            Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(TimeSpan.FromSeconds(-1)));
        }

        [Fact]
        public void VirtualClock_LocalStart_IsConvertedToUtc()
        {
            var start = new DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Local);
            var clock = new VirtualClock(start);

            Assert.Equal(start.ToUniversalTime(), clock.UtcNow);
            Assert.Equal(DateTimeKind.Utc, clock.UtcNow.Kind);
            Assert.Equal(TimeSpan.Zero, clock.Elapsed);
        }

        [Fact]
        public void SystemClock_ElapsedIsMonotonic_AndNowIsTheMachineClock()
        {
            var clock = SystemClock.Instance;
            var e1 = clock.Elapsed;
            var e2 = clock.Elapsed;

            Assert.True(e2 >= e1);
            Assert.True(Math.Abs((clock.Now - DateTime.Now).TotalSeconds) < 1.0);
            Assert.True(Math.Abs((clock.UtcNow - DateTime.UtcNow).TotalSeconds) < 1.0);
        }
    }
}
