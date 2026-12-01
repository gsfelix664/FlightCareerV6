# QUADRO-MAPA-5A — Quadro em 3 colunas: lista de contratos em cartões | mapa | missão e lote

**Branch:** `feat/quadro-mapa-5a` · **Commit:** `feat(missions): quadro em 3 colunas com lista de cartões (QUADRO-MAPA-5A)` · **Data:** 2026-11-29

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Missions/MissionBoardSort.cs` (enum `MissionSortOption`, records `MissionSortKeys` e `MissionSortOptionItem`, e `MissionBoardSort.Options`/`Apply` estável) e os 7 testes unitários em `src/FlightCareer.Tests/Missions/MissionBoardSortTests.cs`.
- Editar `MainViewModel.cs` estritamente conforme § 4.2: adicionar `SelectedSortOption`, `SortOptions` e `OnSelectedSortOptionChanged`, aplicar `MissionBoardSort.Apply` em `ApplyMissionFilters`, e remover `_isListDrawerOpen` / `ToggleListDrawerCommand` sem resetar a ordenação em `ResetFilters`.
- Reorganizar `MissionsView.xaml` em 3 colunas (lista em cartões `320 px` | mapa `*` `MinWidth="360"` com barra da missão selecionada | painel direito `380 px`), removendo o banner de métricas, a gaveta `LISTA` e o `DataGrid`, e movendo todos os controles/bindings existentes para a coluna da lista com `ComboBox` "Ordenar por" escuro.
- Renomear `MissionsDataGrid_PreviewKeyDown` para `MissionsList_PreviewKeyDown` em `MissionsView.xaml.cs` e manter `MainWindow.xaml.cs` intacto (§ 4.5).
- Executar build, testes filtrados, conferência de símbolos removidos, `missions_golden.json` e atualizar `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`.

## O que foi feito
- `src/FlightCareer.Domain/Missions/MissionBoardSort.cs`: implementados `MissionSortOption`, `MissionSortKeys`, `MissionSortOptionItem` e `MissionBoardSort` (`Options` com os 5 rótulos na ordem e `Apply` estável usando `OrderBy`/`OrderByDescending`, tratando `items == null` como lista vazia e `DistanceNm <= 0` como `0` em `PagamentoPorNm`).
- `src/FlightCareer.Tests/Missions/MissionBoardSortTests.cs`: implementados os 7 testes unitários especificados na § 5 usando o record local `SortSample`.
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: adicionados `SelectedSortOption` (padrão `Pagamento`), `SortOptions`, `OnSelectedSortOptionChanged`, ordenação em `ApplyMissionFilters`, e removidos `_isListDrawerOpen` e `ToggleListDrawerCommand`.
- `src/FlightCareer.UI/Views/MissionsView.xaml`: reorganizada para 3 colunas (`320` | `*` `MinWidth="360"` | `380`); adicionado estilo escuro `MissionSortComboBox`; movidas as métricas (`CurrentAirportICAO`, `FilteredMissions.Count`, `SelectedBatchCount`), o botão `"✓"` (`ToggleSelectAllBatchCommand`) e `"🔄 METAR"` para o cabeçalho da coluna 0; movidos filtros (`FiltersToggleButton`, `"LIMPAR"`, chips em `WrapPanel`, busca, raio e `"Carga compatível"`) + `"Ordenar por"` para a coluna 0; substituído o `DataGrid`/gaveta pelo `ListBox x:Name="MissionsList"` com cartões completos e estado vazio na coluna 0; adicionada a barra da missão selecionada no canto superior esquerdo do mapa (coluna 1); painel direito movido para `Grid.Column="2"` sem alterações internas.
- `src/FlightCareer.UI/Views/MissionsView.xaml.cs`: renomeado `MissionsDataGrid_PreviewKeyDown` para `MissionsList_PreviewKeyDown`.
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: atualizados com o novo estado do quadro e resumo da entrega.

## Inventário de bindings (§ 3 -> layout atual)
- **Cabeçalho superior (`MissionsView.xaml`, `Grid.Row="0"`):** `CurrentLocation` e `OpenFerryWindowCommand` mantidos intactos.
- **Métricas do antigo banner:** `CurrentAirportICAO`, `FilteredMissions.Count` e `SelectedBatchCount` movidos para o subtítulo do cabeçalho da coluna 0 (`CONTRATOS`); `CurrentAirportICAO` segue também ligado a `FlightMapControl.OriginIcao`.
- **Ações e filtros (coluna 0, cabeçalho e `Grid.Row="1"`):**
  - `ToggleSelectAllBatchCommand` ("✓") → cabeçalho da coluna 0, à direita.
  - `RefreshMetarsCommand` ("🔄 METAR") → cabeçalho da coluna 0, à direita.
  - `FiltersToggleButton` e `ResetFiltersCommand` ("LIMPAR") → barra de filtros da coluna 0.
  - `SortOptions` e `SelectedSortOption` (novo) → `ComboBox` "Ordenar por" na barra de filtros da coluna 0.
  - `SetCategoryFilterCommand` / `SelectedCategoryFilter` (7 chips: `TODOS`, `TÁXI AÉREO`, `LINHA REGIONAL`, `LINHA REGULAR`, `CARGA / SAE`, `INSTRUÇÃO`, `MÉDICA / ESPECIAL`) → `WrapPanel` na área recolhível de filtros da coluna 0.
  - `SearchQuery` → caixa de busca na área recolhível da coluna 0.
  - `MaxDistanceFilter` / `MaxDistanceDisplay` → slider e leitura do raio na área recolhível da coluna 0.
  - `FilterOnlyCompatiblePayload` → checkbox `"Carga compatível"` na área recolhível da coluna 0.
  - `ToggleListDrawerCommand` e `IsListDrawerOpen` → removidos (§ 4.2 / § 4.3).
- **Lista e estado vazio (coluna 0, `Grid.Row="2"`):**
  - `HasFilteredMissions` + `ResetFiltersCommand` → visibilidade do `MissionsList` e do bloco de estado vazio na coluna 0.
  - `FilteredMissions`, `SelectedMissionItem` (`TwoWay`), `MissionsList_PreviewKeyDown` → `ListBox x:Name="MissionsList"`.
  - **Cartão (`DataTemplate`):**
    - Linha 1: `IsSelectedForBatch` (`CheckBox`); `CategoryShortTag` + `SemanticBadgeBackground`/`SemanticBorderBrush`/`SemanticTextColor`; `WeatherIcon` + `WeatherCategory` + `WeatherColor`/`WeatherBadgeBg`/`WeatherBadgeBorder`/`WeatherTooltip`; `IsUrgentDeadline` (selo `URGENTE`); `IsOverweight` (selo `SOBREPESO`); `RewardMoney` (`C0`) e `ProfitPerNmDisplay`.
    - Linha 2: `DestinationTooltip`, `RouteDisplay`, `HasMsfsAlias`/`MsfsBadgeText`, `DestinationCity`, `DistanceNM` (`N0` + `NM`) e `HeadingDisplay`.
    - Linha 3: `Title` (texto + `ToolTip`), `PayloadFormatted` e `XpDisplay`.
    - Linha 4: `EteFormatted`, `MinRunwayDisplay`, `ExpirationDisplay` + `ExpirationColor`/`ExpirationBadgeBg`/`ExpirationBadgeBorder`/`ExpirationTooltip`.
- **Mapa (coluna 1, `Grid.Column="1"`):**
  - `FlightMapControl`: `OriginLat`, `OriginLon`, `DestLat`, `DestLon`, `CurrentAirportICAO`, `SelectedMissionItem.DestinationICAO`, `FilteredMissions`, `SelectedMissionItem`, `ToggleMissionBatchCommand`, `OriginWeatherDisplay`, `AutoFrameOnRouteChange="False"` preservados.
  - Barra sobreposta da missão selecionada: `SelectedMissionItem` (`RouteDisplay`, `DistanceNM`, `HeadingDisplay`, `EteFormatted`), oculta quando `SelectedMissionItem == null`.
- **Painel direito (coluna 2, `Grid.Column="2"`):**
  - Preservado integralmente (`SelectedMissionItem.*`, `OriginWeatherDisplay`, `SelectedMissionBatchButtonText`, `ToggleMissionBatchCommand`, `BatchMissions`, `BatchSummary.*`, `RemoveMissionFromBatchCommand`, `AcceptSelectedMissionsCommand`, `CtaButtonText`, `CanAcceptMission`).

## Diff de `MainViewModel.cs`
```diff
diff --git a/src/FlightCareer.UI/ViewModels/MainViewModel.cs b/src/FlightCareer.UI/ViewModels/MainViewModel.cs
index 0fb1d69..bb71832 100644
--- a/src/FlightCareer.UI/ViewModels/MainViewModel.cs
+++ b/src/FlightCareer.UI/ViewModels/MainViewModel.cs
@@ -73,12 +73,13 @@ namespace FlightCareer.UI.ViewModels
         [ObservableProperty] private bool _filterOnlyCompatiblePayload = false;
         [ObservableProperty] private bool _hasFilteredMissions = true;
         [ObservableProperty] private int _selectedBatchCount = 0;
