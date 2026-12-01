using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FlightCareer.Application.Services;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;

namespace FlightCareer.Replay
{
    /// <summary>
    /// <c>board-report --radius-coverage</c>: simula quadros pelo mesmo caminho do app
    /// (<see cref="MissionGenerator"/>.GenerateMissions): caixa de alcance da origem, filtro de cenário do
    /// simulador (quando o banco tem), <see cref="MissionGenerator.LimitCandidates"/> sorteado a cada quadro e
    /// <see cref="MissionBoardCore.GenerateBoard"/>. Cada quadro avança uma semana de carreira (rodízio do VFR).
    /// Mede, por tipo, quantos dos destinos elegíveis aparecem e quanto os 5 mais sorteados concentram.
    /// Criado em 2026-12-01 a partir da simulação descartável que guiou o corte de candidatos e os pesos de saúde.
    /// </summary>
    public static class RadiusCoverageReporter
    {
        private sealed class TypeAgg
        {
            public int Missions;
            public int FarMissions;
            public readonly Dictionary<string, int> Hits = new(StringComparer.OrdinalIgnoreCase);
            public HashSet<string>? Eligible;
        }

        public static int Run(string[] args)
        {
            int boards = 50;
            int seed = 7;
            int? level = null;
            string? dbPath = null;
            string outDir = ".";
            var origins = new List<string> { "SBMT" };
            var onlyTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                bool hasNext = i + 1 < args.Length;
                if (a.Equals("--boards", StringComparison.OrdinalIgnoreCase) && hasNext && int.TryParse(args[i + 1], out int b)) { boards = b; i++; }
                else if (a.Equals("--seed", StringComparison.OrdinalIgnoreCase) && hasNext && int.TryParse(args[i + 1], out int s)) { seed = s; i++; }
                else if (a.Equals("--level", StringComparison.OrdinalIgnoreCase) && hasNext && int.TryParse(args[i + 1], out int l)) { level = l; i++; }
                else if (a.Equals("--db", StringComparison.OrdinalIgnoreCase) && hasNext) { dbPath = args[++i]; }
                else if (a.Equals("--out", StringComparison.OrdinalIgnoreCase) && hasNext) { outDir = args[++i]; }
                else if (a.Equals("--airports", StringComparison.OrdinalIgnoreCase) && hasNext)
                {
                    origins = args[++i].Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                }
                else if (a.Equals("--types", StringComparison.OrdinalIgnoreCase) && hasNext)
                {
                    foreach (var t in args[++i].Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) onlyTypes.Add(t);
                }
            }

            Console.WriteLine($"[RADIUS-COVERAGE] Quadros: {boards} (1 por semana) | Seed: {seed} | Origens: {string.Join(", ", origins)} | Banco: {dbPath ?? "seed temporário"}");

            List<Airport> allAirports;
            List<Runway> allRunways;
            if (dbPath != null)
            {
                if (!File.Exists(dbPath))
                {
                    Console.WriteLine($"[ERRO] Banco não encontrado: {dbPath}");
                    return 1;
                }
                (allAirports, allRunways) = BoardReporter.LoadDatabase(dbPath);
            }
            else
            {
                (allAirports, allRunways) = BoardReporter.LoadSeedData();
            }

            bool simScenery = allAirports.Any(a => a.IsInSimulator);
            if (simScenery)
            {
                allAirports = allAirports.Where(a => a.IsInSimulator).ToList();
            }
            Console.WriteLine($"[RADIUS-COVERAGE] {allAirports.Count:N0} aeroportos{(simScenery ? " (só cenário do simulador, como no app)" : "")}.");

            var byIcao = allAirports.ToDictionary(a => a.ICAO, StringComparer.OrdinalIgnoreCase);
            var runwaysByIcao = allRunways
                .GroupBy(r => r.AirportIdent, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(r => !RunwaySurface.IsUnpaved(r.Surface)).ThenByDescending(r => r.LengthFt).FirstOrDefault(),
                    StringComparer.OrdinalIgnoreCase);

            var catalog = MissionCatalog.Shared;
            IReadOnlySet<string> TagsOf(string icao) => AirportProfileCatalog.Shared.TagsFor(icao);
            var md = new StringBuilder();
            var csv = new StringBuilder("Origem,Tipo,Missoes,DestinosDistintos,Elegiveis,CoberturaPct,Top5Pct,Alem600Pct\n");
            md.AppendLine("# Cobertura de destinos por raio (board-report --radius-coverage)");
            md.AppendLine();
            md.AppendLine($"**Data:** {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC · **Semente:** {seed} · **Quadros:** {boards} (um por semana de carreira) · **Banco:** {(dbPath != null ? Path.GetFileName(dbPath) : "seed")}{(simScenery ? " (cenário do simulador)" : "")}");
            md.AppendLine();
            md.AppendLine("Cobertura = destinos distintos sorteados ÷ destinos que passam no filtro do tipo (tier, país, pista e faixa de distância dos perfis), só para o gerador `standard`. Top-5 = parcela dos sorteios nos 5 destinos mais frequentes.");

