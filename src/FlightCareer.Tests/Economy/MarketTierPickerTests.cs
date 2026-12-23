using System;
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
    public class MarketTierPickerTests
    {
        private const int SampleSize = 20_000;
        private const double Tolerance = 0.015;

        [Theory]
        [InlineData(new[] { 1, 2, 3 }, 0.25, 0.35, 0.40)]
        [InlineData(new[] { 3, 3, 3, 3, 2, 1 }, 0.25, 0.35, 0.40)] // a quantidade de aeroportos não pesa
        [InlineData(new[] { 2, 3 }, 0.0, 0.35 / 0.75, 0.40 / 0.75)]
        [InlineData(new[] { 3 }, 0.0, 0.0, 1.0)]
        public void SorteiaPelasPartesERedistribuiTierAusente(int[] available, double tier1, double tier2, double tier3)
        {
            var shares = MarketStockRules.Default.TierShares;
            var rng = new SystemRandomSource(20261223);
            var counts = new int[4];
            for (int i = 0; i < SampleSize; i++) counts[MarketTierPicker.Pick(available, shares, rng)!.Value]++;

            Assert.InRange(counts[1] / (double)SampleSize, tier1 - Tolerance, tier1 + Tolerance);
            Assert.InRange(counts[2] / (double)SampleSize, tier2 - Tolerance, tier2 + Tolerance);
            Assert.InRange(counts[3] / (double)SampleSize, tier3 - Tolerance, tier3 + Tolerance);
        }

        [Fact]
        public void SemTierComParte_DevolveNull()
        {
            var rng = new SystemRandomSource(1);
            Assert.Null(MarketTierPicker.Pick(Array.Empty<int>(), MarketStockRules.Default.TierShares, rng));
            Assert.Null(MarketTierPicker.Pick(new[] { 3 }, new MarketTierShares(0.5, 0.5, 0.0), rng));
        }

        [Fact]
        public void TierShares_LeJsonEUsaFallbackQuandoInvalido()
        {
            var expected = MarketStockRules.CreateFallback().TierShares;
            Assert.Equal(new MarketTierShares(0.25, 0.35, 0.40), expected);
            Assert.Equal(expected, MarketStockRules.LoadDefault().TierShares);

            Assert.Equal(new MarketTierShares(0.6, 0.3, 0.1),
                MarketStockRules.LoadFromJson("""{ "tierShares": { "tier1": 0.6, "tier2": 0.3, "tier3": 0.1 } }""").TierShares);
            Assert.Equal(expected,
                MarketStockRules.LoadFromJson("""{ "tierShares": { "tier1": -0.1, "tier2": 0.5, "tier3": 0.6 } }""").TierShares);
            Assert.Equal(expected,
                MarketStockRules.LoadFromJson("""{ "tierShares": { "tier1": 0, "tier2": 0, "tier3": 0 } }""").TierShares);
            Assert.Equal(expected, MarketStockRules.LoadFromJson("""{ "rulesVersion": 1 }""").TierShares);
        }

        [Fact]
        public async Task Anuncios_FavorecemAeroportosMaioresERespeitamPistaMinima()
        {
            await using var conn = new SqliteConnection("Data Source=:memory:");
            await conn.OpenAsync();
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
            await db.Database.EnsureCreatedAsync();

            var type = new AircraftType
            {
                Id = Guid.NewGuid(), Model = "Cessna C152", Type = "Geral", FuelType = "Avgas",
                MinRunwayLength = 1500, PurchasePrice = 60_000
            };
            db.Add(type);
            db.Add(CreateAirport("ZZT1", 1, 9000));
            db.Add(CreateAirport("ZZT2", 2, 6000));
            db.Add(CreateAirport("ZZCURTA", 1, 1000)); // Tier 1 com pista insuficiente
            for (int i = 0; i < 40; i++) db.Add(CreateAirport($"ZZ{i:00}", 3, 3000));
            var listings = Enumerable.Range(0, 1000)
                .Select(i => new MarketListing { Id = Guid.NewGuid(), AircraftTypeId = type.Id, Prefix = $"OLD-{i}" }).ToList();
            db.AddRange(listings);
            await db.SaveChangesAsync();

            var service = new MarketSimulationService(db, random: new SystemRandomSource(20261223));
            await service.GetListingLocationsAsync(listings);

            Assert.DoesNotContain(listings, l => l.LocationICAO == "ZZCURTA");
            Assert.InRange(listings.Count(l => l.LocationICAO == "ZZT1") / 1000.0, 0.20, 0.30);
            Assert.InRange(listings.Count(l => l.LocationICAO == "ZZT2") / 1000.0, 0.30, 0.40);
        }

        private static Airport CreateAirport(string icao, int tier, int runwayFt) => new()
        {
            Id = Guid.NewGuid(), ICAO = icao, Name = icao, City = "Cidade", Country = "BR", Tier = tier,
            IsInSimulator = true, LongestRunwayFt = runwayFt, CsvType = "medium_airport"
        };
    }
}
