using System;
using System.IO;
using System.Linq;
using FlightCareer.Domain.Utils;
using FlightCareer.UI.Services;
using Xunit;

namespace FlightCareer.TestPilot.Tests
{
    public sealed class TelemetryLoggerDurationTests
    {
        [Fact]
        public void B34_DuracaoDoResumo_UsaTempoSimulado()
        {
            string origin = "T" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            var clock = new VirtualClock(new DateTime(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc));
            var logger = new FlightTelemetryLogger(clock);

            logger.AddSimulatedTime(600); // antes de abrir o blackbox não conta
            logger.StartFlightLog(origin, "SDLU", null);
            clock.Advance(TimeSpan.FromMinutes(12.8));
            logger.AddSimulatedTime(77 * 60);
            logger.StopFlightLog("VOO_CONCLUIDO", 150);

            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "flights");
            string file = Directory.GetFiles(dir, $"*_{origin}_*.csv").Single();
            try
            {
                var lines = File.ReadAllLines(file);
                Assert.Contains("# Duração Total: 77.0 min", lines);
                Assert.Contains("# Tempo Real: 12.8 min", lines);
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
