# QUADRO-MAPA-1 — Quadro de missões em mapa, painel da missão, lote e gaveta LISTA

**Branch:** feat/quadro-mapa-1 · **Commit:** pendente · **Data:** 2026-11-29

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Missions/MissionBoardText.cs` com formatadores puros (`Wind`, `GameTimeWindow`, `Batch`, records `MissionBatchEntry` e `MissionBatchSummary`) em `CultureInfo.InvariantCulture`.
- Criar `src/FlightCareer.Tests/Missions/MissionBoardTextTests.cs` cobrindo os 9 casos especificados (§ 5).
- Acrescentar em `MissionDisplayItem.cs` apenas as propriedades novas (`AircraftDisplay`, `EstimatedHours`, `FlightTypeDisplay`, `DestWindDisplay`, `CareerClockUtc`/`GameTimeWindowDisplay`).
- Alterar `MainViewModel.cs` estritamente nos 6 pontos da § 4.3 (ocultar bloqueadas em `ApplyMissionFilters`, lote `BatchMissions`/`BatchSummary`, 3 comandos novos, `SelectedMissionBatchButtonText`, `OriginWeatherDisplay` + `Debug.WriteLine` em `FetchRealMetarsForMissionsAsync`, `CareerClockUtc` nas duas montagens).
- Reorganizar `MissionsView.xaml` em mapa principal (7*) com filtros recolhíveis, estado vazio e gaveta `LISTA` (55% inferiores com o `DataGrid` original) + painel direito (3*, min 380 px) com missão selecionada, pré-despacho do voo e CTA fixo no rodapé.

## O que foi feito
- [MissionBoardText.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Domain/Missions/MissionBoardText.cs): implementados `Wind`, `GameTimeWindow` e `Batch` + records `MissionBatchEntry` e `MissionBatchSummary` usando `CultureInfo.InvariantCulture`.
- [MissionBoardTextTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Tests/Missions/MissionBoardTextTests.cs): adicionados os 9 testes unitários especificados na spec.
- [MissionDisplayItem.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/ViewModels/MissionDisplayItem.cs): adicionados `AircraftDisplay`, `EstimatedHours`, `FlightTypeDisplay`, `DestWindDisplay` (atualizado em `ApplyRealMetar`) e `CareerClockUtc` com notificação para `GameTimeWindowDisplay`.
- [MainViewModel.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/ViewModels/MainViewModel.cs): aplicadas somente as alterações da § 4.3 (filtro de `IsEligibleForPilot`, `BatchMissions`, `BatchSummary`, `IsListDrawerOpen`, `OriginWeatherDisplay`, `SelectedMissionBatchButtonText`, comandos `ToggleMissionBatchCommand`, `RemoveMissionFromBatchCommand`, `ToggleListDrawerCommand`, atualização de `OriginWeatherDisplay` e `Debug.WriteLine` em `FetchRealMetarsForMissionsAsync`, e atribuição de `CareerClockUtc`).
- [MissionsView.xaml](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/Views/MissionsView.xaml): layout reorganizado conforme § 4.4 preservando todo o inventário da § 4.5, sem alterar `MissionsView.xaml.cs`, `App.xaml`, `MainWindow.xaml` ou `FlightMapControl`.
- [missoes-quadro.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/sistemas/missoes-quadro.md) e [CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/CHANGELOG.md): estado do sistema e entrada de histórico atualizados.

## Inventário § 4.5 (conferência em `MissionsView.xaml`)
- **Cabeçalho (l. 15–77):** título `QUADRO DE MISSÕES & CONTRATOS` (l. 29) · `CurrentLocation` (l. 32) · botão FERRY `OpenFerryWindowCommand` com tooltip (l. 36) · métricas `CONTRATOS DISPONÍVEIS` (l. 60), `SELECIONADOS EM LOTE` (l. 66), `AEROPORTO DE PARTIDA` (l. 72).
- **Filtros sobrepostos no topo do mapa (l. 331–550):** barra recolhível por `ToggleButton` `FiltersToggleButton` (`FILTROS ▾`/`FILTROS ▸`, l. 335) · 7 chips com as cores originais e estilo `ChipFilterButton` (l. 420–519) · busca `SearchQuery` com tooltip (l. 523–531) · `RAIO` slider 50–1000 + `MaxDistanceDisplay` (l. 533–538) · `Carga compatível` (l. 540–544) · `🔄 METAR` com tooltip (l. 366) · `LIMPAR` (l. 375) · botão novo `☰ LISTA` (l. 384–414).
- **Tabela na gaveta LISTA (l. 123–328):** cabeçalho `CONTRATOS (n)` + botão `×` (`ToggleListDrawerCommand`, l. 140–160) · `DataGrid` com estilo `MissionsTableDataGrid` e `PreviewKeyDown="MissionsDataGrid_PreviewKeyDown"` (l. 163–326) mantendo todas as 12 colunas originais: ✓ lote (`ToggleSelectAllBatchCommand`), `DESTINO` (ICAO, selo MSFS, cidade, tooltip), `OPERAÇÃO` (selo + 🔒), `CARGA / PAX` + `SOBREPESO`, `DIST (NM)`, `RUMO`, `ETE`, `PISTA MÍN`, `METAR` (ícone, categoria, tooltip), `EXPIRAÇÃO` (selo, tooltip), `XP`, `PAGAMENTO` + lucro/NM.
- **Estado vazio centralizado sobre o mapa (l. 99–120):** ícone `🔍`, título `Nenhum Contrato Encontrado`, texto explicativo e botão `RESETAR FILTROS` (`ResetFiltersCommand`).
- **Painel direito — Missão Selecionada e Pré-Despacho (l. 555–936):**
  - Missão Selecionada (l. 564–837): rota origem ➔ destino com aviso MSFS (l. 573–577) · selo categoria + título + selo `SOBREPESO` (l. 580–601) · destino detalhado + selo MSFS + cidade + tooltip (l. 604–613) · descrição/RP com texto fallback (l. 616–619) · 3 cartões `ETE`, `CONSUMO` (gal + lbs) e `DISTÂNCIA` (l. 622–644) · grade `RUMO`, `PISTA MÍN`, `EXPIRAÇÃO` (selo + tooltip), `XP` e `PAGAMENTO` + lucro/NM (l. 647–706) · prazo `DeadlineSummary` vermelho se urgente (l. 709–723) · carga `CargoSummary` âmbar se perigosa (l. 726–740) · `SITUAÇÃO OPERACIONAL` com os 4 chips (l. 743–771) · cartão `METAR DESTINO` (categoria, ícone, resumo, tooltip, `"• AO VIVO"`) + linha `ORIGEM: {OriginWeatherDisplay}` (l. 774–800) · botão `SelectedMissionBatchButtonText` (`ToggleMissionBatchCommand`, l. 803–836).
  - Pré-Despacho do Voo (l. 840–934): `BatchSummary.Headline`, lista `BatchMissions` com remoção individual `×` (`RemoveMissionFromBatchCommand`), totais do lote (pax, carga, bagagem, pagamento, XP) e nota `"As pernas e o combustível do voo são montados no briefing."`.
- **CTA no rodapé (l. 939–963):** botão `AcceptSelectedMissionsCommand` ligado a `CanAcceptMission` e `CtaButtonText`.

## Diff de `MainViewModel.cs` e estatística geral

```text
 docs/CHANGELOG.md                                  |    6 +
 docs/sistemas/missoes-quadro.md                    |    1 +
 src/FlightCareer.UI/ViewModels/MainViewModel.cs    |   53 +-
 .../ViewModels/MissionDisplayItem.cs               |   28 +
 src/FlightCareer.UI/Views/MissionsView.xaml        | 1326 ++++++++++++--------
 5 files changed, 908 insertions(+), 506 deletions(-)
