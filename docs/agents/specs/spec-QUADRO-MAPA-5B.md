# Spec QUADRO-MAPA-5B — Mapa radar no centro do quadro: pontos e linhas, clique no aeródromo filtra a lista

> Pedido do usuário (2026-11-29), protótipo "AeroDispatch EFB" como referência (não precisa ficar igual). 2ª de 2 tarefas: **depende da QUADRO-MAPA-5A** (3 colunas, cartões, ordenação). Substitui no mapa do quadro tudo o que a QUADRO-MAPA-2 desenhava (pinos, bolhas, leque, hover, modal, prévias). Decisões em `docs/plans/quadro-mapa.md` § 4, itens 10 e 11.

## 0. Antes de começar
- Branch `feat/quadro-mapa-5b` saindo do `feat/quadro-mapa-5a` (com a 5A commitada). `git status` limpo; alteração que não é sua → **PARE e pergunte**.
- `MainViewModel.cs` é arquivo quente: leia inteiro antes de editar e mexa **só** no que a § 4.2 manda. Os números de linha do `FlightMapControl.xaml.cs` abaixo valem para o estado do `feat/quadro-mapa-2` (a 5A não mexe nele).

## 1. Objetivo
O mapa do quadro passa a ser um radar limpo: cada aeródromo de destino é um ponto pequeno com o ICAO (e o número de missões quando houver mais de uma), linhas finas da origem a cada destino, a rota selecionada em destaque (como hoje) e as do lote em verde; clicar num aeródromo filtra a lista (clicar de novo ou no "✕" tira o filtro). Sem hover, sem pinos, sem leque, sem modal.

## 2. Decisões que valem
**Do usuário (2026-11-29):** mapa limpo, sem poluição visual; layout e estilo do protótipo; sem linha tracejada de missão local; o mapa é a coluna mais larga.
**Do Claude:**
1. O mapa mostra as missões com todos os filtros **menos** o do aeródromo (assim os outros aeródromos continuam clicáveis) e o lote é contado sobre esse mesmo conjunto (clicar num aeródromo não tira do lote as missões de outros destinos).
2. Rótulos que se sobrepõem são escondidos por prioridade (origem > destino da selecionada > aeródromo filtrado > mais missões); os pontos sempre aparecem.
3. Linha por **destino** (não por missão), para não empilhar linhas iguais. Missão local não tem linha.
4. Linhas do lote contínuas (sem tracejado); missão local sem escala não tem linha.
5. Sem círculo de alcance, células de tempo, QNH e METAR bruto (dados que o app não tem; ficam para depois).

## 3. Fatos já levantados (não redescobrir)
- Só o quadro liga `MissionsSource`. `BriefingView`, `FlightLogsView`, `DebugWindow` e `DebugOverlayWindow` usam o mesmo controle sem missões e **não podem mudar de comportamento**.
- Todas as missões do quadro saem do aeroporto atual. `OriginIcao` = `CurrentAirportICAO`; o avião (`_aircraftMarker`, `ZIndex` 200) fica em cima do aeroporto atual. Missão local: `DestinationICAO` = origem e `DestLat/DestLon` = origem.
- `MissionDisplayItem` (não mexer): `DestinationICAO`, `DestLat`, `DestLon`, `IsSelectedForBatch` (notifica), `Mission`.
- `MainViewModel.cs` (estado depois da 5A): `ApplyMissionFilters` aplica elegibilidade, categoria, busca, raio e carga compatível em `query`, depois ordena (`MissionBoardSort.Apply`) e preenche `FilteredMissions`; `UpdateBatchCount` usa `FilteredMissions` em `SelectedBatchCount = FilteredMissions.Count(...)` e em `foreach (var missionItem in FilteredMissions.Where(m => m.IsSelectedForBatch))`; `AcceptSelectedMissionsAsync` usa `var itemsToAccept = FilteredMissions.Where(m => m.IsSelectedForBatch).ToList();`; `ToggleSelectAllBatch` usa `FilteredMissions` (fica assim: marca os visíveis); `ResetFilters` zera categoria, busca, raio e carga.
- `FlightMapControl.xaml.cs` (2.755 linhas):
  - Campos l. 34–42: `_missionClusterMarkers`, `_expandedFanCenter`, `_suppressNextMapClick`, `_cachedPlacements`, `_subscribedMissionItems`, `_rebuildPlacementsPending`, `_detailModalMission`, `_hoverPreviewRoutes`, `_batchMissionRoutes`. DPs do quadro: `ToggleBatchCommand`, `OriginWeatherText`, `AutoFrameOnRouteChange`.
  - `InitMap` l. 142 (`Unloaded += … HideAllPopupsImmediate` l. 165), `MainMap_OnMapZoomChanged` l. 175, `FrameSelectedMission` l. 195 (usa `_cachedPlacements`), `OnIcaoChanged` l. 266, `OnMissionsSourceChanged` l. 689, `Missions_CollectionChanged` l. 711 (junta alterações num `Dispatcher.BeginInvoke`), `OnSelectedMissionChanged` l. 724, `OnOriginWeatherTextChanged` l. 750.
  - Região `#region Clustering Dinâmico de Missões no Mapa` l. 1185–2421: `GetActiveOriginPoint`, `RebuildMissionPlacements`, `MissionItem_PropertyChanged`, `UpdateMissionClusters`, `RenderMissionFan`, `GlyphFor`, `ResolvePinVisual`, `GetAnchorTopLeftOnMap`, `ShowQuickTooltip`, `HideQuickTooltip`, `ShowMissionDetailModal`, `RefreshOpenDetailModal`, `PositionPopupNearAnchor`, `HideDetailModalImmediate`, `HideAllPopupsImmediate`, `ClearHoverPreviewRoutes`, `DrawHoverPreviewRoute`, `UpdateBatchRoutes`, `BuildRoutePreviewPoints`, `SmoothArcs`, `GenerateLocalLoopPoints`, `BuildQuickTooltipContent`, `BuildMissionDetailContent`, `MainMap_BackgroundMouseDown`, `SelectMissionFromMap`, `GetMissionCoords`.
  - `GenerateGreatCircleArc(start, end, segments)` (l. 2429) é público e fica.
  - **Clique (armadilha já corrigida, não regredir):** o GMap captura o mouse no `MouseLeftButtonDown` para arrastar; clique em marcador é tratado no `MouseLeftButtonDown` com `e.Handled = true` e `_suppressNextMapClick = true` (nunca `MouseLeftButtonUp`, nunca `Button` dentro do mapa).
