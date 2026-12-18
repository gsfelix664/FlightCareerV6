using System;
using System.Linq;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    /// <summary>B-42: a troca de óleo renova só óleo e filtro, nunca bomba ou radiador.</summary>
    public class OilChangePartsTests
    {
        private static readonly PartCatalog Catalog = PartCatalog.LoadDefault();

        [Fact]
        public void OilGroup_OnlyOilAndFilterAreOilChangeParts()
        {
            var oilGroup = Catalog.Parts.Where(d => d.Group == "Óleo").Select(d => d.Id).ToList();
            Assert.NotEmpty(oilGroup);

            var selected = oilGroup.Where(OilChangeParts.IsOilChangePart).OrderBy(x => x).ToList();
            Assert.Equal(new[] { "oil.filter", "oil.lubricant", "oil.turbine_filter", "oil.turbine_oil" }, selected);

            Assert.False(OilChangeParts.IsOilChangePart("oil.pump"));
            Assert.False(OilChangeParts.IsOilChangePart("oil.cooler"));
            Assert.False(OilChangeParts.IsOilChangePart("oil.turbine_pump"));
        }

        [Fact]
        public void OilChange_RenewsOilAndFilter_KeepsPumpAndCooler()
        {
            var parts = new[] { "oil.lubricant", "oil.filter", "oil.pump", "oil.cooler" }
                .Select(id => new AircraftPart { PartId = id, Health = 40.0, HoursSinceReplacement = 300.0 })
                .ToList();

            PartReplacementPlanner.ApplyToParts(OilChangeParts.Select(parts), 1000.0, new DateTime(2026, 12, 18));

            Assert.All(parts.Where(p => p.PartId is "oil.lubricant" or "oil.filter"), p =>
            {
                Assert.Equal(100.0, p.Health);
                Assert.Equal(0.0, p.HoursSinceReplacement);
            });
            Assert.All(parts.Where(p => p.PartId is "oil.pump" or "oil.cooler"), p =>
            {
                Assert.Equal(40.0, p.Health);
                Assert.Equal(300.0, p.HoursSinceReplacement);
            });
        }
    }
}
