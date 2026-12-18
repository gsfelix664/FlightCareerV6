using System;
using System.Linq;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions
{
    public class MissionBoardSortTests
    {
        private sealed record SortSample(string Id, double Reward, double DistanceNm, int Xp, DateTime Expiration);

        private static MissionSortKeys KeyOf(SortSample sample) =>
            new(sample.Reward, sample.DistanceNm, sample.Xp, sample.Expiration);

        [Fact]
        public void Apply_Pagamento_DecrescenteEstavel()
        {
            var t = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            var items = new[]
            {
                new SortSample("a", 100, 50, 10, t),
                new SortSample("b", 300, 50, 10, t),
                new SortSample("c", 300, 50, 10, t),
                new SortSample("d", 200, 50, 10, t)
            };

            var result = MissionBoardSort.Apply(items, MissionSortOption.Pagamento, KeyOf);

            Assert.Equal(new[] { "b", "c", "d", "a" }, result.Select(x => x.Id));
        }

        [Fact]
        public void Apply_PagamentoPorNm_DistanciaZeroValeZero()
        {
            var t = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            var items = new[]
            {
                new SortSample("a", 1000, 100, 10, t),
                new SortSample("b", 900, 30, 10, t),
                new SortSample("c", 500, 0, 10, t)
            };

            var result = MissionBoardSort.Apply(items, MissionSortOption.PagamentoPorNm, KeyOf);

            Assert.Equal(new[] { "b", "a", "c" }, result.Select(x => x.Id));
        }

        [Fact]
        public void Apply_MaisCurta_Crescente()
        {
            var t = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            var items = new[]
            {
                new SortSample("a", 100, 50, 10, t),
                new SortSample("b", 100, 10, 10, t),
                new SortSample("c", 100, 30, 10, t)
            };

            var result = MissionBoardSort.Apply(items, MissionSortOption.MaisCurta, KeyOf);

            Assert.Equal(new[] { 10.0, 30.0, 50.0 }, result.Select(x => x.DistanceNm));
        }

        [Fact]
        public void Apply_Xp_Decrescente()
        {
            var t = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            var items = new[]
            {
                new SortSample("a", 100, 50, 5, t),
                new SortSample("b", 100, 50, 20, t),
                new SortSample("c", 100, 50, 10, t)
            };

            var result = MissionBoardSort.Apply(items, MissionSortOption.Xp, KeyOf);

            Assert.Equal(new[] { 20, 10, 5 }, result.Select(x => x.Xp));
        }

        [Fact]
        public void Apply_Expiracao_Crescente()
        {
            var baseTime = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            var items = new[]
            {
                new SortSample("a", 100, 50, 10, baseTime.AddHours(3)),
                new SortSample("b", 100, 50, 10, baseTime.AddHours(1)),
                new SortSample("c", 100, 50, 10, baseTime.AddHours(2))
            };

            var result = MissionBoardSort.Apply(items, MissionSortOption.Expiracao, KeyOf);

            Assert.Equal(new[] { baseTime.AddHours(1), baseTime.AddHours(2), baseTime.AddHours(3) }, result.Select(x => x.Expiration));
        }

        [Fact]
        public void Apply_Nulo_ListaVazia()
        {
            var result = MissionBoardSort.Apply<SortSample>(null, MissionSortOption.Pagamento, KeyOf);

            Assert.Empty(result);
        }

        [Fact]
        public void Options_CincoRotulosNaOrdem()
        {
            var expected = new MissionSortOptionItem[]
            {
                new(MissionSortOption.Pagamento, "Maior pagamento"),
                new(MissionSortOption.PagamentoPorNm, "Melhor $/NM"),
                new(MissionSortOption.MaisCurta, "Mais curta"),
                new(MissionSortOption.Xp, "Maior XP"),
                new(MissionSortOption.Expiracao, "Expira antes")
            };

            Assert.Equal(expected, MissionBoardSort.Options);
        }
    }
}
