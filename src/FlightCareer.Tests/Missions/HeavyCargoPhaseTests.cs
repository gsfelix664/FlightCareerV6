using System;
using System.Collections.Generic;
using System.Linq;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class HeavyCargoPhaseTests
    {
        private const double HeavyCargoLbs = 20000;

        [Fact]
        public void Catalogo_PerfilDeCargaPesada_ExigeFase6()
        {
            foreach (var mission in MissionCatalog.Shared.Missions.Values)
            {
                foreach (var profile in mission.Profiles.Where(p => p.CargoLbs.Length > 1 && p.CargoLbs[1] >= HeavyCargoLbs))
                {
                    int effective = Math.Max(mission.Phase, profile.Phase ?? 0);
                    Assert.True(effective >= 6, $"{mission.Id}: {profile.CargoLbs[0]}-{profile.CargoLbs[1]} lb sai na fase {effective}");
                }
            }
        }

        [Theory]
        [InlineData(null, CareerPhase.Phase3_AirTaxi)]
        [InlineData(6, CareerPhase.Phase6_DomesticAirline)]
        [InlineData(1, CareerPhase.Phase3_AirTaxi)]
        public void Gerador_FaseDoPerfil_SoElevaAFaseDaMissao(int? profilePhase, CareerPhase expected)
        {
            var baseDef = MissionCatalog.Shared.Get("ecommerce")!;
            var def = new MissionDefinition
            {
                Id = baseDef.Id,
                Name = baseDef.Name,
                Phase = baseDef.Phase,
                Destination = new MissionDestinationRule { Runway = "any", Country = "same" },
                Profiles = new List<MissionProfileDefinition>
                {
                    new() { Weight = 1, RangeNm = new[] { 100, 400 }, Pax = new[] { 0, 0 }, CargoLbs = new double[] { 25000, 25000 }, Phase = profilePhase }
                }
            };
            var origin = new Airport { ICAO = "SBSP", Name = "Congonhas", Country = "Brazil", Tier = 1, Latitude = -23.6261, Longitude = -46.6564 };
            var dest = new Airport { ICAO = "SBRJ", Name = "Santos Dumont", Country = "Brazil", Tier = 1, Latitude = -22.9105, Longitude = -43.1631 };
            var candidates = new List<AirportCandidate>
            {
                new(dest, new Runway { AirportIdent = "SBRJ", LengthFt = 6000, Surface = "Asphalt" })
            };

            var generated = MissionBoardCore.CreateSingleMission(
                origin, def, candidates, new HashSet<string>(), _ => new HashSet<string>(), new Random(1), DateTime.UtcNow);

            Assert.NotNull(generated);
            Assert.Equal(expected, generated!.RequiredPhase);
            Assert.Equal(expected.GetDisplayName(), generated.MissionCategoryType);
        }
    }
}