- `FlightMapControl.xaml`: `MissionQuickTooltipPopup`, `MissionDetailPopup`, `MissionLegendBorder` (legenda, só no quadro), `BtnFitSelection` (⊡, só no quadro).
- `BriefingLegPlanner.ReadStops(mission)` dá as escalas.

## 4. Arquivos e contrato

### 4.1 Criar `src/FlightCareer.Domain/Missions/MissionRadarLayout.cs` (puro)
```csharp
namespace FlightCareer.Domain.Missions;

public sealed record RadarMissionInput(object Key, string? DestinationIcao, double Lat, double Lon);
public sealed record RadarAirport(string Icao, double Lat, double Lon, int MissionCount, bool IsOrigin);
public sealed record LabelBox(int Index, double X, double Y, double Width, double Height, long Priority);

public static class MissionRadarLayout
{
    public static string NormalizeIcao(string? icao);   // null → ""; Trim + ToUpperInvariant
    public static IReadOnlyList<RadarAirport> Airports(IReadOnlyList<RadarMissionInput>? inputs, string? originIcao);
    public static long LabelPriority(bool isOrigin, bool isSelectedDestination, bool isFiltered, int missionCount);
    public static IReadOnlySet<int> VisibleLabels(IReadOnlyList<LabelBox>? boxes);
}
```
- `Airports`: nulo/vazio → vazio; ignora ICAO normalizado vazio ou `Lat == 0 && Lon == 0`; agrupa por ICAO normalizado; posição = 1ª entrada do grupo; `MissionCount` = entradas do grupo; `IsOrigin` = ICAO == `NormalizeIcao(originIcao)` (origem vazia → false); ordem ordinal do ICAO.
- `LabelPriority` = `(isOrigin ? 3_000_000 : 0) + (isSelectedDestination ? 2_000_000 : 0) + (isFiltered ? 1_000_000 : 0) + missionCount`.
- `VisibleLabels`: percorre por `Priority` decrescente (empate: menor `Index` primeiro); aceita a caixa se não tiver interseção de área > 0 com nenhuma já aceita (encostar na borda não é colisão); devolve os `Index` aceitos. Nulo → vazio.