```
(Mais os 2 arquivos novos: `src/FlightCareer.Domain/Missions/MissionBoardText.cs` e `src/FlightCareer.Tests/Missions/MissionBoardTextTests.cs`; `missions_golden.json` não foi alterado.)

```diff
diff --git a/src/FlightCareer.UI/ViewModels/MainViewModel.cs b/src/FlightCareer.UI/ViewModels/MainViewModel.cs
index 9bdf8b4..28ce227 100644
--- a/src/FlightCareer.UI/ViewModels/MainViewModel.cs
+++ b/src/FlightCareer.UI/ViewModels/MainViewModel.cs
@@ -70,6 +70,10 @@ namespace FlightCareer.UI.ViewModels
 
         private readonly List<MissionDisplayItem> _allMissionDisplayItems = new();
         public ObservableCollection<MissionDisplayItem> FilteredMissions { get; } = new();
+        public ObservableCollection<MissionDisplayItem> BatchMissions { get; } = new();
+        [ObservableProperty] private MissionBatchSummary _batchSummary = MissionBoardText.Batch(Array.Empty<MissionBatchEntry>());
+        [ObservableProperty] private bool _isListDrawerOpen;
+        [ObservableProperty] private string _originWeatherDisplay = "METAR da origem: consultando...";
 
         public string MaxDistanceDisplay => MaxDistanceFilter >= 990 ? "ILIMITADO" : $"{MaxDistanceFilter:N0} NM";
 
