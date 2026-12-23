using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlightCareer.Tests.Economy
{
    /// <summary>Fabricante e localização mostrados no dossiê do Mercado.</summary>
    public class MarketOfferDetailsTests
    {
        [Fact]
        public void Fabricante_TodoModeloDoCatalogoTemUm()
        {
            string csv = Path.Combine(AppContext.BaseDirectory, "CSV", "aircrafts.csv");
            if (!File.Exists(csv))
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "FlightCareer.Infrastructure"))) dir = dir.Parent;
                csv = Path.Combine(dir!.FullName, "FlightCareer.Infrastructure", "CSV", "aircrafts.csv");
            }

            var semFabricante = File.ReadLines(csv).Skip(1)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Select(l => l.Split(',')[0])
                .Where(m => AircraftManufacturers.Resolve(m) == AircraftManufacturers.Unknown)
                .ToList();
            Assert.Empty(semFabricante);
        }

        [Theory]
        [InlineData("Piper J-3 Cub", "Piper")]
        [InlineData("C208B", "Cessna")]
        [InlineData("A330-BelugaXL", "Airbus")]
        [InlineData("747-8i", "Boeing")]
        [InlineData("Asobo TBM 930", "Daher")]
        [InlineData("", AircraftManufacturers.Unknown)]
        public void Fabricante_PeloModelo(string model, string expected) =>
            Assert.Equal(expected, AircraftManufacturers.Resolve(model));

        [Theory]
        [InlineData("BR-SP", "SP")]
        [InlineData("US-FL", "FL")]
        [InlineData("GB-ENG", null)]
        [InlineData("PT-11", null)]
        [InlineData("", null)]
        public void Estado_PeloIsoRegion(string iso, string? expected) =>
            Assert.Equal(expected, AirportRegionLookup.RegionCode(iso));

        [Fact]
        public async Task Localizacao_FicaFixaECabeNaPista_EAviaoDoPilotoUsaPosicaoAtual()
        {
            string dbPath = Path.Combine(Path.GetTempPath(), $"fc_mkt_loc_{Guid.NewGuid():N}.db");
            try
            {
                var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={dbPath}").Options;
                await using var db = new AppDbContext(options);
                await db.Database.EnsureCreatedAsync();

                var type = new AircraftType { Id = Guid.NewGuid(), Model = "A321", Type = "Comercial", FuelType = "Jet A-1", MinRunwayLength = 7200 };
                var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Teste Local" };
                var own = new PilotAircraft { Id = Guid.NewGuid(), PilotId = pilot.Id, AircraftTypeId = type.Id, Prefix = "PT-EUU", CurrentLocationICAO = "ZZCU" };
                db.AddRange(type, pilot, own,
                    Airport("ZZLO", "Cidade Longa", 9000), Airport("ZZCU", "Cidade Curta", 2000));
                var npc = new MarketListing { AircraftTypeId = type.Id, Prefix = "PP-NPC" };
                var mine = new MarketListing { AircraftTypeId = type.Id, Prefix = "PT-EUU", IsPlayerOwned = true, PlayerAircraftId = own.Id };
                db.AddRange(npc, mine);
                await db.SaveChangesAsync();

                var service = new MarketSimulationService(db);
                var first = await service.GetListingLocationsAsync(new List<MarketListing> { npc, mine });
                Assert.Equal("Cidade Longa, BR", first[npc.Id].Text);
                Assert.Equal("Cidade Curta, BR", first[mine.Id].Text);

                db.ChangeTracker.Clear();
                Assert.Equal("ZZLO", (await db.MarketListings.SingleAsync(l => l.Id == npc.Id)).LocationICAO);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [Fact]
        public void Matriculas_TodoPaisGeraNoProprioFormato()
        {
            var registrations = AircraftRegistrations.Default;
            Assert.True(registrations.Countries.Count > 50);
            var random = new SystemRandomSource();
            foreach (var country in registrations.Countries)
            {
                Assert.NotEmpty(country.Patterns);
                for (int i = 0; i < 20; i++) Assert.True(country.Matches(country.Generate(random)), country.Country);
            }
            Assert.True(registrations.For("BR")!.Matches("PS-CIB"));
            Assert.False(registrations.For("US")!.Matches("PS-CIB"));
        }

        [Fact]
        public async Task Compra_AviaoFicaOndeFoiVendido_ETrocaDeMatriculaSoValeEmOutroPais()
        {
            string dbPath = Path.Combine(Path.GetTempPath(), $"fc_mkt_buy_{Guid.NewGuid():N}.db");
            try
            {
                var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={dbPath}").Options;
                await using var db = new AppDbContext(options);
                await db.Database.EnsureCreatedAsync();

                var type = new AircraftType { Id = Guid.NewGuid(), Model = "Cessna C152", Type = "Geral", FuelType = "Avgas", MinRunwayLength = 1340, PurchasePrice = 60_000 };
                var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Comprador", Balance = 100_000, CurrentAirportICAO = "ZZBR" };
                var br = Airport("ZZBR", "Base", 5000);
                var us = Airport("ZZUS", "Miami", 5000, "US");
                db.AddRange(type, pilot, us);
                var listing = new MarketListing { AircraftTypeId = type.Id, Prefix = "PP-OLD", AskingPrice = 50_000 };
                db.Add(listing);
                await db.SaveChangesAsync();

                var service = new MarketSimulationService(db);
                await service.GetListingLocationsAsync(await service.GetActiveListingsAsync()); // só há pista nos EUA
                db.Add(br);
                await db.SaveChangesAsync();

                var (success, _, bought) = await service.BuyMarketListingAsync(listing.Id, pilot.Name);
                Assert.True(success);
                Assert.Equal("ZZUS", bought!.CurrentLocationICAO);
                Assert.True(AircraftRegistrations.Default.For("US")!.Matches(bought.Prefix), bought.Prefix);
                Assert.Equal("ZZBR", (await db.Pilots.AsNoTracking().SingleAsync()).CurrentAirportICAO);

                var random = new SystemRandomSource();
                Assert.False((await AircraftReRegistration.ApplyAsync(db, bought.Id, random)).Success); // já é dos EUA

                bought.CurrentLocationICAO = "ZZBR";
                string foreignPrefix = bought.Prefix;
                pilot = await db.Pilots.SingleAsync(); // a compra recarrega o contexto
                pilot.Balance = 559;
                await db.SaveChangesAsync();
                Assert.False((await AircraftReRegistration.ApplyAsync(db, bought.Id, random)).Success); // sem saldo para a taxa
                Assert.Equal(foreignPrefix, bought.Prefix);
                Assert.Equal(559, pilot.Balance);

                pilot.Balance = 1_000;
                await db.SaveChangesAsync();
                Assert.True((await AircraftReRegistration.ApplyAsync(db, bought.Id, random)).Success);
                Assert.Equal(440, pilot.Balance); // 500 + 0,1 % de 60.000
                Assert.Equal(560, (await db.FinancialTransactions.AsNoTracking().SingleAsync(t => t.Category == "Certificação")).Amount);
                Assert.True(AircraftRegistrations.Default.For("BR")!.Matches(bought.Prefix), bought.Prefix);
                Assert.False((await AircraftReRegistration.ApplyAsync(db, bought.Id, random)).Success); // sem repetir o sorteio
                Assert.Equal(440, pilot.Balance);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        private static Airport Airport(string icao, string city, int runwayFt, string country = "BR") => new()
        {
            Id = Guid.NewGuid(), ICAO = icao, Name = city, City = city, Country = country, Tier = 2,
            IsInSimulator = true, LongestRunwayFt = runwayFt, CsvType = "medium_airport"
        };
    }
}
