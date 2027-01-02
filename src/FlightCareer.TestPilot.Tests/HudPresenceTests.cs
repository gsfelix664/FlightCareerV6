using FlightCareer.UI.Services;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    public sealed class HudPresenceTests
    {
        [Fact]
        public void Changed_FiresOnlyWhenHostingStateChanges()
        {
            var presence = new HudPresence();
            int changes = 0;
            presence.Changed += () => changes++;

            Assert.False(presence.IsHosting);

            // Continua não hospedando (não deve disparar)
            presence.Update(visible: false, topmost: false);
            presence.Update(visible: false, topmost: true);
            presence.Update(visible: true, topmost: false);
            Assert.Equal(0, changes);
            Assert.False(presence.IsHosting);

            // Passa a hospedar
            presence.Update(visible: true, topmost: true);
            Assert.Equal(1, changes);
            Assert.True(presence.IsHosting);

            // Repetição idêntica (não deve disparar)
            presence.Update(visible: true, topmost: true);
            Assert.Equal(1, changes);

            // Desafixou: deixa de hospedar
            presence.Update(visible: true, topmost: false);
            Assert.Equal(2, changes);
            Assert.False(presence.IsHosting);

            // Reafixou e depois fechou
            presence.Update(visible: true, topmost: true);
            Assert.Equal(3, changes);
            Assert.True(presence.IsHosting);

            presence.Update(visible: false, topmost: true);
            Assert.Equal(4, changes);
            Assert.False(presence.IsHosting);
        }
    }
}