### 4.2 `MainViewModel.cs` (arquivo quente; só isto)
1. `public ObservableCollection<MissionDisplayItem> MapMissions { get; } = new();` junto de `FilteredMissions`.
2. `[ObservableProperty] private string _mapAirportFilterIcao = string.Empty;` + `partial void OnMapAirportFilterIcaoChanged(string value) => ApplyMissionFilters();` + `ClearMapAirportFilterCommand` (`RelayCommand` que faz `MapAirportFilterIcao = string.Empty`), no padrão dos outros comandos do arquivo.
3. Em `ApplyMissionFilters`, logo depois do filtro "4. Carga Compatível" e antes da ordenação: `var mapItems = query.ToList();` → preencher `MapMissions` (Clear + Add, ordem de `mapItems`). Depois: `string mapFilter = MissionRadarLayout.NormalizeIcao(MapAirportFilterIcao); bool mapFilterInvalid = mapFilter.Length > 0 && !mapItems.Any(m => MissionRadarLayout.NormalizeIcao(m.DestinationICAO) == mapFilter);` e a ordenação passa a receber `mapFilter.Length > 0 && !mapFilterInvalid ? mapItems.Where(m => MissionRadarLayout.NormalizeIcao(m.DestinationICAO) == mapFilter) : mapItems`. No **fim** do método: `if (mapFilterInvalid) MapAirportFilterIcao = string.Empty;` (filtro de um aeródromo que sumiu do quadro se desfaz sozinho).
4. Lote sobre o conjunto do mapa: em `UpdateBatchCount`, trocar `FilteredMissions` por `MapMissions` nas duas linhas citadas na § 3; em `AcceptSelectedMissionsAsync`, idem na linha `itemsToAccept`. `ToggleSelectAllBatch` continua com `FilteredMissions`.
5. `ResetFilters`: acrescentar `MapAirportFilterIcao = string.Empty;`.

### 4.3 `MissionsView.xaml`
- No `FlightMapControl`: `MissionsSource="{Binding MapMissions}"`; acrescentar `FilterAirportIcao="{Binding MapAirportFilterIcao, Mode=TwoWay}"`; **apagar** `ToggleBatchCommand="…"` e `OriginWeatherText="…"`. O resto igual.
- No cabeçalho da coluna da lista (5A), abaixo da linha "Base … no lote": chip visível só com `MapAirportFilterIcao` não vazio (`DataTrigger` `Value=""` → `Collapsed`): `Border` Background `#2D220D`, BorderBrush `#FFB300` 1, CornerRadius 4, Padding 6,2, `Cursor` Hand, com "Filtro do mapa: " + `MapAirportFilterIcao` (mono Bold) + " ✕" (Inter 11, `#FFB300`); clique executa `ClearMapAirportFilterCommand` (`InputBindings` com `MouseBinding MouseAction="LeftClick"`).