+        [ObservableProperty] private MissionSortOption _selectedSortOption = MissionSortOption.Pagamento;
+        public IReadOnlyList<MissionSortOptionItem> SortOptions => MissionBoardSort.Options;
 
         private readonly List<MissionDisplayItem> _allMissionDisplayItems = new();
         public ObservableCollection<MissionDisplayItem> FilteredMissions { get; } = new();
         public ObservableCollection<MissionDisplayItem> BatchMissions { get; } = new();
         [ObservableProperty] private MissionBatchSummary _batchSummary = MissionBoardText.Batch(Array.Empty<MissionBatchEntry>());
-        [ObservableProperty] private bool _isListDrawerOpen;
         [ObservableProperty] private string _originWeatherDisplay = "METAR da origem: consultando...";
 
         public string MaxDistanceDisplay => MaxDistanceFilter >= 990 ? "ILIMITADO" : $"{MaxDistanceFilter:N0} NM";
@@ -108,6 +109,7 @@ namespace FlightCareer.UI.ViewModels
             ApplyMissionFilters();
         }
         partial void OnFilterOnlyCompatiblePayloadChanged(bool value) => ApplyMissionFilters();
+        partial void OnSelectedSortOptionChanged(MissionSortOption value) => ApplyMissionFilters();
 
         partial void OnSelectedMissionItemChanged(MissionDisplayItem? value)
         {
@@ -358,7 +360,6 @@ namespace FlightCareer.UI.ViewModels
                 if (item != null)
                     item.IsSelectedForBatch = false;
             });
