using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using FlightCareer.Domain.Airports.Sim;
using Xunit;

namespace FlightCareer.Tests.Airports.Sim
{
    public class SimFacilityStructsTests
    {
        [Fact]
        public void SimFacilityStructs_Tamanhos()
        {
            Assert.Equal(128, Marshal.SizeOf<SimFacilityAirportData>());
            Assert.Equal(28, Marshal.SizeOf<SimFacilityRunwayData>());
            Assert.Equal(16, Marshal.SizeOf<SimFacilityApproachLightsData>());
        }

        [Fact]
        public void SimFacilityDefinition_OpenCloseBalanceados()
        {
            var stack = new Stack<string>();
            var directFieldsByBlock = new Dictionary<string, List<string>>
            {
                ["AIRPORT"] = new(),
                ["RUNWAY"] = new(),
                ["PRIMARY_APPROACH_LIGHTS"] = new(),
                ["SECONDARY_APPROACH_LIGHTS"] = new()
            };

            foreach (var entry in SimFacilityDefinition.Fields)
            {
                if (entry.StartsWith("OPEN ", StringComparison.Ordinal))
                {
                    var block = entry.Substring("OPEN ".Length);
                    stack.Push(block);
                }
                else if (entry.StartsWith("CLOSE ", StringComparison.Ordinal))
                {
                    var block = entry.Substring("CLOSE ".Length);
                    Assert.True(stack.Count > 0, $"CLOSE {block} sem OPEN correspondente.");
                    Assert.Equal(block, stack.Pop());
                }
                else
                {
                    Assert.True(stack.Count > 0, $"Campo {entry} fora de bloco OPEN/CLOSE.");
                    directFieldsByBlock[stack.Peek()].Add(entry);
                }
            }

            Assert.Empty(stack);

            Assert.Equal(
                new[]
                {
                    "ICAO", "REGION", "LATITUDE", "LONGITUDE", "ALTITUDE",
                    "NAME64", "TOWER_LATITUDE", "TOWER_LONGITUDE", "N_APPROACHES", "N_JETWAYS"
                },
                directFieldsByBlock["AIRPORT"]);

            Assert.Equal(
                new[] { "LENGTH", "WIDTH", "SURFACE", "PRIMARY_ILS_ICAO", "SECONDARY_ILS_ICAO" },
                directFieldsByBlock["RUNWAY"]);

            var expectedLightFields = new[]
            {
                "SYSTEM", "HAS_END_LIGHTS", "HAS_REIL_LIGHTS", "HAS_TOUCHDOWN_LIGHTS"
            };
            Assert.Equal(expectedLightFields, directFieldsByBlock["PRIMARY_APPROACH_LIGHTS"]);
            Assert.Equal(expectedLightFields, directFieldsByBlock["SECONDARY_APPROACH_LIGHTS"]);
        }
    }
}
