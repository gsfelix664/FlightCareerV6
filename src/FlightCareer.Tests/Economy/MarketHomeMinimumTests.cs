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
    public class MarketHomeMinimumTests
    {
        [Fact]
        public void HomeMinimum_GrupoSemAnuncioNaBase_EscolheUm()
        {
            var candidates = new[]
            {
                new HomeMinimumCandidate(0, "treino"),
                new HomeMinimumCandidate(1, "treino"),
                new HomeMinimumCandidate(2, "executivo")
            };
            var existing = new Dictionary<string, int>();
            var minimums = new Dictionary<string, int> { ["treino"] = 1, ["executivo"] = 1 };

            var selected = MarketHomeMinimum.SelectPromotions(candidates, existing, minimums, new SystemRandomSource(123));

            Assert.Equal(2, selected.Count);
            Assert.Contains(selected, i => i is 0 or 1);
            Assert.Contains(2, selected);
        }

        [Fact]
        public void HomeMinimum_GrupoJaAtendido_NaoEscolhe()
        {
            var candidates = new[]
            {
                new HomeMinimumCandidate(0, "treino"),
                new HomeMinimumCandidate(1, "treino")
            };
            var existing = new Dictionary<string, int> { ["treino"] = 1 };
            var minimums = new Dictionary<string, int> { ["treino"] = 1 };

            var selected = MarketHomeMinimum.SelectPromotions(candidates, existing, minimums, new SystemRandomSource(123));

            Assert.Empty(selected);
        }

        [Fact]
        public void HomeMinimum_MinimoZero_NaoEscolhe()
        {
            var candidates = new[]
            {
                new HomeMinimumCandidate(0, "raro"),
                new HomeMinimumCandidate(1, "raro")
            };
            var existing = new Dictionary<string, int>();
            var minimums = new Dictionary<string, int> { ["raro"] = 0 };

            var selected = MarketHomeMinimum.SelectPromotions(candidates, existing, minimums, new SystemRandomSource(123));

            Assert.Empty(selected);
        }

        [Fact]
        public void HomeMinimum_EscolhaAoAcaso()
        {
            var candidates = new[]
            {
                new HomeMinimumCandidate(10, "corredor_unico"),
                new HomeMinimumCandidate(11, "corredor_unico"),
                new HomeMinimumCandidate(12, "corredor_unico"),
                new HomeMinimumCandidate(13, "corredor_unico")
            };
            var existing = new Dictionary<string, int>();
            var minimums = new Dictionary<string, int> { ["corredor_unico"] = 1 };
            var counts = candidates.ToDictionary(c => c.Index, _ => 0);

            for (int seed = 1; seed <= 1000; seed++)
            {
                var selected = MarketHomeMinimum.SelectPromotions(candidates, existing, minimums, new SystemRandomSource(seed));
                Assert.Single(selected);
                counts[selected[0]]++;
            }

            foreach (var c in candidates)
            {
                Assert.InRange(counts[c.Index], 200, 300);
            }
        }

        [Fact]
        public async Task Anuncios_MinimoPorGrupoNoPaisDaBase()
        {
            await using var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync();
            await using var db = CreateContext(conn);
            await db.Database.EnsureCreatedAsync();

            var a320 = CreateType("A320neo", 6500, "Comercial", "Jet A-1");
            var a321 = CreateType("A321", 7200, "Comercial", "Jet A-1");
            var a321lr = CreateType("Airbus A321LR", 7500, "Comercial", "Jet A-1");
            var max8 = CreateType("737 Max 8", 7500, "Comercial", "Jet A-1");

            var br = CreateAirport("ZZBR", "São Paulo", 10000, "BR");
            var us = CreateAirport("ZZUS", "Miami", 10000, "US");
            var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Piloto BR", InitialBaseICAO = "ZZBR", CurrentAirportICAO = "ZZBR" };

            var listings = new[]
            {
                new MarketListing { Id = Guid.NewGuid(), AircraftTypeId = a320.Id, AircraftType = a320, Prefix = "OLD-1", CategoryBadge = "Jato" },
                new MarketListing { Id = Guid.NewGuid(), AircraftTypeId = a321.Id, AircraftType = a321, Prefix = "OLD-2", CategoryBadge = "Jato" },
                new MarketListing { Id = Guid.NewGuid(), AircraftTypeId = a321lr.Id, AircraftType = a321lr, Prefix = "OLD-3", CategoryBadge = "Jato" },
                new MarketListing { Id = Guid.NewGuid(), AircraftTypeId = max8.Id, AircraftType = max8, Prefix = "OLD-4", CategoryBadge = "Jato" }
            };

            db.AddRange(a320, a321, a321lr, max8, br, us, pilot);
            db.AddRange(listings);
            await db.SaveChangesAsync();

            var rules = BuildRulesWithShares(new MarketCountryShares(Home: 0.0, Continent: 0.0, World: 1.0));
            var service = new MarketSimulationService(db, random: new SystemRandomSource(20261223), stockRules: rules);
            var locations = await service.GetListingLocationsAsync(listings, pilot.Name);

            Assert.Equal(1, locations.Values.Count(l => l.Country == "BR"));
            Assert.Equal(3, locations.Values.Count(l => l.Country == "US"));
        }

        [Fact]
        public async Task Anuncios_MinimoRespeitaPistaEModeloPreso()
        {
            await using var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync();
            await using var db = CreateContext(conn);
            await db.Database.EnsureCreatedAsync();

            var a321 = CreateType("A321", 7200, "Comercial", "Jet A-1");
            var cap4 = CreateType("CAP-4", 1200, "Geral", "Avgas");

            var frCurta = CreateAirport("ZZFR", "Paris Curta", 3000, "FR");
            var br = CreateAirport("ZZBR", "São Paulo", 10000, "BR");
            var us = CreateAirport("ZZUS", "Miami", 10000, "US");
            var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Piloto FR", InitialBaseICAO = "ZZFR", CurrentAirportICAO = "ZZFR" };

            var a321Listing = new MarketListing { Id = Guid.NewGuid(), AircraftTypeId = a321.Id, AircraftType = a321, Prefix = "OLD-A", CategoryBadge = "Jato" };
            var cap4Listing = new MarketListing { Id = Guid.NewGuid(), AircraftTypeId = cap4.Id, AircraftType = cap4, Prefix = "OLD-C", CategoryBadge = "Monomotor Pistão" };

            db.AddRange(a321, cap4, frCurta, br, us, pilot, a321Listing, cap4Listing);
            await db.SaveChangesAsync();

            var rules = BuildRulesWithShares(new MarketCountryShares(Home: 0.0, Continent: 0.0, World: 1.0));
            var service = new MarketSimulationService(db, random: new SystemRandomSource(77), stockRules: rules);
            var locations = await service.GetListingLocationsAsync(new[] { a321Listing, cap4Listing }, pilot.Name);

            Assert.NotEqual("FR", locations[a321Listing.Id].Country);
            Assert.Equal("BR", locations[cap4Listing.Id].Country);
        }

        [Fact]
        public async Task Anuncios_MinimoContaOsJaLocalizados()
        {
            await using var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync();
            await using var db = CreateContext(conn);
            await db.Database.EnsureCreatedAsync();

            var a320 = CreateType("A320neo", 6500, "Comercial", "Jet A-1");
            var a321 = CreateType("A321", 7200, "Comercial", "Jet A-1");
            var br = CreateAirport("ZZBR", "São Paulo", 10000, "BR");
            var us = CreateAirport("ZZUS", "Miami", 10000, "US");
            var pilot = new Pilot { Id = Guid.NewGuid(), Name = "Piloto BR", InitialBaseICAO = "ZZBR", CurrentAirportICAO = "ZZBR" };

            var existingActive = new MarketListing
            {
                Id = Guid.NewGuid(),
                AircraftTypeId = a320.Id,
                AircraftType = a320,
                Prefix = "PR-AAA",
                LocationICAO = "ZZBR",
                IsSold = false,
                IsPlayerOwned = false,
                CategoryBadge = "Jato"
            };
            var pending1 = new MarketListing
            {
                Id = Guid.NewGuid(),
                AircraftTypeId = a321.Id,
                AircraftType = a321,
                Prefix = "OLD-P1",
                CategoryBadge = "Jato"
            };

            db.AddRange(a320, a321, br, us, pilot, existingActive, pending1);
            await db.SaveChangesAsync();

            var rules = BuildRulesWithShares(new MarketCountryShares(Home: 0.0, Continent: 0.0, World: 1.0));
            var service = new MarketSimulationService(db, random: new SystemRandomSource(123), stockRules: rules);

            var loc1 = await service.GetListingLocationsAsync(new[] { existingActive, pending1 }, pilot.Name);
            Assert.Equal("BR", loc1[existingActive.Id].Country);
            Assert.Equal("US", loc1[pending1.Id].Country);

            // Agora marca o da base como vendido e adiciona outro pendente: deve forçar 1 no país da base.
            db.ChangeTracker.Clear();
            var toSell = await db.MarketListings.SingleAsync(l => l.Id == existingActive.Id);
            toSell.IsSold = true;
            var pending2 = new MarketListing
            {
                Id = Guid.NewGuid(),
                AircraftTypeId = a321.Id,
                Prefix = "OLD-P2",
                CategoryBadge = "Jato"
            };
            db.MarketListings.Add(pending2);
            await db.SaveChangesAsync();

            var loadedPending2 = await db.MarketListings.Include(l => l.AircraftType).SingleAsync(l => l.Id == pending2.Id);
            var loc2 = await service.GetListingLocationsAsync(new[] { loadedPending2 }, pilot.Name);
            Assert.Equal("BR", loc2[loadedPending2.Id].Country);
        }

        private static MarketStockRules BuildRulesWithShares(MarketCountryShares shares)
        {
            var baseRules = MarketStockRules.CreateFallback();
            return new MarketStockRules(
                baseRules.RulesVersion,
                baseRules.MinCorrection,
                baseRules.MaxCorrection,
                baseRules.DealFactors,
                baseRules.CheapRatio,
                baseRules.FairRatio,
                baseRules.MinMarkup,
                baseRules.MaxMarkup,
                baseRules.MinPriceRatio,
                baseRules.StaleFactor,
                baseRules.Groups,
                baseRules.CategoryFallback,
                countryShares: shares,
                tierShares: baseRules.TierShares);
        }

        private static AppDbContext CreateContext(SqliteConnection conn) =>
            new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);

        private static AircraftType CreateType(string model, int minRunway, string type, string fuel) => new()
        {
            Id = Guid.NewGuid(),
            Model = model,
            Type = type,
            FuelType = fuel,
            MinRunwayLength = minRunway,
            PurchasePrice = 100_000_000
        };

        private static Airport CreateAirport(string icao, string city, int runwayFt, string country) => new()
        {
            Id = Guid.NewGuid(),
            ICAO = icao,
            Name = city,
            City = city,
            Country = country,
            Tier = 1,
            IsInSimulator = true,
            IsMilitary = false,
            LongestRunwayFt = runwayFt,
            CsvType = "large_airport"
        };
    }
}
