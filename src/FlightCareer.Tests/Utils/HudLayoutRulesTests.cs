using FlightCareer.Domain.Utils;
using Xunit;

namespace FlightCareer.Tests.Utils
{
    public class HudLayoutRulesTests
    {
        [Theory]
        [InlineData(HudDisplayMode.Compact, HudDisplayMode.Expanded)]
        [InlineData(HudDisplayMode.Expanded, HudDisplayMode.Compact)]
        [InlineData(HudDisplayMode.Tablet, HudDisplayMode.Expanded)]
        public void ToggleCompactExpanded_TransitionsAsExpected(HudDisplayMode current, HudDisplayMode expected)
        {
            Assert.Equal(expected, HudLayoutRules.ToggleCompactExpanded(current));
        }

        [Theory]
        [InlineData(HudDisplayMode.Compact, HudDisplayMode.Tablet)]
        [InlineData(HudDisplayMode.Expanded, HudDisplayMode.Tablet)]
        [InlineData(HudDisplayMode.Tablet, HudDisplayMode.Expanded)]
        public void ToggleTablet_TransitionsAsExpected(HudDisplayMode current, HudDisplayMode expected)
        {
            Assert.Equal(expected, HudLayoutRules.ToggleTablet(current));
        }

        [Fact]
        public void GetDimensions_ReturnsAutoHeightForCompactAndExpanded_FixedForTablet()
        {
            var compact = HudLayoutRules.GetDimensions(HudDisplayMode.Compact);
            Assert.Equal(340, compact.Width);
            Assert.Null(compact.Height);
            Assert.True(compact.AutoHeight);

            var expanded = HudLayoutRules.GetDimensions(HudDisplayMode.Expanded);
            Assert.Equal(340, expanded.Width);
            Assert.Null(expanded.Height);
            Assert.True(expanded.AutoHeight);

            var tablet = HudLayoutRules.GetDimensions(HudDisplayMode.Tablet);
            Assert.Equal(920, tablet.Width);
            Assert.Equal(560, tablet.Height);
            Assert.False(tablet.AutoHeight);
        }

        [Fact]
        public void ClampAfterResize_KeepsTabletVisibleWithinVirtualScreen()
        {
            var screen = new WindowRect(0, 0, 1920, 1080);

            var clamped = HudLayoutRules.ClampAfterResize(1880, 1050, HudDisplayMode.Tablet, screen);

            Assert.Equal(920, clamped.Width);
            Assert.Equal(560, clamped.Height);
            Assert.True(clamped.Left <= 1920 - 60);
            Assert.True(clamped.Top <= 1080 - 40);
        }
    }
}