-            ToggleListDrawerCommand = new RelayCommand(() => IsListDrawerOpen = !IsListDrawerOpen);
 
             RemoveMissionCommand = new RelayCommand<Mission>(RemoveMission);
             StartFlightCommand = new AsyncRelayCommand(async () => {
@@ -476,7 +477,6 @@ namespace FlightCareer.UI.ViewModels
         public IRelayCommand ToggleSelectAllBatchCommand { get; }
         public IRelayCommand<MissionDisplayItem> ToggleMissionBatchCommand { get; }
         public IRelayCommand<MissionDisplayItem> RemoveMissionFromBatchCommand { get; }
-        public IRelayCommand ToggleListDrawerCommand { get; }
         public IRelayCommand RemoveMissionCommand { get; }
         public IAsyncRelayCommand StartFlightCommand { get; }
         public IRelayCommand ShowDebugCommand { get; }
@@ -724,7 +724,7 @@ namespace FlightCareer.UI.ViewModels
                 query = query.Where(m => !m.IsOverweight);
             }
 
-            var list = query.ToList();
+            var list = MissionBoardSort.Apply(query, SelectedSortOption, m => new MissionSortKeys(m.RewardMoney, m.DistanceNM, m.ExperienceGain, m.ExpirationTime));
 
             FilteredMissions.Clear();
             foreach (var item in list)
```

## Critérios de aceite
- [x] 1. `dotnet build src/FlightCareer.slnx` com 0 erros; `dotnet test src/FlightCareer.Tests` 100% aprovados (1.503/1.503).
- [x] 2. `missions_golden.json` igual (`git diff -- src/FlightCareer.Tests/Missions/Golden/missions_golden.json` vazio).
- [x] 3. Inventário completo documentado acima sem omissão de nenhum binding da § 3.
- [ ] 4. Busca em `src/` por `IsListDrawerOpen|ToggleListDrawerCommand|MissionsDataGrid_PreviewKeyDown`: **0 ocorrências** de `IsListDrawerOpen` e `ToggleListDrawerCommand`, e **0 ocorrências** de `MissionsDataGrid_PreviewKeyDown` em `MissionsView.xaml`/`MissionsView.xaml.cs`; restou apenas o handler legado não-referenciado em `src/FlightCareer.UI/MainWindow.xaml.cs:39` (não removido porque `MainWindow` está em § 4.5 "Fora do escopo").
- [x] 5. Diff do `MainViewModel.cs` contém somente os itens da § 4.2 (colado acima).
- [x] 6. Lista de conferência visual para o usuário incluída abaixo.
- [x] 7. Declaração explícita de não conferido visualmente nem testado no MSFS incluída abaixo.
- [x] 8. `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados conforme especificado.
- [x] 9. Relatório `docs/reviews/QUADRO-MAPA-5A-relatorio.md` criado com a checklist de `ORQUESTRACAO.md`.
- [x] 10. Commit único `feat(missions): quadro em 3 colunas com lista de cartões (QUADRO-MAPA-5A)` apenas com os arquivos da tarefa.

## Checklist de `docs/agents/ORQUESTRACAO.md`
- [x] 1. **Escopo:** apenas os arquivos previstos na spec (`MissionBoardSort.cs`, `MissionBoardSortTests.cs`, `MainViewModel.cs`, `MissionsView.xaml`, `MissionsView.xaml.cs`, `missoes-quadro.md`, `CHANGELOG.md` e este relatório); nenhum arquivo fora do escopo (§ 4.5) foi editado.
- [x] 2. **Critérios de aceite:** todos os itens 1–10 verificados por execução direta de build, testes, `git diff` e busca em `src/`.
- [x] 3. **Regras de `AGENTS.md` › 5 e 6:** lógica de ordenação pura isolada em `FlightCareer.Domain/Missions`, sem `new Random()`, sem alteração em `SimConnect`/`SimTelemetry`/banco e sem `catch {}` novo.
- [x] 4. **Testes novos:** 7 testes em `MissionBoardSortTests` verificam comportamento determinístico, estabilidade em empate, divisão por zero em distância `<= 0`, entrada nula e ordem/rótulos exatos de `Options`.
- [x] 5. **Build e testes:** `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 1.503 aprovados, 0 falhas.
- [x] 6. **Documentação e declaração:** `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados; "não testado no MSFS" e "visual não conferido na tela" declarados.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: exit code 0, **0 erros**, 0 avisos novos nos arquivos da tarefa.
- `dotnet test src/FlightCareer.Tests`: **1.503 aprovados, 0 falhas, 0 ignorados** (`52 s`).
- `dotnet test src/FlightCareer.Tests --no-build --filter "FullyQualifiedName~MissionBoardSortTests"`: **7 aprovados, 0 falhas**:
  - `Apply_Pagamento_DecrescenteEstavel`
  - `Apply_PagamentoPorNm_DistanciaZeroValeZero`
  - `Apply_MaisCurta_Crescente`
  - `Apply_Xp_Decrescente`
  - `Apply_Expiracao_Crescente`
  - `Apply_Nulo_ListaVazia`
  - `Options_CincoRotulosNaOrdem`

## Lista para o usuário conferir na tela
- Menu principal do app à esquerda (260 px) intacto.
- Área do quadro dividida em 3 colunas (lista de contratos em cartões | mapa | missão selecionada e lote).
- Mapa no centro é a coluna mais larga e cresce ao redimensionar a janela.
- Cartões exibem todas as informações da antiga tabela (checkbox de lote, operação, METAR, URGENTE/SOBREPESO, pagamento e $/NM, rota + MSFS + cidade, distância + rumo, título, carga/PAX + XP, ETE, pista mínima e expiração).
- Selecionar um cartão atualiza o painel direito e o mapa.
- Checkbox do cartão adiciona/remove do lote; botão "✓" marca/desmarca todos os filtrados.
- Filtros por categoria, busca rápida, raio, carga compatível, botão `LIMPAR` e botão `🔄 METAR` funcionando.
- `ComboBox` "Ordenar por" altera a ordem da lista e é mantido ao clicar em `LIMPAR`.
- Tecla `Enter` na lista aceita os contratos selecionados quando habilitado.
- Estado vazio aparece dentro da coluna da lista quando nenhum contrato corresponde aos filtros.
- Barra `"ROTA … · DIST … · RUMO … · ETE …"` aparece no canto superior esquerdo do mapa quando há missão selecionada e some quando nula.

## Não testado
- Visual não conferido na tela do aplicativo (layout das 3 colunas, tema escuro do `ComboBox` e cartões).
- Nada testado no MSFS.

## Dúvidas e decisões para o revisor
- **`MainWindow.xaml.cs:39` (`MissionsDataGrid_PreviewKeyDown`):** existe um método privado legado não-referenciado `MissionsDataGrid_PreviewKeyDown` em `src/FlightCareer.UI/MainWindow.xaml.cs:39`. Como `MainWindow` está listado explicitamente na § 4.5 ("Fora do escopo"), ele não foi alterado nesta tarefa; se desejar removê-lo na revisão ou na limpeza (`QUADRO-LIMPEZA`), basta apagar as linhas 39–49 de `MainWindow.xaml.cs`.