@@ -88,6 +92,7 @@ namespace FlightCareer.UI.ViewModels
         }
 
         public bool CanAcceptMission => SelectedBatchCount > 0 || SelectedMissionItem != null;
+        public string SelectedMissionBatchButtonText => SelectedMissionItem?.IsSelectedForBatch == true ? "− REMOVER DO VOO" : "+ ADICIONAR AO VOO";
 
         partial void OnSelectedCategoryFilterChanged(string value) => ApplyMissionFilters();
         partial void OnSearchQueryChanged(string value) => ApplyMissionFilters();
@@ -129,6 +134,7 @@ namespace FlightCareer.UI.ViewModels
             OnPropertyChanged(nameof(TotalFlightWeight));
             OnPropertyChanged(nameof(CtaButtonText));
             OnPropertyChanged(nameof(CanAcceptMission));
+            OnPropertyChanged(nameof(SelectedMissionBatchButtonText));
         }
 
         public CompanyTier CompanyTier
@@ -333,6 +339,17 @@ namespace FlightCareer.UI.ViewModels
             SetCategoryFilterCommand = new RelayCommand<string>(SetCategoryFilter);
             ResetFiltersCommand = new RelayCommand(ResetFilters);
             ToggleSelectAllBatchCommand = new RelayCommand(ToggleSelectAllBatch);
+            ToggleMissionBatchCommand = new RelayCommand<MissionDisplayItem>(item =>
+            {
+                if (item != null)
+                    item.IsSelectedForBatch = !item.IsSelectedForBatch;
+            });
+            RemoveMissionFromBatchCommand = new RelayCommand<MissionDisplayItem>(item =>
+            {
+                if (item != null)
+                    item.IsSelectedForBatch = false;
+            });
+            ToggleListDrawerCommand = new RelayCommand(() => IsListDrawerOpen = !IsListDrawerOpen);
 
             RemoveMissionCommand = new RelayCommand<Mission>(RemoveMission);
             StartFlightCommand = new AsyncRelayCommand(async () => {
@@ -448,6 +465,9 @@ namespace FlightCareer.UI.ViewModels
         public IRelayCommand<string> SetCategoryFilterCommand { get; }
         public IRelayCommand ResetFiltersCommand { get; }
         public IRelayCommand ToggleSelectAllBatchCommand { get; }
+        public IRelayCommand<MissionDisplayItem> ToggleMissionBatchCommand { get; }
+        public IRelayCommand<MissionDisplayItem> RemoveMissionFromBatchCommand { get; }
+        public IRelayCommand ToggleListDrawerCommand { get; }
         public IRelayCommand RemoveMissionCommand { get; }
         public IAsyncRelayCommand StartFlightCommand { get; }
         public IRelayCommand ShowDebugCommand { get; }
@@ -649,6 +669,8 @@ namespace FlightCareer.UI.ViewModels
                     var originAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == mission.OriginICAO);
                     var destAirport = await _context.Airports.FirstOrDefaultAsync(a => a.ICAO == mission.DestinationICAO);
                     var item = new MissionDisplayItem(mission, destAirport, activeAircraft, pPhase, originAirport);
+                    if (p != null)
+                        item.CareerClockUtc = p.CareerClockUtc;
                     item.BatchSelectionChanged += (s, sel) => UpdateBatchCount();
                     _allMissionDisplayItems.Add(item);
                     ApplyMissionFilters();
@@ -662,6 +684,8 @@ namespace FlightCareer.UI.ViewModels
         public void ApplyMissionFilters()
         {
             var query = _allMissionDisplayItems.AsEnumerable();
+            // QUADRO-MAPA-1: missão bloqueada pela fase não aparece (decisão do usuário 2026-11-29)
+            query = query.Where(m => m.IsEligibleForPilot);
 
             // 1. Categoria
             if (!string.IsNullOrWhiteSpace(SelectedCategoryFilter) && SelectedCategoryFilter != "TODOS")
@@ -714,6 +738,17 @@ namespace FlightCareer.UI.ViewModels
             SelectedBatchCount = FilteredMissions.Count(m => m.IsSelectedForBatch);
             OnPropertyChanged(nameof(CtaButtonText));
             OnPropertyChanged(nameof(CanAcceptMission));
+
+            BatchMissions.Clear();
+            foreach (var missionItem in FilteredMissions.Where(m => m.IsSelectedForBatch))
+            {
+                BatchMissions.Add(missionItem);
+            }
+
+            BatchSummary = MissionBoardText.Batch(BatchMissions.Select(m =>
+                new MissionBatchEntry(m.PassengerCount, m.CargoWeightLbs, m.LuggageWeightLbs, m.RewardMoney, m.EstimatedXp)));
+
+            OnPropertyChanged(nameof(SelectedMissionBatchButtonText));
         }
 
         public void SetCategoryFilter(string? category)
@@ -1224,6 +1259,7 @@ namespace FlightCareer.UI.ViewModels
                 {
                     destAirports.TryGetValue(m.DestinationICAO, out var dest);
                     var item = new MissionDisplayItem(m, dest, activeAircraft, pilotPhase, airport);
+                    item.CareerClockUtc = pilot.CareerClockUtc;
                     item.BatchSelectionChanged += (s, sel) => UpdateBatchCount();
                     displayItems.Add(item);
                 }
@@ -1272,9 +1308,24 @@ namespace FlightCareer.UI.ViewModels
                             item.ApplyRealMetar(metar);
                         }
                     }
