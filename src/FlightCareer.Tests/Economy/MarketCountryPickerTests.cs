using System;
using System.Collections.Generic;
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
    public class MarketCountryPickerTests
    {
        private const int SampleSize = 20_000;
        private const double Tolerance = 0.015;

        [Fact]
        public void BaseBrasil_40_40_20()
        {
            var registrations = AircraftRegistrations.Default;
            var available = registrations.Countries.Select(c => c.Country).ToList();
            var shares = MarketStockRules.Default.CountryShares;
            var rng = new SystemRandomSource(20261223);

            int home = 0, continent = 0, world = 0;
            for (int i = 0; i < SampleSize; i++)
            {
                var picked = MarketCountryPicker.Pick(available, "BR", registrations, shares, rng);
                Assert.NotNull(picked);
                if (picked!.Country == "BR") home++;
                else if (MarketCountryPicker.Default.ContinentOf(picked.Country) == "SA") continent++;
                else world++;
            }

            Assert.InRange(home / (double)SampleSize, 0.40 - Tolerance, 0.40 + Tolerance);
            Assert.InRange(continent / (double)SampleSize, 0.40 - Tolerance, 0.40 + Tolerance);
            Assert.InRange(world / (double)SampleSize, 0.20 - Tolerance, 0.20 + Tolerance);
        }

        [Fact]
        public void BaseFranca_40_40_20()
        {
            var registrations = AircraftRegistrations.Default;
            var available = registrations.Countries.Select(c => c.Country).ToList();
            var shares = MarketStockRules.Default.CountryShares;
            var rng = new SystemRandomSource(20261224);

            int home = 0, continent = 0, world = 0;
            for (int i = 0; i < SampleSize; i++)
            {
                var picked = MarketCountryPicker.Pick(available, "FR", registrations, shares, rng);
                Assert.NotNull(picked);
                if (picked!.Country == "FR") home++;
                else if (MarketCountryPicker.Default.ContinentOf(picked.Country) == "EU") continent++;
                else world++;
            }

            Assert.InRange(home / (double)SampleSize, 0.40 - Tolerance, 0.40 + Tolerance);
            Assert.InRange(continent / (double)SampleSize, 0.40 - Tolerance, 0.40 + Tolerance);
            Assert.InRange(world / (double)SampleSize, 0.20 - Tolerance, 0.20 + Tolerance);
        }

        [Fact]
        public void BaseForaDaLista_ContinenteEMundo()
        {
            var registrations = AircraftRegistrations.Default;
            var available = registrations.Countries.Select(c => c.Country).Append("CU").ToList();
            var shares = MarketStockRules.Default.CountryShares;
            var rng = new SystemRandomSource(20261225);

            int cuba = 0, northAmerica = 0, world = 0;
            for (int i = 0; i < SampleSize; i++)
            {
                var picked = MarketCountryPicker.Pick(available, "CU", registrations, shares, rng);
                Assert.NotNull(picked);
                if (picked!.Country == "CU") cuba++;
                else if (MarketCountryPicker.Default.ContinentOf(picked.Country) == "NA") northAmerica++;
                else world++;
            }

            Assert.Equal(0, cuba);
            Assert.InRange(northAmerica / (double)SampleSize, (2.0 / 3.0) - Tolerance, (2.0 / 3.0) + Tolerance);
            Assert.InRange(world / (double)SampleSize, (1.0 / 3.0) - Tolerance, (1.0 / 3.0) + Tolerance);
        }

        [Fact]
        public void SemPistaNoPais_Redistribui()
        {
            var registrations = AircraftRegistrations.Default;
            var available = registrations.Countries.Select(c => c.Country).Where(c => c != "BR").ToList();
            var shares = MarketStockRules.Default.CountryShares;
            var rng = new SystemRandomSource(20261226);

            int brazil = 0, southAmerica = 0, world = 0;
            for (int i = 0; i < SampleSize; i++)
            {
                var picked = MarketCountryPicker.Pick(available, "BR", registrations, shares, rng);
                Assert.NotNull(picked);
                if (picked!.Country == "BR") brazil++;
                else if (MarketCountryPicker.Default.ContinentOf(picked.Country) == "SA") southAmerica++;
                else world++;
            }

            Assert.Equal(0, brazil);
            Assert.InRange(southAmerica / (double)SampleSize, (2.0 / 3.0) - Tolerance, (2.0 / 3.0) + Tolerance);
            Assert.InRange(world / (double)SampleSize, (1.0 / 3.0) - Tolerance, (1.0 / 3.0) + Tolerance);
        }

        [Fact]
        public void SoCasaDisponivel_SempreCasa()
        {
            var registrations = AircraftRegistrations.Default;
            var shares = MarketStockRules.Default.CountryShares;
            var rng = new SystemRandomSource(99);

            for (int i = 0; i < 100; i++)
            {
                var picked = MarketCountryPicker.Pick(new[] { "BR" }, "BR", registrations, shares, rng);
                Assert.NotNull(picked);
                Assert.Equal("BR", picked!.Country);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void SemBase_IgualAoSorteioAtual(string? baseCountry)
        {
            var registrations = AircraftRegistrations.Default;
            var available = registrations.Countries.Select(c => c.Country).ToList();
            var shares = MarketStockRules.Default.CountryShares;
            var rngExpected = new SystemRandomSource(12345);
            var rngActual = new SystemRandomSource(12345);

            for (int i = 0; i < 500; i++)
            {
                var expected = registrations.Pick(available, rngExpected);
                var actual = MarketCountryPicker.Pick(available, baseCountry, registrations, shares, rngActual);
                Assert.Equal(expected?.Country, actual?.Country);
            }
        }

        [Fact]
        public void DentroDoGrupo_ValemOsPesos()
        {
            var registrations = AircraftRegistrations.Default;
            var available = registrations.Countries.Select(c => c.Country).ToList();
            var shares = MarketStockRules.Default.CountryShares;
            var rng = new SystemRandomSource(20261227);

            int ar = 0, bo = 0;
            for (int i = 0; i < 50_000; i++)
            {
                var picked = MarketCountryPicker.Pick(available, "BR", registrations, shares, rng);
                Assert.NotNull(picked);
                if (picked!.Country == "AR") ar++;
                else if (picked.Country == "BO") bo++;
            }

            Assert.True(bo > 0);
            double ratio = ar / (double)bo;
            Assert.InRange(ratio, 2.5, 3.5);
        }

        [Fact]
        public void Tabela_Cobre57Paises()
        {
            var countries = AircraftRegistrations.Default.Countries;
            Assert.Equal(57, countries.Count);

            var missing = countries
                .Where(c => string.IsNullOrWhiteSpace(MarketCountryPicker.Default.ContinentOf(c.Country)))
                .Select(c => c.Country)
                .ToList();

            Assert.Empty(missing);
        }

        [Fact]
        public void ContinenteDesconhecido_SoMundo()
        {
            var registrations = AircraftRegistrations.Default;
            var available = registrations.Countries.Select(c => c.Country).ToList();
            var shares = MarketStockRules.Default.CountryShares;
            var rng = new SystemRandomSource(555);

            Assert.Null(MarketCountryPicker.Default.ContinentOf("XX"));
            for (int i = 0; i < 200; i++)
            {
                var picked = MarketCountryPicker.Pick(available, "XX", registrations, shares, rng);
                Assert.NotNull(picked);
                Assert.Contains(picked!.Country, available);
            }
        }

        [Fact]
        public void GruposRestantesComParteZero_CaiNoSorteioAtual()
        {
            var registrations = AircraftRegistrations.Default;
            var available = registrations.Countries.Select(c => c.Country).Where(c => c != "BR").ToList();
            var shares = new MarketCountryShares(Home: 1.0, Continent: 0.0, World: 0.0);
            var rngExpected = new SystemRandomSource(777);
            var rngActual = new SystemRandomSource(777);

            for (int i = 0; i < 200; i++)
            {
                var expected = registrations.Pick(available, rngExpected);
                var actual = MarketCountryPicker.Pick(available, "BR", registrations, shares, rngActual);
                Assert.Equal(expected?.Country, actual?.Country);
            }
        }

        [Fact]
        public void CountryShares_JsonInvalidoOuNegativoOuSomaZero_UsaFallback()
        {
            var expected = MarketStockRules.CreateFallback().CountryShares;
            Assert.Equal(expected, MarketStockRules.LoadDefault().CountryShares);

            const string negativeJson = """{ "countryShares": { "home": -0.1, "continent": 0.5, "world": 0.6 } }""";
            const string zeroSumJson = """{ "countryShares": { "home": 0.0, "continent": 0.0, "world": 0.0 } }""";
            const string missingJson = """{ "rulesVersion": 1 }""";

            Assert.Equal(expected, MarketStockRules.LoadFromJson(negativeJson).CountryShares);
            Assert.Equal(expected, MarketStockRules.LoadFromJson(zeroSumJson).CountryShares);
            Assert.Equal(expected, MarketStockRules.LoadFromJson(missingJson).CountryShares);
        }

        [Fact]
        public async Task Anuncio_UsaBaseInicialENaoPosicaoAtual()
        {
            await using var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync();
            await using var db = CreateContext(conn);
            await db.Database.EnsureCreatedAsync();

            var type = CreateAircraftType("Cessna C152", 1500);
            var br = CreateAirport("ZZBR", "São Paulo", 5000, "BR");
            var us = CreateAirport("ZZUS", "Miami", 5000, "US");
            var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Piloto BR", InitialBaseICAO = "ZZBR", CurrentAirportICAO = "ZZUS" };
            var listing = new MarketListing { Id = Guid.NewGuid(), AircraftTypeId = type.Id, Prefix = "OLD-01" };
            db.AddRange(type, br, us, pilot, listing);
            await db.SaveChangesAsync();

            var service = new MarketSimulationService(db, random: new FixedRandomSource(0.0));
            var locations = await service.GetListingLocationsAsync(new[] { listing }, pilot.Name);

            Assert.Equal("ZZBR", locations[listing.Id].Icao);
            db.ChangeTracker.Clear();
            var saved = await db.MarketListings.SingleAsync(l => l.Id == listing.Id);
            Assert.Equal("ZZBR", saved.LocationICAO);
            Assert.True(AircraftRegistrations.Default.For("BR")!.Matches(saved.Prefix), saved.Prefix);
        }

        [Fact]
        public async Task Cap4_SoNoBrasil()
        {
            await using var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync();
            await using var db = CreateContext(conn);
            await db.Database.EnsureCreatedAsync();

            var type = CreateAircraftType("CAP-4", 1200);
            var fr = CreateAirport("ZZFR", "Paris", 5000, "FR");
            var br = CreateAirport("ZZBR", "São Paulo", 5000, "BR");
            var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Piloto FR", InitialBaseICAO = "ZZFR", CurrentAirportICAO = "ZZFR" };
            var listing = new MarketListing { Id = Guid.NewGuid(), AircraftTypeId = type.Id, Prefix = "OLD-02" };
            db.AddRange(type, fr, br, pilot, listing);
            await db.SaveChangesAsync();

            var service = new MarketSimulationService(db, random: new FixedRandomSource(0.0));
            var locations = await service.GetListingLocationsAsync(new[] { listing }, pilot.Name);

            Assert.Equal("ZZBR", locations[listing.Id].Icao);
            db.ChangeTracker.Clear();
            var saved = await db.MarketListings.SingleAsync(l => l.Id == listing.Id);
            Assert.Equal("ZZBR", saved.LocationICAO);
            Assert.True(AircraftRegistrations.Default.For("BR")!.Matches(saved.Prefix), saved.Prefix);
        }

        [Fact]
        public async Task OutroPiloto_NaoMudaAnuncioJaLocalizado()
        {
            await using var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync();
            await using var db = CreateContext(conn);
            await db.Database.EnsureCreatedAsync();

            var type = CreateAircraftType("Cessna C152", 1500);
            var br = CreateAirport("ZZBR", "São Paulo", 5000, "BR");
            var fr = CreateAirport("ZZFR", "Paris", 5000, "FR");
            var pilotBr = new Pilot { Id = Guid.NewGuid(), Name = "Piloto BR", InitialBaseICAO = "ZZBR", CurrentAirportICAO = "ZZBR" };
            var pilotFr = new Pilot { Id = Guid.NewGuid(), Name = "Piloto FR", InitialBaseICAO = "ZZFR", CurrentAirportICAO = "ZZFR" };
            var listing = new MarketListing { Id = Guid.NewGuid(), AircraftTypeId = type.Id, Prefix = "OLD-03" };
            db.AddRange(type, br, fr, pilotBr, pilotFr, listing);
            await db.SaveChangesAsync();

            var service = new MarketSimulationService(db, random: new FixedRandomSource(0.0));
            await service.GetListingLocationsAsync(new[] { listing }, pilotBr.Name);

            db.ChangeTracker.Clear();
            var afterFirst = await db.MarketListings.Include(l => l.AircraftType).SingleAsync(l => l.Id == listing.Id);
            Assert.Equal("ZZBR", afterFirst.LocationICAO);
            string assignedPrefix = afterFirst.Prefix;

            var locationsSecond = await service.GetListingLocationsAsync(new[] { afterFirst }, pilotFr.Name);
            Assert.Equal("ZZBR", locationsSecond[afterFirst.Id].Icao);

            db.ChangeTracker.Clear();
            var afterSecond = await db.MarketListings.SingleAsync(l => l.Id == listing.Id);
            Assert.Equal("ZZBR", afterSecond.LocationICAO);
            Assert.Equal(assignedPrefix, afterSecond.Prefix);
        }

        [Fact]
        public async Task AnuncioDoPiloto_NaoMuda()
        {
            await using var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync();
            await using var db = CreateContext(conn);
            await db.Database.EnsureCreatedAsync();

            var type = CreateAircraftType("Cessna C152", 1500);
            var br = CreateAirport("ZZBR", "São Paulo", 5000, "BR");
            var fr = CreateAirport("ZZFR", "Paris", 5000, "FR");
            var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Piloto BR", InitialBaseICAO = "ZZBR", CurrentAirportICAO = "ZZBR" };
            var own = new PilotAircraft
            {
                Id = Guid.NewGuid(),
                PilotId = pilot.Id,
                AircraftTypeId = type.Id,
                Prefix = "F-GABC",
                CurrentLocationICAO = "ZZFR"
            };
            var listing = new MarketListing
            {
                Id = Guid.NewGuid(),
                AircraftTypeId = type.Id,
                Prefix = "F-GABC",
                LocationICAO = null,
                IsPlayerOwned = true,
                PlayerAircraftId = own.Id,
                PilotId = pilot.Id
            };
            db.AddRange(type, br, fr, pilot, own, listing);
            await db.SaveChangesAsync();

            var service = new MarketSimulationService(db, random: new FixedRandomSource(0.0));
            var locations = await service.GetListingLocationsAsync(new[] { listing }, pilot.Name);

            Assert.Equal("ZZFR", locations[listing.Id].Icao);
            db.ChangeTracker.Clear();
            var saved = await db.MarketListings.SingleAsync(l => l.Id == listing.Id);
            Assert.Null(saved.LocationICAO);
            Assert.Equal("F-GABC", saved.Prefix);
        }

        private static AppDbContext CreateContext(SqliteConnection conn) =>
            new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);

        private static AircraftType CreateAircraftType(string model, int minRunway) => new()
        {
            Id = Guid.NewGuid(),
            Model = model,
            Type = "Geral",
            FuelType = "Avgas",
            MinRunwayLength = minRunway,
            PurchasePrice = 60_000
        };

        private static Airport CreateAirport(string icao, string city, int runwayFt, string country) => new()
        {
            Id = Guid.NewGuid(),
            ICAO = icao,
            Name = city,
            City = city,
            Country = country,
            Tier = 2,
            IsInSimulator = true,
            IsMilitary = false,
            LongestRunwayFt = runwayFt,
            CsvType = "medium_airport"
        };

        private sealed class FixedRandomSource : IRandomSource
        {
            private readonly double _value;
            public FixedRandomSource(double value) => _value = value;
            public double NextDouble() => _value;
        }
    }
}
