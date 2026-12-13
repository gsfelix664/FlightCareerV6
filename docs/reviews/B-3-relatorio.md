# B-3 — METAR emprestado da estação realmente mais próxima

**Branch:** fix/b3-metar-proximo · **Commit:** commit único desta entrega · **Data:** 2026-12-13

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Weather/NearestStationSearch.cs` com `GeoPoint`, `SearchBox.ToQuery()`, agrupamento `Cluster` (span ≤ 4°), geração de caixas `BuildBoxes` (com ajuste por `cos(lat)` na borda polar da caixa e divisão ao cruzar ±180°) e `FindNearest` (limite de 200 NM, desempate ordinal).
- Atualizar `src/FlightCareer.UI/Services/MetarService.cs` para extrair `FetchFromNoaaAsync` (HTTP 204 completo, corte em 400 registros = incompleto), buscar áreas em duas etapas (60 NM e 200 NM) sequencialmente respeitando `CancellationToken`, filtrar candidatas dentro do TTL de 10 min, corrigir validação de coordenadas para Equador/Greenwich e manter `_noStationCache` de 10 min para aeródromos sem estação em 200 NM.
- Adicionar `ApplyMetarUnavailable()` e atualizar `WeatherTooltip` em `src/FlightCareer.UI/ViewModels/MissionDisplayItem.cs`, conectando apenas os dois `else` especificados em `src/FlightCareer.UI/ViewModels/MainViewModel.cs`.
- Criar testes unitários puros em `src/FlightCareer.Tests/Weather/NearestStationSearchTests.cs`, executar build e testes filtrados, atualizar `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md` e commitar em um único commit.

## O que foi feito
- [NearestStationSearch.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Domain/Weather/NearestStationSearch.cs): implementação pura de `GeoPoint`, `SearchBox` (`ToQuery` em `InvariantCulture` com até 3 casas decimais e normalização de `-0`) e `NearestStationSearch` (`NearRadiusNm = 60`, `MaxDistanceNm = 200`, `MaxClusterSpanDeg = 4`, `ApiResultLimit = 400`, `Cluster`, `BuildBoxes`, `FindNearest`).
- [MetarService.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/Services/MetarService.cs): método comum `FetchFromNoaaAsync`, `_noStationCache` (10 min), etapas de busca por área 60 NM → 200 NM em `ResolveNearestReportingStationsAsync` com `AsNoTracking()` e `CancellationToken`, validação de coordenadas corrigida (`||` em vez de `&&`), filtro de TTL nas candidatas, proteção contra gravar empréstimo/negativo quando `ids` ou área falham/truncam e remoção de `CalculateDistanceNm`.
- [MissionDisplayItem.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/ViewModels/MissionDisplayItem.cs): `WeatherTooltip` passa a retornar `WeatherSummary` quando `RawMetar` está vazio e novo método `ApplyMetarUnavailable()`.
- [MainViewModel.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/ViewModels/MainViewModel.cs): chamadas a `ApplyMetarUnavailable()` apenas nos dois pontos solicitados (`OnSelectedMissionItemChanged` e `FetchRealMetarsForMissionsAsync`).
- [NearestStationSearchTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Tests/Weather/NearestStationSearchTests.cs): 16 casos de teste unitário (incluindo `Theory` de 8 combinações latitude × raio), sem requisições reais à NOAA.
- [missoes-quadro.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/sistemas/missoes-quadro.md) e [CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/CHANGELOG.md): documentação atualizada conforme o escopo.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros (incluindo `FlightCareer.UI`) — verificado após última edição de código.
- [x] `dotnet test src/FlightCareer.Tests` 100 % — 2.060 aprovados, 0 falhas, 0 ignorados.
- [x] `missions_golden.json` igual — não modificado (`git status`).
- [x] Nenhuma requisição real à NOAA nos testes — todos os testes em `NearestStationSearchTests` são puramente em memória.
- [x] Relatório declara o que não foi conferido/testado — ver seção "Não testado".
- [x] CHANGELOG atualizado com o título pedido e commit único na branch `fix/b3-metar-proximo` sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx`: 0 erros, 0 avisos novos nos arquivos da tarefa (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --filter "FullyQualifiedName~NearestStationSearchTests"`: 16 aprovados, 0 falhas (`FindNearest_EscolheAMaisProxima`, `FindNearest_AlemDoLimite_RetornaNull`, `FindNearest_CruzaAntimeridiano`, `FindNearest_Empate_DesempataPorIcaoOrdinal`, `Cluster_SeparaRegioesDistantes`, `BuildBoxes_ContemOCirculo` [8 casos], `BuildBoxes_Antimeridiano_DivideEmDuas`, `BuildBoxes_PertoDoPolo`, `ToQuery_UsaPonto`).
- `dotnet test src/FlightCareer.Tests`: 2.060 aprovados, 0 falhas, 0 ignorados (`ALL_TESTS_EXIT=0`).

## Não testado
- Não conferido na tela do aplicativo (`MissionDisplayItem.ApplyMetarUnavailable` e `WeatherTooltip` no WPF).
- Não testado com requisições ao vivo na API da NOAA (`MetarService`).
- Não testado no MSFS.

## Dúvidas e decisões para o revisor
- Nenhuma.
