using System;
using System.IO;
using System.Linq;
using FlightCareer.Domain.Limits;
using FlightCareer.Infrastructure.Services;
using Xunit;

namespace FlightCareer.Tests.Limits
{
    public class ElectricalLimitsTests
    {
        [Fact]
        public void C172SP_G1000_CarregaLimitesEletricos()
        {
            var loader = new AircraftLimitCatalogLoader();
            var profiles = loader.LoadProfiles();

            var c172 = profiles.FirstOrDefault(p => string.Equals(p.AircraftId, "C172SP G1000", StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(c172);

            var limits = c172.Limits.ToDictionary(l => l.Key);

            Assert.True(limits.ContainsKey(LimitKeys.ElecSystemVolts));
            Assert.Equal(28.0, limits[LimitKeys.ElecSystemVolts].Value);
            Assert.Equal(LimitSource.SimVar, limits[LimitKeys.ElecSystemVolts].Source);
            Assert.Equal("volts", limits[LimitKeys.ElecSystemVolts].Unit);

            Assert.True(limits.ContainsKey(LimitKeys.ElecAvionicsCircuitIndex));
            Assert.Equal(3.0, limits[LimitKeys.ElecAvionicsCircuitIndex].Value);
            Assert.Equal(LimitSource.SimVar, limits[LimitKeys.ElecAvionicsCircuitIndex].Source);
            Assert.Equal("index", limits[LimitKeys.ElecAvionicsCircuitIndex].Unit);

            Assert.True(limits.ContainsKey(LimitKeys.ElecAvionicsBusAmpsIndex));
            Assert.Equal(4.0, limits[LimitKeys.ElecAvionicsBusAmpsIndex].Value);
            Assert.Equal(LimitSource.SimVar, limits[LimitKeys.ElecAvionicsBusAmpsIndex].Source);
            Assert.Equal("index", limits[LimitKeys.ElecAvionicsBusAmpsIndex].Unit);

            Assert.True(limits.ContainsKey(LimitKeys.ElecMainBusIndex));
            Assert.Equal(1.0, limits[LimitKeys.ElecMainBusIndex].Value);
            Assert.Equal(LimitSource.SimVar, limits[LimitKeys.ElecMainBusIndex].Source);
            Assert.Equal("index", limits[LimitKeys.ElecMainBusIndex].Unit);

            Assert.True(limits.ContainsKey(LimitKeys.AlternatorRatedAmps));
            Assert.Equal(60.0, limits[LimitKeys.AlternatorRatedAmps].Value);
            Assert.Equal(LimitSource.POH, limits[LimitKeys.AlternatorRatedAmps].Source);
            Assert.Equal("amperes", limits[LimitKeys.AlternatorRatedAmps].Unit);
        }

        [Fact]
        public void ElectricalMap_C152EC172_IndicesDoLevantamento()
        {
            var loader = new AircraftLimitCatalogLoader();
            var profiles = loader.LoadProfiles();

            var c152 = profiles.Single(p => p.AircraftId == "Cessna C152");
            Assert.NotNull(c152.ElectricalMap);
            Assert.False(c152.ElectricalMap!.BreakersResettable);
            Assert.Equal(5, c152.ElectricalMap.CircuitIndex(ElectricalMap.FlapMotor));
            Assert.Equal(5, c152.ElectricalMap.CircuitIndex("FLAPMOTOR"));
            Assert.Equal(17, c152.ElectricalMap.Circuits.Count);
            Assert.Equal(1, c152.ElectricalMap.CircuitIndex("generalPanel"));
            Assert.Equal(6, c152.ElectricalMap.CircuitIndex("navLight"));
            Assert.Equal(7, c152.ElectricalMap.CircuitIndex("beacon"));
            Assert.Equal(8, c152.ElectricalMap.CircuitIndex("landingLight"));
            Assert.Equal(9, c152.ElectricalMap.CircuitIndex("taxiLight"));
            Assert.Equal(10, c152.ElectricalMap.CircuitIndex("strobe"));
            Assert.Equal(11, c152.ElectricalMap.CircuitIndex("panelLight"));
            Assert.Equal(15, c152.ElectricalMap.CircuitIndex("cabinLight"));
            Assert.Equal(18, c152.ElectricalMap.CircuitIndex("transponder"));
            Assert.Equal(19, c152.ElectricalMap.CircuitIndex("markerBeacon"));
            Assert.Equal(20, c152.ElectricalMap.CircuitIndex("nav"));
            Assert.Equal(21, c152.ElectricalMap.CircuitIndex("com"));
            Assert.Equal(24, c152.ElectricalMap.CircuitIndex("nav2"));
            Assert.Equal(25, c152.ElectricalMap.CircuitIndex("com2"));
            Assert.Equal(28, c152.ElectricalMap.CircuitIndex("adfDme"));
            Assert.Equal(30, c152.ElectricalMap.CircuitIndex("autopilot"));

            var c172 = profiles.Single(p => p.AircraftId == "C172SP G1000");
            Assert.NotNull(c172.ElectricalMap);
            Assert.True(c172.ElectricalMap!.BreakersResettable);
            Assert.Equal(10, c172.ElectricalMap.CircuitIndex(ElectricalMap.FlapMotor));
            Assert.Equal(10, c172.ElectricalMap.CircuitIndex("FLAPMOTOR"));
            Assert.Equal(14, c172.ElectricalMap.Circuits.Count);
            Assert.Equal(7, c172.ElectricalMap.CircuitIndex("generalPanel"));
            Assert.Equal(8, c172.ElectricalMap.CircuitIndex("fuelPump"));
            Assert.Equal(11, c172.ElectricalMap.CircuitIndex("pitotHeat"));
            Assert.Equal(16, c172.ElectricalMap.CircuitIndex("beacon"));
            Assert.Equal(17, c172.ElectricalMap.CircuitIndex("landingLight"));
            Assert.Equal(18, c172.ElectricalMap.CircuitIndex("taxiLight"));
            Assert.Equal(32, c172.ElectricalMap.CircuitIndex("transponder"));
            Assert.Equal(33, c172.ElectricalMap.CircuitIndex("markerBeacon"));
            Assert.Equal(34, c172.ElectricalMap.CircuitIndex("nav"));
            Assert.Equal(35, c172.ElectricalMap.CircuitIndex("nav2"));
            Assert.Equal(36, c172.ElectricalMap.CircuitIndex("com"));
            Assert.Equal(37, c172.ElectricalMap.CircuitIndex("com2"));
            Assert.Equal(39, c172.ElectricalMap.CircuitIndex("autopilot"));
            Assert.Null(c172.ElectricalMap.CircuitIndex("gearMotor"));

            var others = profiles.Where(p => p.AircraftId != "Cessna C152" && p.AircraftId != "C172SP G1000");
            Assert.All(others, p => Assert.Null(p.ElectricalMap));
        }

        [Theory]
        [InlineData("{ \"flapMotor\": 0 }")]
        [InlineData("{ \"flapMotor\": -2 }")]
        [InlineData("{ \"\": 5 }")]
        [InlineData("{}")]
        public void ElectricalMap_IndiceInvalido_LancaErro(string circuitsJson)
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"fc-invalid-emap-{Guid.NewGuid():N}.json");
            try
            {
                string json = $$"""
                {
                  "schemaVersion": 1,
                  "dataVersion": 1,
                  "id": "Teste",
                  "class": "Piston",
                  "engineCount": 1,
                  "features": ["piston", "carbureted", "singleEngine", "fixedGear", "fixedPitchProp"],
                  "simMatch": { "title": ["Teste"], "atcModel": [] },
                  "limits": [],
                  "electricalMap": {
                    "breakersResettable": false,
                    "circuits": {{circuitsJson}},
                    "source": "teste"
                  }
                }
                """;
                File.WriteAllText(tempFile, json);

                var loader = new AircraftLimitCatalogLoader();
                var ex = Assert.Throws<InvalidDataException>(() => loader.LoadProfileFromFile(tempFile));
                Assert.Contains(Path.GetFileName(tempFile), ex.Message);
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }
    }
}
