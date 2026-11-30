# QUADRO-MAPA-5C — Mapa radar no centro do quadro: pontos e linhas; clique no aeródromo filtra destino, escala e bate e volta

**Branch:** `feat/quadro-mapa-5c` · **Commit:** `feat(missions): mapa radar no quadro com filtro por destino e escala (QUADRO-MAPA-5C)` · **Data:** 2026-11-29

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Missions/MissionRadarLayout.cs` (lógica pura: `NormalizeIcao`, `AirportsOf`, `WorstCategory`, `Airports`, `LabelPriority`, `VisibleLabels`) e os 16 testes unitários em `src/FlightCareer.Tests/Missions/MissionRadarLayoutTests.cs`.
- Editar `src/FlightCareer.UI/ViewModels/MainViewModel.cs` estritamente conforme § 4.2 (`MapMissions`, `MapAirportFilterIcao`, `ClearMapAirportFilterCommand`, filtro por aeródromo tocado em `ApplyMissionFilters` com limpeza automática quando inválido, lote sobre `MapMissions` em `UpdateBatchCount`/`AcceptSelectedMissionsAsync`, e limpeza em `ResetFilters`).
- Editar `src/FlightCareer.UI/Views/MissionsView.xaml` conforme § 4.3 (chip `Filtro do mapa: XXXX ✕`, bindings `MissionsSource="{Binding MapMissions}"`, `FilterAirportIcao`, `RangeRingNm` sem `ToggleBatchCommand`/`OriginWeatherText`, `ELEV DEST` na barra da rota e cartão `QNH ORIGEM`/`VENTO ORIGEM`).
- Reescrever a camada do quadro em `src/FlightCareer.UI/Utils/FlightMapControl.xaml` e `FlightMapControl.xaml.cs` conforme § 4.4 (mapa radar com círculo de alcance, linhas finas, pontos/rótulos sem colisão por prioridade, anéis IFR/MVFR, clique filtrando sem mover câmera, rotas do lote contínuas sem linha local sem escalas, legenda em 2 linhas e remoção dos popups/leque/hover), sem tocar em § 4.5.
- Validar build, testes, grep de símbolos removidos e `missions_golden.json`, atualizar `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md` e gerar commit único.

## O que foi feito
- `src/FlightCareer.Domain/Missions/MissionRadarLayout.cs`: criados `RadarStop`, `RadarMissionInput`, `RadarAirport`, `LabelBox` e `MissionRadarLayout` (`NormalizeIcao`, `AirportsOf`, `WorstCategory`, `Airports`, `LabelPriority`, `VisibleLabels`).
- `src/FlightCareer.Tests/Missions/MissionRadarLayoutTests.cs`: criados os 16 testes xUnit especificados na § 5.
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: aplicadas somente as 5 alterações da § 4.2 (diff completo colado abaixo).
- `src/FlightCareer.UI/Views/MissionsView.xaml`: adicionados chip `Filtro do mapa: XXXX ✕` abaixo da linha `"Base … no lote"`, `ELEV DEST` na barra da rota e cartão `QNH ORIGEM` / `VENTO ORIGEM` no canto superior direito do mapa (`Margin="10,46,10,0"`, `IsHitTestVisible="False"`); atualizado `FlightMapControl` com `MissionsSource="{Binding MapMissions}"`, `FilterAirportIcao` (TwoWay) e `RangeRingNm`, removendo `ToggleBatchCommand` e `OriginWeatherText`.
- `src/FlightCareer.UI/Utils/FlightMapControl.xaml`: removidos `MissionQuickTooltipPopup` e `MissionDetailPopup`; legenda `MissionLegendBorder` atualizada para 2 linhas.
- `src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs`:
  - **Métodos criados:** `OnFilterAirportIcaoChanged`, `OnRangeRingNmChanged`, `ScheduleRadarRebuild`, `RebuildRadarAirports`, `UpdateRadarLayer`, `BuildBatchRoutePoints`.
  - **Métodos alterados:** `InitMap`, `MainMap_OnMapZoomChanged`, `FrameSelectedMission`, `OnAircraftPosChanged`, `OnOriginChanged`, `OnIcaoChanged`, `OnMissionsSourceChanged`, `Missions_CollectionChanged`, `OnSelectedMissionChanged`, `MissionItem_PropertyChanged`, `UpdateBatchRoutes`, `MainMap_BackgroundMouseDown`.
  - **Métodos apagados:** `RebuildMissionPlacements` (substituído por `RebuildRadarAirports`), `UpdateMissionClusters` (substituído por `UpdateRadarLayer`), `RenderMissionFan`, `GlyphFor`, `ResolvePinVisual`, `GetAnchorTopLeftOnMap`, `ShowQuickTooltip`, `HideQuickTooltip`, `ShowMissionDetailModal`, `RefreshOpenDetailModal`, `PositionPopupNearAnchor`, `HideDetailModalImmediate`, `HideAllPopupsImmediate`, `ClearHoverPreviewRoutes`, `DrawHoverPreviewRoute`, `BuildRoutePreviewPoints`, `GenerateLocalLoopPoints`, `BuildQuickTooltipContent`, `BuildMissionDetailContent`, `SelectMissionFromMap`, `OnOriginWeatherTextChanged`.
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: atualizados com o estado novo do mapa do quadro.

### `git diff --stat` (código alterado antes de docs)
```text
 src/FlightCareer.UI/Utils/FlightMapControl.xaml    |   74 +-
 src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs | 1282 ++++----------------
 src/FlightCareer.UI/ViewModels/MainViewModel.cs    |   31 +-
 src/FlightCareer.UI/Views/MissionsView.xaml        |   45 +-
 4 files changed, 313 insertions(+), 1119 deletions(-)
