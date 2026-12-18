namespace FlightCareer.Domain.Missions;

public enum MissionSortOption
{
    Pagamento,
    PagamentoPorNm,
    MaisCurta,
    Xp,
    Expiracao
}

public sealed record MissionSortKeys(double Reward, double DistanceNm, int Xp, DateTime Expiration);

public sealed record MissionSortOptionItem(MissionSortOption Option, string Label);

/// <summary>
/// Ordenação estável dos contratos do quadro de missões.
/// </summary>
public static class MissionBoardSort
{
    /// <summary>Opções de ordenação exibidas no quadro, na ordem padrão.</summary>
    public static IReadOnlyList<MissionSortOptionItem> Options { get; } = new MissionSortOptionItem[]
    {
        new(MissionSortOption.Pagamento, "Maior pagamento"),
        new(MissionSortOption.PagamentoPorNm, "Melhor $/NM"),
        new(MissionSortOption.MaisCurta, "Mais curta"),
        new(MissionSortOption.Xp, "Maior XP"),
        new(MissionSortOption.Expiracao, "Expira antes")
    };

    /// <summary>Aplica a ordenação escolhida de forma estável, mantendo a ordem de entrada em caso de empate.</summary>
    public static IReadOnlyList<T> Apply<T>(IEnumerable<T>? items, MissionSortOption option, Func<T, MissionSortKeys> keys)
    {
        if (items is null)
            return Array.Empty<T>();

        ArgumentNullException.ThrowIfNull(keys);

        var keyed = items.Select(item => (Item: item, Keys: keys(item)));
        IOrderedEnumerable<(T Item, MissionSortKeys Keys)> ordered = option switch
        {
            MissionSortOption.Pagamento => keyed.OrderByDescending(x => x.Keys.Reward),
            MissionSortOption.PagamentoPorNm => keyed.OrderByDescending(x => x.Keys.DistanceNm > 0 ? x.Keys.Reward / x.Keys.DistanceNm : 0.0),
            MissionSortOption.MaisCurta => keyed.OrderBy(x => x.Keys.DistanceNm),
            MissionSortOption.Xp => keyed.OrderByDescending(x => x.Keys.Xp),
            MissionSortOption.Expiracao => keyed.OrderBy(x => x.Keys.Expiration),
            _ => keyed.OrderByDescending(x => x.Keys.Reward)
        };

        return ordered.Select(x => x.Item).ToList();
    }
}
