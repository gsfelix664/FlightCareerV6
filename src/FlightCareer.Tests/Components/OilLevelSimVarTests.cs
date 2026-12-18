using FlightCareer.Domain.Components;
using Xunit;

namespace FlightCareer.Tests.Components
{
    public class OilLevelSimVarTests
    {
        [Theory]
        [InlineData(0.0, 100.0)]
        [InlineData(5.0, 95.0)]
        [InlineData(100.0, 0.0)]
        [InlineData(-3.0, 100.0)]
        [InlineData(120.0, 0.0)]
        public void ToSimValue_GravaOleoRestante(double leaked, double expected)
            => Assert.Equal(expected, OilLevelSimVar.ToSimValue(leaked), 6);

        [Fact]
        public void LeakedFromSim_MotorSaoNaoPareceVazamento()
        {
            // C152 sem pane leu 99,84 (= ENG OIL QUANTITY 0,9984): só 0,16 % a menos, nunca ~99 % vazado.
            Assert.Equal(0.16, OilLevelSimVar.LeakedFromSim(99.84), 6);
            Assert.Equal(0.0, OilLevelSimVar.LeakedFromSim(100.0), 6);
            Assert.Equal(100.0, OilLevelSimVar.LeakedFromSim(0.0), 6);
        }
    }
}