```
(Além dos 2 arquivos novos `MissionRadarLayout.cs` e `MissionRadarLayoutTests.cs` e das atualizações em `docs/sistemas/missoes-quadro.md`, `docs/CHANGELOG.md` e este relatório.)

## Diff de `MainViewModel.cs`
```diff
diff --git a/src/FlightCareer.UI/ViewModels/MainViewModel.cs b/src/FlightCareer.UI/ViewModels/MainViewModel.cs
index 087a08b..9f9ac3e 100644
--- a/src/FlightCareer.UI/ViewModels/MainViewModel.cs
+++ b/src/FlightCareer.UI/ViewModels/MainViewModel.cs
@@ -71,6 +71,7 @@ namespace FlightCareer.UI.ViewModels
         [ObservableProperty] private string _searchQuery = string.Empty;
         [ObservableProperty] private double _maxDistanceFilter = 1000.0;
         [ObservableProperty] private bool _filterOnlyCompatiblePayload = false;
+        [ObservableProperty] private string _mapAirportFilterIcao = string.Empty;
         [ObservableProperty] private bool _hasFilteredMissions = true;
         [ObservableProperty] private int _selectedBatchCount = 0;
         [ObservableProperty] private MissionSortOption _selectedSortOption = MissionSortOption.Pagamento;
@@ -78,6 +79,7 @@ namespace FlightCareer.UI.ViewModels
 
         private readonly List<MissionDisplayItem> _allMissionDisplayItems = new();
         public ObservableCollection<MissionDisplayItem> FilteredMissions { get; } = new();
+        public ObservableCollection<MissionDisplayItem> MapMissions { get; } = new();
         public ObservableCollection<MissionDisplayItem> BatchMissions { get; } = new();
         [ObservableProperty] private MissionBatchSummary _batchSummary = MissionBoardText.Batch(Array.Empty<MissionBatchEntry>());
         [ObservableProperty] private string _originWeatherDisplay = "METAR da origem: consultando...";
@@ -114,6 +116,7 @@ namespace FlightCareer.UI.ViewModels
             ApplyMissionFilters();
         }
         partial void OnFilterOnlyCompatiblePayloadChanged(bool value) => ApplyMissionFilters();