### 4.4 `FlightMapControl` (só a região do quadro e o que a § 3 lista do quadro)
1. **DPs:** apagar `ToggleBatchCommand` e `OriginWeatherText` (registro, propriedade, callback). Criar `FilterAirportIcao` (`string`, padrão `""`, `FrameworkPropertyMetadataOptions.BindsTwoWayByDefault`, callback → `UpdateRadarLayer()` se `MissionsSource != null`).
2. **Campos:** `_missionClusterMarkers` → `_radarMarkers`; `_cachedPlacements` → `private IReadOnlyList<RadarAirport> _radarAirports = Array.Empty<RadarAirport>();`; apagar `_expandedFanCenter`, `_detailModalMission`, `_hoverPreviewRoutes`.
3. **`RebuildMissionPlacements` → `RebuildRadarAirports`:** mesma troca de assinaturas `PropertyChanged`; entrada `new RadarMissionInput(mdi, mdi.DestinationICAO, mdi.DestLat, mdi.DestLon)`; `_radarAirports = MissionRadarLayout.Airports(inputs, OriginIcao)`; depois `UpdateRadarLayer()` e `UpdateBatchRoutes()`.
4. **`MissionItem_PropertyChanged`:** só `IsSelectedForBatch` → `UpdateBatchRoutes()`.
5. **Callbacks:** `OnMissionsSourceChanged` e `Missions_CollectionChanged` chamam `RebuildRadarAirports()` (sem leque nem popups; manter a visibilidade de `BtnFitSelection` e da legenda e o `Dispatcher.BeginInvoke` que junta alterações). `OnSelectedMissionChanged`: parte da rota igual; depois `if (MissionsSource != null) UpdateRadarLayer();` (sem `RefreshOpenDetailModal`). `MainMap_OnMapZoomChanged`: `UpdateRadarLayer();`. `OnIcaoChanged`: acrescentar no fim do `if` `if (map.MissionsSource != null) map.RebuildRadarAirports();`. `InitMap`: apagar a linha do `Unloaded`. `FrameSelectedMission`: usar `GetMissionCoords(SelectedMission)` no lugar de `_cachedPlacements`.
6. **`UpdateMissionClusters` → `UpdateRadarLayer`** (reescrever):
   - Remover os `_radarMarkers` do mapa. Sem aeródromos ou sem origem (`GetActiveOriginPoint()` nulo) → sair.
   - `filter = MissionRadarLayout.NormalizeIcao(FilterAirportIcao)`; `selectedDest` = ICAO normalizado de `(SelectedMission as MissionDisplayItem)?.DestinationICAO`.
   - **Linhas finas:** para cada aeródromo com `IsOrigin == false`, `GMapRoute(GenerateGreatCircleArc(origem, aeródromo, 16))` com `Path` Stroke `#3394A3B8`, StrokeThickness 1, sem tracejado, `IsHitTestVisible = false`, `ZIndex` 80; se for o filtrado, Stroke `#9922D3EE` e espessura 1,6.
   - **Rótulos:** para cada aeródromo, texto = ICAO e, se `MissionCount > 1`, um 2º `Run` " " + contagem; medir o `TextBlock` (`Measure(new Size(double.PositiveInfinity, double.PositiveInfinity))`); caixa `LabelBox(i, x + 9, y - 8, largura, 16, LabelPriority(...))` com x/y de `MainMap.FromLatLngToLocal`; `visible = MissionRadarLayout.VisibleLabels(caixas)`.
   - **Marcador** (um `GMapMarker` por aeródromo, `Offset` (0,0)): `Shape` = `Canvas` 0×0 com:
     - halo (só origem, destino da selecionada e filtrado): `Ellipse` 22×22 em (−11,−11), Stroke da cor do ponto com 45 % (`#73F59E0B` origem, `#7322D3EE` selecionado/filtrado), espessura 1,2, sem preenchimento;
     - ponto: origem 11 px `#F59E0B` borda `#FEF3C7`; destino da selecionada ou filtrado 11 px `#22D3EE` borda `#FFFFFF`; demais 8 px `#64748B` borda `#0F172A`; borda 1,5; centralizado em (0,0);
     - área de clique: `Ellipse` 18×18 em (−9,−9) com `Fill = Brushes.Transparent`;
     - rótulo (se o índice estiver em `visible`) em (9,−8): ICAO em `JetBrains Mono, Consolas, monospace` — origem Bold 10,5 `#FBBF24`; selecionado/filtrado Bold 10,5 `#22D3EE`; demais 9,5 `#94A3B8` — e a contagem em 9, `#64748B`.
     - `Cursor = Cursors.Hand`; **sem `ToolTip`, sem `MouseEnter`/`MouseLeave`**.
     - `MouseLeftButtonDown` no `Canvas`: `e.Handled = true; _suppressNextMapClick = true;` se `e.ClickCount > 1`, sair; senão `FilterAirportIcao = filter == ap.Icao ? "" : ap.Icao;`. **Não mexer em zoom nem posição.**
     - `ZIndex`: 150; selecionado/filtrado 152; origem 205 (acima do avião, para ser clicável).
7. **`UpdateBatchRoutes`:** percorrer `MissionsSource.OfType<MissionDisplayItem>().Where(m => m.IsSelectedForBatch)`; pontos de `BuildBatchRoutePoints(mdi)` (substitui `BuildRoutePreviewPoints`): origem = `GetActiveOriginPoint()`; com escalas (`BriefingLegPlanner.ReadStops`) → origem + escalas + (origem se `MissionPinLayout.IsLocal(mdi.Mission)`, senão destino), por `SmoothArcs`; sem escalas e não local com destino ≠ (0,0) → `SmoothArcs([origem, destino])`; local sem escalas → nenhuma linha. Stroke `#8C10B981`, espessura 2, **contínuo**, `IsHitTestVisible = false`, `ZIndex` 88.
8. **`MainMap_BackgroundMouseDown`:** só a lógica do `_suppressNextMapClick` (clique no fundo não faz mais nada).
9. **Apagar** (`.cs`): `RenderMissionFan`, `GlyphFor`, `ResolvePinVisual`, `GetAnchorTopLeftOnMap`, `ShowQuickTooltip`, `HideQuickTooltip`, `ShowMissionDetailModal`, `RefreshOpenDetailModal`, `PositionPopupNearAnchor`, `HideDetailModalImmediate`, `HideAllPopupsImmediate`, `ClearHoverPreviewRoutes`, `DrawHoverPreviewRoute`, `BuildRoutePreviewPoints`, `GenerateLocalLoopPoints`, `BuildQuickTooltipContent`, `BuildMissionDetailContent`, `SelectMissionFromMap`, `OnOriginWeatherTextChanged`. Manter `GetActiveOriginPoint`, `SmoothArcs`, `GetMissionCoords`, `GenerateGreatCircleArc`.
10. **XAML:** apagar `MissionQuickTooltipPopup` e `MissionDetailPopup`. Legenda (`MissionLegendBorder`), 4 itens: `●` `#F59E0B` "Pátio atual"; `●` `#64748B` "Destino com contrato"; `—` `#00E5FF` "Rota selecionada"; `—` `#10B981` "No voo".

