using System;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class MissionBoardTextTests
    {
        [Fact]
        public void Wind_SemDados_RetornaTracos()
        {
            Assert.Equal("vento --", MissionBoardText.Wind(null, null, null));
        }

        [Fact]
        public void Wind_Calmo()
        {
            Assert.Equal("calmo", MissionBoardText.Wind(0, 0, null));
        }

        [Fact]
        public void Wind_ComRajada()
        {
            Assert.Equal("270°/12G20 kt", MissionBoardText.Wind(270, 12, 20));
            Assert.Equal("090°/8 kt", MissionBoardText.Wind(90, 8, null));
        }

        [Fact]
        public void Wind_Variavel()
        {
            Assert.Equal("VRB/5 kt", MissionBoardText.Wind(null, 5, null));
        }

        [Fact]
        public void GameTimeWindow_SemRelogio_Vazio()
        {
            Assert.Equal(string.Empty, MissionBoardText.GameTimeWindow(null, 1.0));
            Assert.Equal(string.Empty, MissionBoardText.GameTimeWindow(new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc), 0));
        }

        [Fact]
        public void GameTimeWindow_Normal()
        {
            var start = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
            Assert.Equal(
                "Saída 10:00 · chegada 10:45 UTC (hora da carreira)",
                MissionBoardText.GameTimeWindow(start, 0.75));
        }

        [Fact]
        public void GameTimeWindow_PassaMeiaNoite()
        {
            var start = new DateTime(2026, 1, 1, 23, 30, 0, DateTimeKind.Utc);
            var text = MissionBoardText.GameTimeWindow(start, 1.0);
            Assert.Equal("Saída 23:30 · chegada 00:30 (+1d) UTC (hora da carreira)", text);
        }

        [Fact]
        public void Batch_Vazio()
        {
            var summary = MissionBoardText.Batch(Array.Empty<MissionBatchEntry>());

            Assert.Equal(0, summary.Count);
            Assert.Equal(0, summary.TotalPax);
            Assert.Equal(0, summary.TotalCargoLbs);
            Assert.Equal(0, summary.TotalLuggageLbs);
            Assert.Equal(0, summary.TotalReward);
            Assert.Equal(0, summary.TotalXp);
            Assert.Equal("Nenhum contrato adicionado", summary.Headline);
        }

        [Fact]
        public void Batch_SomaTudo()
        {
            var summary = MissionBoardText.Batch(new[]
            {
                new MissionBatchEntry(2, 100, 20, 500, 10),
                new MissionBatchEntry(0, 300, 0, 800, 25)
            });

            Assert.Equal(2, summary.Count);
            Assert.Equal(2, summary.TotalPax);
            Assert.Equal(400, summary.TotalCargoLbs);
            Assert.Equal(20, summary.TotalLuggageLbs);
            Assert.Equal(1300, summary.TotalReward);
            Assert.Equal(35, summary.TotalXp);
            Assert.Equal("2 contratos", summary.Headline);

            var single = MissionBoardText.Batch(new[] { new MissionBatchEntry(1, 0, 15, 250, 12) });
            Assert.Equal("1 contrato", single.Headline);
        }
    }
}