+        partial void OnMapAirportFilterIcaoChanged(string value) => ApplyMissionFilters();
         partial void OnSelectedSortOptionChanged(MissionSortOption value) => ApplyMissionFilters();
 
         partial void OnSelectedMissionItemChanged(MissionDisplayItem? value)
@@ -354,6 +357,7 @@ namespace FlightCareer.UI.ViewModels
             AcceptMissionCommand = AcceptSelectedMissionsCommand;
             SetCategoryFilterCommand = new RelayCommand<string>(SetCategoryFilter);
             ResetFiltersCommand = new RelayCommand(ResetFilters);
+            ClearMapAirportFilterCommand = new RelayCommand(() => MapAirportFilterIcao = string.Empty);
             ToggleSelectAllBatchCommand = new RelayCommand(ToggleSelectAllBatch);
             ToggleMissionBatchCommand = new RelayCommand<MissionDisplayItem>(item =>
             {
@@ -479,6 +483,7 @@ namespace FlightCareer.UI.ViewModels
         public IAsyncRelayCommand AcceptSelectedMissionsCommand { get; }
         public IRelayCommand<string> SetCategoryFilterCommand { get; }
         public IRelayCommand ResetFiltersCommand { get; }
+        public IRelayCommand ClearMapAirportFilterCommand { get; }
         public IRelayCommand ToggleSelectAllBatchCommand { get; }
         public IRelayCommand<MissionDisplayItem> ToggleMissionBatchCommand { get; }
         public IRelayCommand<MissionDisplayItem> RemoveMissionFromBatchCommand { get; }
@@ -729,7 +734,23 @@ namespace FlightCareer.UI.ViewModels
                 query = query.Where(m => !m.IsOverweight);
             }
 
-            var list = MissionBoardSort.Apply(query, SelectedSortOption, m => new MissionSortKeys(m.RewardMoney, m.DistanceNM, m.ExperienceGain, m.ExpirationTime));
+            var mapItems = query.ToList();
+            MapMissions.Clear();
+            foreach (var item in mapItems)
+            {
+                MapMissions.Add(item);
+            }
+
+            string mapFilter = MissionRadarLayout.NormalizeIcao(MapAirportFilterIcao);
+            bool Touches(MissionDisplayItem m) => MissionRadarLayout
+                .AirportsOf(m.DestinationICAO, BriefingLegPlanner.ReadStops(m.Mission).Select(s => s.Icao))
+                .Contains(mapFilter);
+            bool mapFilterInvalid = mapFilter.Length > 0 && !mapItems.Any(Touches);
+
+            var list = MissionBoardSort.Apply(
+                mapFilter.Length > 0 && !mapFilterInvalid ? mapItems.Where(Touches) : mapItems,
+                SelectedSortOption,
+                m => new MissionSortKeys(m.RewardMoney, m.DistanceNM, m.ExperienceGain, m.ExpirationTime));
 
             FilteredMissions.Clear();
             foreach (var item in list)
@@ -754,16 +775,17 @@ namespace FlightCareer.UI.ViewModels
             }
 
             UpdateBatchCount();
+            if (mapFilterInvalid) MapAirportFilterIcao = string.Empty;
         }
 
         public void UpdateBatchCount()
         {
-            SelectedBatchCount = FilteredMissions.Count(m => m.IsSelectedForBatch);
+            SelectedBatchCount = MapMissions.Count(m => m.IsSelectedForBatch);
             OnPropertyChanged(nameof(CtaButtonText));
             OnPropertyChanged(nameof(CanAcceptMission));
 
             BatchMissions.Clear();
-            foreach (var missionItem in FilteredMissions.Where(m => m.IsSelectedForBatch))
+            foreach (var missionItem in MapMissions.Where(m => m.IsSelectedForBatch))
             {
                 BatchMissions.Add(missionItem);
             }
@@ -785,6 +807,7 @@ namespace FlightCareer.UI.ViewModels
             SearchQuery = string.Empty;
             MaxDistanceFilter = 1000.0;
             FilterOnlyCompatiblePayload = false;
+            MapAirportFilterIcao = string.Empty;
         }
 
         public void ToggleSelectAllBatch()