### 4.5 Fora do escopo
`UpdateDestinationRoute`, `UpdateContractVisuals`, `UpdateMultiLegRoute`, `ApplyCombinedFraming`, `UpdateAircraftPosition`, `UpdateAirportMarkers`, `UpdateRecordedPath`, os cartões e o painel direito, `MissionDisplayItem`, `MissionPinLayout`/`MissionPinFan` e seus testes (sem uso na UI depois disto; a limpeza é outra tarefa, depois de o visual ser aprovado), briefing, HUD, catálogos, `missions_golden.json`.

## 5. Testes (`src/FlightCareer.Tests/Missions/MissionRadarLayoutTests.cs`)
- `Airports_AgrupaPorDestino_ContaMissoes`: "SBJD", " sbjd", "SBMT" → SBJD com 2, SBMT com 1.
- `Airports_MarcaOrigem`: origem " sbsj " → SBSJ `IsOrigin` true, SBJD false; origem `null` → todos false.
- `Airports_IgnoraSemIcaoOuSemCoordenada`: "", `null`, (0,0) fora; nulo/vazio → vazio.
- `Airports_PosicaoDaPrimeiraEntrada` e `Airports_OrdemPorIcao` (SBSP, SBGR, SBJD → SBGR, SBJD, SBSP).
- `LabelPriority_OrigemSelecionadoFiltradoContagem`: (origem,1) > (selecionado,50) > (filtrado,50) > (nada,50) > (nada,3).
- `VisibleLabels_SemColisao_TodosVisiveis`.
- `VisibleLabels_Colisao_FicaMaiorPrioridade`: duas caixas sobrepostas com prioridade 5 e 10 → só a de 10.
- `VisibleLabels_EmpatePrioridade_MenorIndice`.
- `VisibleLabels_EncostarNaBorda_NaoColide`: (0,0,10,10) e (10,0,10,10) → as duas.
- `VisibleLabels_Nulo_Vazio`.

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 % (saída filtrada).
2. `missions_golden.json` igual.
3. Relatório com `git diff --stat` e a lista de métodos criados, alterados e apagados no `FlightMapControl.xaml.cs`; diff do `MainViewModel.cs` colado (só a § 4.2).
4. `grep -rn "MissionDetail\|MissionQuickTooltip\|_detailModalMission\|GenerateLocalLoopPoints\|HoverPreview\|OriginWeatherText\|_expandedFanCenter\|_cachedPlacements\|HideAllPopupsImmediate\|GlyphFor\|RenderMissionFan\|ToggleBatchCommand=" src/FlightCareer.UI` sem resultado.
5. Lista para o usuário conferir na tela: pontos pequenos com ICAO (e número quando > 1), origem em âmbar; rótulos não se sobrepõem ao afastar o zoom; linhas finas da origem a cada destino; rota selecionada em destaque como antes; lote em verde contínuo, sem linha para missão local; passar o mouse não mostra nada; clicar num aeródromo filtra a lista e mostra "Filtro do mapa: XXXX ✕" (clicar de novo ou no ✕ tira); com o filtro ligado, o lote não perde missões de outros destinos; LIMPAR também tira o filtro do mapa; briefing, histórico de voos e janelas de depuração com o mapa igual a antes.
6. Relatório declara: visual não conferido na tela; nada testado no MSFS.
7. `docs/CHANGELOG.md`: `## 2026-11-29 - Mapa radar no quadro com filtro por aeródromo (QUADRO-MAPA-5B) (Gemini)`; `docs/sistemas/missoes-quadro.md`: reescrever o parágrafo "Mapa do quadro (2026-11-29)" com o estado novo (radar via `MissionRadarLayout`, filtro por aeródromo no VM, lote sobre `MapMissions`, sem pinos/hover/modal; `MissionPinLayout`/`MissionPinFan` sem uso na UI).
8. Relatório `docs/reviews/QUADRO-MAPA-5B-relatorio.md` com a checklist de `docs/agents/ORQUESTRACAO.md` item a item.
9. Um commit: `feat(missions): mapa radar no quadro com filtro por aeródromo (QUADRO-MAPA-5B)`. `git add` só dos arquivos da tarefa.