+
+                    if (!string.IsNullOrEmpty(CurrentAirportICAO))
+                    {
+                        if (metars.TryGetValue(CurrentAirportICAO, out var originMetar))
+                        {
+                            OriginWeatherDisplay = $"{CurrentAirportICAO} {originMetar.FlightCategory} · {MissionBoardText.Wind(originMetar.WindDir, originMetar.WindSpeedKt, originMetar.WindGustKt)}";
+                        }
+                        else
+                        {
+                            OriginWeatherDisplay = $"{CurrentAirportICAO}: METAR indisponível";
+                        }
+                    }
                 });
             }
-            catch { }
+            catch (Exception ex)
+            {
+                System.Diagnostics.Debug.WriteLine($"[METAR] Falha ao buscar METARs do quadro: {ex.Message}");
+            }
         }
     }
 }
```

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100% — verificados após a última alteração de código.
- [x] `missions_golden.json` preservado sem modificações — conferido via `git status` e `git diff --stat`.
- [x] Missões com `RequiredPhase` acima da fase do piloto ocultas em `ApplyMissionFilters()` (não aparecem em `FilteredMissions`, logo ficam fora do mapa, da gaveta e dos contadores), mantendo o restante visível.
- [x] Todos os itens do inventário § 4.5 presentes em `MissionsView.xaml` (mapeados acima).
- [x] `MainViewModel.cs` restrito à § 4.3 e sem regra de negócio no code-behind (`MissionsView.xaml.cs` inalterado).
- [x] Declaração explícita de não testado na tela e no MSFS abaixo.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados.
- [x] Commit único criado na branch `feat/quadro-mapa-1` sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)`, `0 Warning(s)`.
- `dotnet test src/FlightCareer.Tests --verbosity minimal`: `1431 Passed, 0 Failed, 0 Skipped` (novos: `Wind_SemDados_RetornaTracos`, `Wind_Calmo`, `Wind_ComRajada`, `Wind_Variavel`, `GameTimeWindow_SemRelogio_Vazio`, `GameTimeWindow_Normal`, `GameTimeWindow_PassaMeiaNoite`, `Batch_Vazio`, `Batch_SomaTudo`).

## Não testado
- Visual não conferido na tela (execução interativa do WPF fica para conferência do usuário).
- Nada testado no MSFS.

## Dúvidas e decisões para o revisor
- Nenhuma.
