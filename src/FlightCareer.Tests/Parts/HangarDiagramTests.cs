using FlightCareer.Domain.Parts;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class HangarDiagramTests
    {
        [Theory]
        [InlineData(PartDisplayState.Uncertain, PartDiagramTone.Gray)]
        [InlineData(PartDisplayState.Broken, PartDiagramTone.Red)]
        [InlineData(PartDisplayState.Red, PartDiagramTone.Red)]
        [InlineData(PartDisplayState.Yellow, PartDiagramTone.Amber)]
        [InlineData(PartDisplayState.Worn, PartDiagramTone.Lime)]
        [InlineData(PartDisplayState.Green, PartDiagramTone.Green)]
        public void DiagramState_UncertainViraCinza(PartDisplayState state, PartDiagramTone expected)
        {
            Assert.Equal(expected, PartHangarView.DiagramTone(state));
        }

        [Fact]
        public void DiagramState_PiorEstadoDoGrupo()
        {
            static PartDisplayInfo Info(PartDisplayState state) => new(state, PartKnownBand.Unknown, null);

            var (worst1, _) = PartHangarView.Summarize(new[]
            {
                Info(PartDisplayState.Green),
                Info(PartDisplayState.Worn)
            });
            Assert.Equal(PartDiagramTone.Lime, PartHangarView.DiagramTone(worst1));

            var (worst2, _) = PartHangarView.Summarize(new[]
            {
                Info(PartDisplayState.Worn),
                Info(PartDisplayState.Uncertain)
            });
            Assert.Equal(PartDiagramTone.Gray, PartHangarView.DiagramTone(worst2));

            var (worst3, _) = PartHangarView.Summarize(new[]
            {
                Info(PartDisplayState.Uncertain),
                Info(PartDisplayState.Yellow)
            });
            Assert.Equal(PartDiagramTone.Amber, PartHangarView.DiagramTone(worst3));

            var (worst4, _) = PartHangarView.Summarize(new[]
            {
                Info(PartDisplayState.Yellow),
                Info(PartDisplayState.Red)
            });
            Assert.Equal(PartDiagramTone.Red, PartHangarView.DiagramTone(worst4));

            var (worst5, _) = PartHangarView.Summarize(new[]
            {
                Info(PartDisplayState.Green),
                Info(PartDisplayState.Broken)
            });
            Assert.Equal(PartDiagramTone.Red, PartHangarView.DiagramTone(worst5));

            var (worstEmpty, _) = PartHangarView.Summarize(System.Array.Empty<PartDisplayInfo>());
            Assert.Equal(PartDiagramTone.Gray, PartHangarView.DiagramTone(worstEmpty));
        }
    }
}
