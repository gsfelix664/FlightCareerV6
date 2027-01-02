using FlightCareer.Domain.Utils;
using Xunit;

namespace FlightCareer.Tests.Utils
{
    public class HudMessageRulesTests
    {
        [Theory]
        [InlineData(false, false, false)]
        [InlineData(false, true, false)]
        [InlineData(true, false, false)]
        [InlineData(true, true, true)]
        public void HostsMessages_ReturnsTrueOnlyWhenVisibleAndTopmost(bool visible, bool topmost, bool expected)
        {
            Assert.Equal(expected, HudMessageRules.HostsMessages(visible, topmost));
        }

        [Fact]
        public void DecideCard_FlightStart_RespectsHosting()
        {
            Assert.Equal(
                ObjectiveCardAction.None,
                HudMessageRules.DecideCard(wasMonitoring: false, isMonitoring: true, wasHosting: true, isHosting: true));
            Assert.Equal(
                ObjectiveCardAction.Show,
                HudMessageRules.DecideCard(wasMonitoring: false, isMonitoring: true, wasHosting: false, isHosting: false));
        }

        [Fact]
        public void DecideCard_FlightEnd_AlwaysHides()
        {
            Assert.Equal(
                ObjectiveCardAction.Hide,
                HudMessageRules.DecideCard(wasMonitoring: true, isMonitoring: false, wasHosting: true, isHosting: true));
            Assert.Equal(
                ObjectiveCardAction.Hide,
                HudMessageRules.DecideCard(wasMonitoring: true, isMonitoring: false, wasHosting: false, isHosting: false));
        }

        [Fact]
        public void DecideCard_DuringFlight_ReactsToHostingTransitions()
        {
            Assert.Equal(
                ObjectiveCardAction.Hide,
                HudMessageRules.DecideCard(wasMonitoring: true, isMonitoring: true, wasHosting: false, isHosting: true));
            Assert.Equal(
                ObjectiveCardAction.Show,
                HudMessageRules.DecideCard(wasMonitoring: true, isMonitoring: true, wasHosting: true, isHosting: false));
            Assert.Equal(
                ObjectiveCardAction.None,
                HudMessageRules.DecideCard(wasMonitoring: true, isMonitoring: true, wasHosting: true, isHosting: true));
            Assert.Equal(
                ObjectiveCardAction.None,
                HudMessageRules.DecideCard(wasMonitoring: true, isMonitoring: true, wasHosting: false, isHosting: false));
        }

        [Fact]
        public void DecideCard_NotMonitoring_IgnoresHostingChanges()
        {
            Assert.Equal(
                ObjectiveCardAction.None,
                HudMessageRules.DecideCard(wasMonitoring: false, isMonitoring: false, wasHosting: false, isHosting: true));
            Assert.Equal(
                ObjectiveCardAction.None,
                HudMessageRules.DecideCard(wasMonitoring: false, isMonitoring: false, wasHosting: true, isHosting: false));
        }

        [Theory]
        [InlineData(0.4, true, 0.9)]
        [InlineData(1.0, true, 1.0)]
        [InlineData(0.4, false, 0.4)]
        public void EffectiveOpacity_EnforcesMinimumOnlyWithAlerts(double chosen, bool hasAlerts, double expected)
        {
            Assert.Equal(expected, HudMessageRules.EffectiveOpacity(chosen, hasAlerts), precision: 6);
        }
    }
}