@@ -803,7 +826,7 @@ namespace FlightCareer.UI.ViewModels
             var pilot = pilots.FirstOrDefault(p => p.Name == PilotName);
             if (pilot == null) return;
 
-            var itemsToAccept = FilteredMissions.Where(m => m.IsSelectedForBatch).ToList();
+            var itemsToAccept = MapMissions.Where(m => m.IsSelectedForBatch).ToList();
             if (itemsToAccept.Count == 0 && SelectedMissionItem != null)
             {
                 itemsToAccept.Add(SelectedMissionItem);
```

## Critérios de aceite
- [x] 1. `dotnet build src/FlightCareer.slnx -v q -nologo` com **0 erros** (`0 Warning(s), 0 Error(s)`); `dotnet test src/FlightCareer.Tests` **1.530/1.530 aprovados** (saída filtrada).
- [x] 2. `missions_golden.json` igual (`git diff --exit-code -- src/FlightCareer.Tests/Missions/Golden/missions_golden.json` retornou código 0).
- [x] 3. Relatório contém `git diff --stat`, lista completa de métodos criados/alterados/apagados em `FlightMapControl.xaml.cs` e diff exato de `MainViewModel.cs` (§ 4.2).
- [x] 4. `git grep -n -E "MissionDetail|MissionQuickTooltip|_detailModalMission|GenerateLocalLoopPoints|HoverPreview|OriginWeatherText|_expandedFanCenter|_cachedPlacements|HideAllPopupsImmediate|GlyphFor|RenderMissionFan|ToggleBatchCommand=" -- src/FlightCareer.UI` retornou vazio (exit 1).
- [x] 5. Lista para o usuário conferir na tela incluída abaixo.
- [x] 6. Declaração explícita de visual não conferido na tela e nada testado no MSFS incluída abaixo.
- [x] 7. `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados conforme especificado.
- [x] 8. Relatório `docs/reviews/QUADRO-MAPA-5C-relatorio.md` criado com a checklist de `docs/agents/ORQUESTRACAO.md` item a item.
- [x] 9. Um commit: `feat(missions): mapa radar no quadro com filtro por destino e escala (QUADRO-MAPA-5C)` apenas com os arquivos da tarefa.

## Checklist de `docs/agents/ORQUESTRACAO.md`
- [x] 1. **Escopo:** apenas os arquivos da spec (`MissionRadarLayout.cs`, `MissionRadarLayoutTests.cs`, `MainViewModel.cs`, `MissionsView.xaml`, `FlightMapControl.xaml`, `FlightMapControl.xaml.cs`, `missoes-quadro.md`, `CHANGELOG.md` e este relatório); nenhum arquivo/método de § 4.5 (`UpdateDestinationRoute`, `UpdateContractVisuals`, `UpdateMultiLegRoute`, `ApplyCombinedFraming`, `UpdateAircraftPosition`, `UpdateAirportMarkers`, `UpdateRecordedPath`, cartões/painel direito, `MissionDisplayItem`, `MissionPinFan`, `MissionPinLayout`, briefing, HUD, catálogos, `missions_golden.json`) foi alterado.
- [x] 2. **Critérios de aceite:** todos os itens 1–9 verificados por build, testes, `git diff`, `git grep` e leitura direta.
- [x] 3. **Regras de `AGENTS.md` › 5 e 6:** lógica pura em `FlightCareer.Domain/Missions/MissionRadarLayout.cs`, sem `new Random()`, sem alteração em `SimConnect`/`SimTelemetry`/banco e sem `catch {}` novo.
- [x] 4. **Testes novos:** 16 testes em `MissionRadarLayoutTests` cobrindo normalização de `AirportsOf`, agrupamento e contagem distinta por aeródromo, inclusão de escalas como pontos, contagem única quando destino = escala, marcação da origem, descarte de ICAO vazio/coord `(0,0)` e nulo/vazio, posição pela 1ª ocorrência, ordenação ordinal por ICAO, pior categoria apenas do destino, `WorstCategory`, `LabelPriority` e `VisibleLabels` (sem colisão, prioridade, empate por índice, encostar na borda, nulo).
- [x] 5. **Build e testes:** `dotnet build src/FlightCareer.slnx` 0 erros e 0 avisos; `dotnet test src/FlightCareer.Tests` 1.530 aprovados, 0 falhas.
- [x] 6. **Documentação e declaração:** `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados; limitações de conferência visual e MSFS declaradas abaixo.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Warning(s), 0 Error(s)` (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: **1.530 aprovados, 0 falhas, 0 ignorados** (`48 s`, `ALL_TEST_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build --filter "FullyQualifiedName~MissionRadarLayoutTests"`: **16 aprovados, 0 falhas** (`RADAR_TEST_EXIT=0`):
  - `AirportsOf_DestinoEEscalas_Normalizados`
  - `Airports_AgrupaPorDestino_ContaMissoes`
  - `Airports_EscalaViraPonto`
  - `Airports_MissaoContaUmaVezPorAeroporto`
  - `Airports_MarcaOrigem`
  - `Airports_IgnoraSemIcaoOuSemCoordenada`
  - `Airports_PosicaoDaPrimeiraOcorrencia`
  - `Airports_OrdemPorIcao`
  - `Airports_CategoriaPiorDoDestino`
  - `WorstCategory_Ordem`
  - `LabelPriority_OrigemSelecionadoFiltradoContagem`
  - `VisibleLabels_SemColisao_TodosVisiveis`
  - `VisibleLabels_Colisao_FicaMaiorPrioridade`
  - `VisibleLabels_EmpatePrioridade_MenorIndice`
  - `VisibleLabels_EncostarNaBorda_NaoColide`
  - `VisibleLabels_Nulo_Vazio`

## Lista para o usuário conferir na tela
- Pontos pequenos com ICAO (e número de missões quando > 1), origem em âmbar.
- Aeródromo que só aparece como escala também vira ponto no mapa.
- Rótulos sobrepostos não se encavalem ao afastar o zoom (mantendo prioridade: origem > destino selecionado > filtrado > maior contagem).
- Linhas finas da origem a cada ponto tocado (sem linha nova para missão local sem escala).
- Anel vermelho nos destinos IFR/LIFR e azul nos destinos MVFR depois que o METAR chega (quando o ponto não tem halo de origem/selecionado/filtrado).
- Círculo de alcance contínuo e discreto da aeronave ativa centrado na origem.
- Cartão de QNH e vento da origem no canto superior direito do mapa abaixo dos botões.
- Rota selecionada em destaque como antes.
- Rotas do lote em verde contínuo, sem linha para missão local sem escala.
- Passar o mouse sobre os pontos não mostra nada (sem tooltip, sem prévia, sem modal).
- Clicar num ponto filtra a lista para destino, escala ou bate e volta naquele aeródromo e mostra `"Filtro do mapa: XXXX ✕"` (clicar de novo no ponto ou no `✕` tira o filtro).
- Clicar no ponto da origem mostra as missões locais e as de bate e volta na origem.
- Com o filtro do mapa ligado, o lote não perde missões de outros destinos.
- Botão `LIMPAR` também tira o filtro do mapa.
- `"ELEV DEST"` visível na barra da rota sobre o mapa.
- Briefing, histórico de voos e janelas de depuração continuam com o mapa igual a antes.

## Não testado
- **Visual não conferido na tela** do aplicativo.
- **Nada testado no MSFS.**

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante.
- Decisão pontual em `FlightMapControl.xaml.cs`: em `OnAircraftPosChanged` e `OnOriginChanged`, foi acrescentado `if (map.MissionsSource != null) { map.UpdateRadarLayer(); map.UpdateBatchRoutes(); }` para que o círculo de alcance, as linhas do radar e as rotas do lote apareçam caso `MissionsSource` seja preenchido antes da chegada de `OriginLat`/`OriginLon` ou `AircraftLat`/`AircraftLon`; quando `MissionsSource == null` (Briefing, Histórico e janelas de depuração), nada muda.
