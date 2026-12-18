using System.Globalization;
using System.IO;
using System.Linq;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Services;
using Xunit;

namespace FlightCareer.Tests.Economy
{
    public class MarketCategoryClassifierTests
    {
        [Theory]
        [InlineData("Asobo TBM 930", 330, "Turboélice")]
        [InlineData("A400M", 422, "Turboélice")]
        [InlineData("ATR 72-600", 275, "Turboélice")]
        [InlineData("DHC-6-300 Twin", 150, "Turboélice")]
        [InlineData("Cessna 408 SkyCourier", 210, "Turboélice")]
        [InlineData("Beechcraft King Air", 312, "Turboélice")]
        [InlineData("Cessna Citation CJ4", 451, "Jato")]
        [InlineData("Pilatus PC-24", 440, "Jato")]
        [InlineData("A320neo", 453, "Jato")]
        [InlineData("Diamond DA62", 190, "Bimotor Pistão")]
        [InlineData("Cessna 404 Titan", 217, "Bimotor Pistão")]
        [InlineData("Cessna C152", 107, "Monomotor Pistão")]
        public void Categoria_vem_do_tipo_de_motor_e_nao_da_velocidade(string model, int cruise, string expected)
        {
            var type = new AircraftType { Model = model, CruiseSpeedKts = cruise, FuelType = "Jet A-1", MinRunwayLength = 2000 };
            Assert.Equal(expected, MarketCategoryClassifier.Classify(type));
        }

        [Fact]
        public void Todo_modelo_do_csv_tem_perfil_com_tipo_de_motor()
        {
            var dir = new DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "FlightCareer.slnx"))) dir = dir.Parent;
            Assert.NotNull(dir);
            var csv = Path.Combine(dir!.FullName, "FlightCareer.Infrastructure", "CSV", "aircrafts.csv");
            var models = File.ReadAllLines(csv).Skip(1).Where(l => l.Trim().Length > 0).Select(l => l.Split(',')[0].Trim('"')).ToList();
            Assert.NotEmpty(models);

            var resolver = new FlightCareer.Domain.Limits.AircraftLimitResolver(
                new AircraftLimitCatalogLoader().LoadProfiles(),
                new System.Collections.Generic.Dictionary<string, System.Collections.Generic.IReadOnlyList<FlightCareer.Domain.Limits.AircraftLimit>>());
            foreach (var m in models)
            {
                var p = resolver.FindById(m) ?? resolver.FindProfile(m, m);
                Assert.True(p != null, $"Sem perfil: {m}");
                Assert.True(p!.Features.Any(f => f is "jet" or "turboprop" or "piston"), $"Perfil sem tipo de motor: {m}");
            }
        }
    }
}
