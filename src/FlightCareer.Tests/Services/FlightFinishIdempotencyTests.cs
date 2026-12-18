using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Application.DTOs;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Services;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Services
{
    /// <summary>B-13: a finalização do mesmo voo chamada duas vezes não pode gravar nada na 2ª vez.</summary>
    public class FlightFinishIdempotencyTests
    {
        private static readonly DateTime Start = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

        private static async Task SeedAsync(DbContextOptions<AppDbContext> options, Guid pilotId, Guid aircraftId, bool withPilot = true)
        {
            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            if (!withPilot) return;
            var type = new AircraftType { Id = Guid.NewGuid(), Model = "C152", Type = "Geral", FuelType = "Avgas" };
            db.Pilots.Add(new Pilot { Id = pilotId, Name = "Comandante Teste", Balance = 1000 });
            db.AircraftTypes.Add(type);
            db.PilotAircrafts.Add(new PilotAircraft
            {
                Id = aircraftId,
                PilotId = pilotId,
                AircraftTypeId = type.Id,
                Prefix = "PT-IDP",
                CurrentAirframeHours = 100.0,
                FuelAmount = 20.0
            });
            await db.SaveChangesAsync();
        }

        private static Task<FlightOutcome> FinishAsync(FlightService service, Guid pilotId, Guid aircraftId, DateTime start) =>
            service.ProcessFlightFinishAsync(
                pilotId: pilotId,
                aircraftId: aircraftId,
                originIcao: "SBMT",
                destinationIcao: "SBAU",
                startTime: start,
                initialFuel: 20.0,
                finalFuel: 15.0,
                distanceNM: 100.0,
                activeMissions: new List<Mission>(),
                qualityService: new FlightQualityService(),
                flightDurationMinutes: 60.0);

        private static SqliteConnection OpenConnection()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            connection.Open();
            return connection;
        }

        [Fact]
        public async Task SegundaFinalizacao_DoMesmoVoo_NaoGravaNada()
        {
            using var connection = OpenConnection();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var pilotId = Guid.NewGuid();
            var aircraftId = Guid.NewGuid();
            await SeedAsync(options, pilotId, aircraftId);

            await using var ctx = new AppDbContext(options);
            var service = new FlightService(ctx, null!, null!);

            var first = await FinishAsync(service, pilotId, aircraftId, Start);
            Assert.True(first.Success, first.Message);

            double balance, pilotHours, airframe; int flights;
            await using (var db = new AppDbContext(options))
            {
                var pilot = await db.Pilots.SingleAsync(p => p.Id == pilotId);
                balance = pilot.Balance; pilotHours = pilot.TotalHours;
                airframe = (await db.PilotAircrafts.SingleAsync(a => a.Id == aircraftId)).CurrentAirframeHours;
                flights = await db.Flights.CountAsync();
            }
            Assert.Equal(1, flights);

            var second = await FinishAsync(service, pilotId, aircraftId, Start);
            Assert.False(second.Success);

            await using (var db = new AppDbContext(options))
            {
                var pilot = await db.Pilots.SingleAsync(p => p.Id == pilotId);
                Assert.Equal(balance, pilot.Balance);
                Assert.Equal(pilotHours, pilot.TotalHours);
                Assert.Equal(airframe, (await db.PilotAircrafts.SingleAsync(a => a.Id == aircraftId)).CurrentAirframeHours);
                Assert.Equal(1, await db.Flights.CountAsync());
            }

            // Outro voo (outro início) do mesmo avião continua sendo processado.
            var next = await FinishAsync(service, pilotId, aircraftId, Start.AddHours(3));
            Assert.True(next.Success, next.Message);
            await using (var db = new AppDbContext(options))
            {
                Assert.Equal(2, await db.Flights.CountAsync());
            }
        }

        [Fact]
        public async Task FalhaAntesDeGravar_PermiteNovaFinalizacao()
        {
            using var connection = OpenConnection();
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            var pilotId = Guid.NewGuid();
            var aircraftId = Guid.NewGuid();
            await SeedAsync(options, pilotId, aircraftId, withPilot: false);

            await using var ctx = new AppDbContext(options);
            var service = new FlightService(ctx, null!, null!);

            var failed = await FinishAsync(service, pilotId, aircraftId, Start);
            Assert.False(failed.Success);
            Assert.Contains("Piloto não encontrado", failed.Message);

            await SeedAsync(options, pilotId, aircraftId);
            var retry = await FinishAsync(service, pilotId, aircraftId, Start);
            Assert.True(retry.Success, retry.Message);
            await using var db = new AppDbContext(options);
            Assert.Equal(1, await db.Flights.CountAsync());
        }
    }
}