            foreach (var icao in origins)
            {
                if (!byIcao.TryGetValue(icao, out var origin))
                {
                    Console.WriteLine($"[AVISO] {icao} não está no banco; pulando.");
                    continue;
                }

                var random = new Random(seed);
                var baseTime = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
                var originTags = MissionBoardCore.AugmentOriginTags(origin, TagsOf(origin.ICAO), null);
                int target = origin.Tier switch { 1 => 200, 2 => 120, 3 => 60, _ => 25 };

                // Caixa de alcance: mesmo cálculo do app (maior faixa entre os tipos elegíveis na origem)
                double maxRangeNm = 500.0;
                foreach (var m in catalog.Missions.Values)
                {
                    if (!m.Enabled || MissionWeighting.OriginWeight(m, origin.Tier, originTags) <= 0.0) continue;
                    foreach (var p in m.Profiles)
                    {
                        if (p.RangeNm.Length > 1 && p.RangeNm[1] > maxRangeNm) maxRangeNm = p.RangeNm[1];
                    }
                }
                double latDelta = maxRangeNm / 60.0;
                double lonDelta = maxRangeNm / (60.0 * Math.Max(0.01, Math.Cos(origin.Latitude * Math.PI / 180.0)));
                var inBox = allAirports.Where(a =>
                        a.Latitude >= origin.Latitude - latDelta && a.Latitude <= origin.Latitude + latDelta
                        && (lonDelta >= 180.0 || (a.Longitude >= origin.Longitude - lonDelta && a.Longitude <= origin.Longitude + lonDelta)))
                    .ToList();
                var fullCandidates = inBox.Select(a => new AirportCandidate(a, runwaysByIcao.GetValueOrDefault(a.ICAO))).ToList();
                var originRunway = runwaysByIcao.GetValueOrDefault(origin.ICAO);

                Console.WriteLine($"[RADIUS-COVERAGE] {origin.ICAO} (tier {origin.Tier}): raio {maxRangeNm:F0} NM, {inBox.Count:N0} aeroportos na caixa, {target} missões por quadro.");

                var agg = new Dictionary<string, TypeAgg>(StringComparer.OrdinalIgnoreCase);
                for (int b = 0; b < boards; b++)
                {
                    var week = baseTime.AddDays(7 * b);
                    var limited = MissionGenerator.LimitCandidates(origin, inBox, random);
                    var candidates = limited.Select(a => new AirportCandidate(a, runwaysByIcao.GetValueOrDefault(a.ICAO))).ToList();
                    var board = MissionBoardCore.GenerateBoard(
                        origin, candidates, originTags, TagsOf, catalog, random, week, target,
                        1.0, null, null, null, originRunway,
                        seasonDate: week, pilotLevel: level);

                    foreach (var m in board)
                    {
                        string type = m.SubId ?? "unknown";
                        if (onlyTypes.Count > 0 && !onlyTypes.Contains(type)) continue;
                        if (!agg.TryGetValue(type, out var t)) agg[type] = t = new TypeAgg();
                        t.Missions++;
                        if (string.IsNullOrEmpty(m.DestinationICAO) || string.Equals(m.DestinationICAO, origin.ICAO, StringComparison.OrdinalIgnoreCase)) continue;
                        t.Hits[m.DestinationICAO] = t.Hits.GetValueOrDefault(m.DestinationICAO) + 1;
                        if (m.DistanceNM > MissionGenerator.NearCandidateRadiusNm) t.FarMissions++;
                    }
                }

                // Destinos elegíveis por tipo (sem o corte de candidatos), só para o gerador padrão
                foreach (var (type, t) in agg)
                {
                    var def = catalog.Get(type);
                    if (def == null || !string.Equals(def.Generator, "standard", StringComparison.OrdinalIgnoreCase) || def.Destination == null) continue;
                    var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var profile in def.Profiles)
                    {
                        foreach (var c in MissionBoardCore.FilterCandidates(origin, def, profile, fullCandidates, TagsOf))
                        {
                            if (!string.Equals(c.Airport.ICAO, origin.ICAO, StringComparison.OrdinalIgnoreCase)) set.Add(c.Airport.ICAO);
                        }
                    }
                    t.Eligible = set;
                }

                md.AppendLine();
                md.AppendLine($"## {origin.ICAO} — {origin.Name} (tier {origin.Tier})");
                md.AppendLine();
                md.AppendLine("| Tipo | Missões | Destinos distintos | Elegíveis | Cobertura | Top-5 | Além de 600 NM |");
                md.AppendLine("|---|---:|---:|---:|---:|---:|---:|");

                foreach (var (type, t) in agg.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                {
                    int ext = t.Hits.Values.Sum();
                    int distinct = t.Hits.Count;
                    int top5 = t.Hits.Values.OrderByDescending(v => v).Take(5).Sum();
                    double top5Pct = ext > 0 ? top5 * 100.0 / ext : 0;
                    double farPct = ext > 0 ? t.FarMissions * 100.0 / ext : 0;
                    int? eligible = t.Eligible?.Count;
                    double? coverage = eligible > 0 ? t.Eligible!.Count(t.Hits.ContainsKey) * 100.0 / eligible.Value : null;

                    md.AppendLine($"| `{type}` | {t.Missions} | {distinct} | {(eligible?.ToString() ?? "—")} | {(coverage.HasValue ? $"{coverage:F0}%" : "—")} | {top5Pct:F0}% | {farPct:F0}% |");
                    csv.AppendLine(string.Join(",", origin.ICAO, type, t.Missions, distinct, eligible?.ToString() ?? "",
                        coverage?.ToString("F1", CultureInfo.InvariantCulture) ?? "",
                        top5Pct.ToString("F1", CultureInfo.InvariantCulture), farPct.ToString("F1", CultureInfo.InvariantCulture)));
                }
            }

            Directory.CreateDirectory(outDir);
            string mdPath = Path.Combine(outDir, "radius-coverage.md");
            File.WriteAllText(mdPath, md.ToString(), Encoding.UTF8);
            File.WriteAllText(Path.Combine(outDir, "radius_coverage.csv"), csv.ToString(), Encoding.UTF8);
            Console.WriteLine($"[RADIUS-COVERAGE] Relatório em {mdPath}");
            return 0;
        }
    }
}
