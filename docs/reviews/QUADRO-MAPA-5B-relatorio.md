# QUADRO-MAPA-5B — Dados de despacho do protótipo no quadro

**Branch:** `feat/quadro-mapa-5b` · **Commit:** `feat(missions): dados de despacho no quadro (QUADRO-MAPA-5B)` · **Data:** 2026-11-29

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Missions/MissionDispatchEstimator.cs` (lógica pura: `DispatchInput`, `DispatchEstimate`, `MissionDispatchEstimator.Estimate`, `ContractCode`, `RunwayDisplay`, `ElevationDisplay`, com números em `pt-BR`) e os 11 testes unitários em `src/FlightCareer.Tests/Missions/MissionDispatchEstimatorTests.cs`.
- Acrescentar em `src/FlightCareer.UI/ViewModels/MissionDisplayItem.cs` (sem alterar o que já existe, apenas acrescentando propriedades e o bloco de cálculo ao fim de `if (activeAircraft != null)`): dados de origem/destino, código do contrato, estimativa via `FuelPriceService.GetCurrentPrice` + `GroundServiceCalculator.Calculate` + `MissionDispatchEstimator.Estimate`, percentuais/cores da barra e `DispatchWarnings`.
- Editar `src/FlightCareer.UI/ViewModels/MainViewModel.cs` estritamente conforme § 4.3 (`ActiveAircraftSpecsDisplay`, `ActiveAircraftRangeNm`, `OriginRawMetar`, `OriginQnhDisplay`, `OriginWindDisplay` em `InitializeForPilotAsync` e `FetchRealMetarsForMissionsAsync`).
- Acrescentar os novos blocos visuais em `src/FlightCareer.UI/Views/MissionsView.xaml` preservando integralmente todos os elementos existentes.
- Executar build completo, suíte de testes filtrada, conferência de diffs e `missions_golden.json`, atualizar `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md` e gerar commit único.

## O que foi feito
- `src/FlightCareer.Domain/Missions/MissionDispatchEstimator.cs`: criados `DispatchInput`, `DispatchEstimate` e `MissionDispatchEstimator` (`ReserveHours = 0.75`, `DefaultCruiseKts = 110.0`, `DefaultFuelGph = 8.0`, `Estimate`, `ContractCode`, `RunwayDisplay`, `ElevationDisplay`), formatando os números com `CultureInfo.GetCultureInfo("pt-BR")` e gerando os 4 avisos na ordem exata especificada.
- `src/FlightCareer.Tests/Missions/MissionDispatchEstimatorTests.cs`: criados os 11 testes unitários especificados na § 5.
- `src/FlightCareer.UI/ViewModels/MissionDisplayItem.cs`: acrescentadas as propriedades de despacho (`ContractCode`, `OriginName`, `OriginElevationDisplay`, `OriginRunwayDisplay`, `DestElevationFt`, `DestElevationDisplay`, `DestRunwayDisplay`, `HasDispatchEstimate`, `TripFuelDisplay`, `ReserveFuelDisplay`, `TotalFuelDisplay`, `FuelCostDisplay`, `FeesDisplay`, `NetEstimateDisplay`, `NetEstimateColor`, `PayloadPercent`, `PayloadBarValue`, `PayloadBarColor`, `PayloadCapacityDisplay`, `PaxCapacityDisplay`, `DispatchWarnings`, `HasDispatchWarnings`, `FirstDispatchWarning`), inicializando origem/destino/código fora do bloco da aeronave e chamando `FlightCareer.Application.Services.FuelPriceService.GetCurrentPrice` (totalmente qualificado por ambiguidade com `Infrastructure.Services.FuelPriceService`), `GroundServiceCalculator.Calculate` e `MissionDispatchEstimator.Estimate` ao fim do bloco `if (activeAircraft != null)`.
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: adicionados os 5 `[ObservableProperty]` da § 4.3, preenchimento de `ActiveAircraftSpecsDisplay` e `ActiveAircraftRangeNm` em `InitializeForPilotAsync` e preenchimento de `OriginRawMetar`, `OriginQnhDisplay` e `OriginWindDisplay` em `FetchRealMetarsForMissionsAsync`.
- `src/FlightCareer.UI/Views/MissionsView.xaml`: acrescentados `ActiveAircraftSpecsDisplay` no cabeçalho da lista, 5ª linha `FirstDispatchWarning` no cartão, selo `ContractCode` no cabeçalho do painel direito, cartões `ORIGEM (DEP)` e `DESTINO (ARR)`, linhas de METAR bruto da origem e do destino, cartão `PESO & BALANCEAMENTO`, cartão `DEMONSTRATIVO ESTIMADO` e cartão `⚠ ATENÇÃO NO DESPACHO`, mantendo todos os controles e bindings anteriores intactos.
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: atualizados com o novo estado do quadro e resumo da entrega.

## Inventário (o que já existia vs. o que entrou)

### O que já existia e continua intacto
- **Cabeçalho superior (`MissionsView.xaml`, `Grid.Row="0"`):** `CurrentLocation` e botão `OpenFerryWindowCommand` ("VOO DE TRANSLADO (FERRY)").
- **Coluna 0 — Lista de contratos (`Grid.Column="0"`):**
  - Cabeçalho: título `CONTRATOS`, botões `✓` (`ToggleSelectAllBatchCommand`) e `🔄 METAR` (`RefreshMetarsCommand`), linha `Base <ICAO> • <n> disponíveis • <n> no lote`.
  - Filtros e ordenação: `FILTROS ▾`, `LIMPAR` (`ResetFiltersCommand`), `ComboBox` `Ordenar por` (`SortOptions`/`SelectedSortOption`), 7 chips de categoria (`TODOS`, `TÁXI AÉREO`, `LINHA REGIONAL`, `LINHA REGULAR`, `CARGA / SAE`, `INSTRUÇÃO`, `MÉDICA / ESPECIAL`), busca rápida (`SearchQuery`), slider `RAIO` (`MaxDistanceFilter`/`MaxDistanceDisplay`) e checkbox `Carga compatível` (`FilterOnlyCompatiblePayload`).
  - Cartão (`MissionsList` / `DataTemplate`):
    - Linha 1: checkbox (`IsSelectedForBatch`), selo de categoria (`CategoryShortTag`), selo METAR (`WeatherIcon`/`WeatherCategory` + `WeatherTooltip`), selo `URGENTE` (`IsUrgentDeadline`), selo `SOBREPESO` (`IsOverweight`), pagamento (`RewardMoney`) e `$/NM` (`ProfitPerNmDisplay`).
    - Linha 2: `RouteDisplay`, selo MSFS (`HasMsfsAlias`/`MsfsBadgeText`), `DestinationCity`, `DistanceNM`, `HeadingDisplay` e `DestinationTooltip`.
    - Linha 3: `Title`, `PayloadFormatted` e `XpDisplay`.
    - Linha 4: `EteFormatted`, `MinRunwayDisplay`, selo de expiração (`ExpirationDisplay` + `ExpirationTooltip`).
  - Estado vazio (`HasFilteredMissions` invertido) com botão `RESETAR FILTROS`.
- **Coluna 1 — Mapa (`Grid.Column="1"`):** `FlightMapControl` com todos os bindings existentes + barra sobreposta da missão selecionada (`ROTA`, `DIST`, `RUMO`, `ETE`).
- **Coluna 2 — Painel direito (`Grid.Column="2"`):**
  - Cabeçalho `🎯 MISSÃO SELECIONADA` e `RouteDisplay`.
  - Selo categoria + `Title` + selo `SOBREPESO`.
  - Destino detalhado (`DestinationIcaoWithMsfsNotice`, `MsfsBadgeText`, `DestinationCity`, `DestinationTooltip`).
  - `Description` (texto de RP com `ScrollViewer`).
  - 3 cartões: `TEMPO ESTIMADO (ETE)`, `CONSUMO ESTIMADO` (`EstimatedFuelGallons`/`EstimatedFuelLbs`), `DISTÂNCIA CORREDOR` (`DistanceNM`).
  - Grade de métricas: `RUMO`, `PISTA MÍN`, `EXPIRAÇÃO`, `XP ESTIMADO`, `PAGAMENTO` (`RewardMoney` + `ProfitPerNmDisplay`).
  - `DeadlineSummary` e `CargoSummary`.
  - `SITUAÇÃO OPERACIONAL` (4 chips: `CargoPaxDetailChip`, `MinRunwayDisplay`, `RequiredCategoryDisplay`, `FlightRulesDisplay`).
  - Cartão de Meteorologia (`METAR DESTINO (TRANSMISSÃO REAL NOAA) • AO VIVO`, `WeatherSummary`, `ORIGEM: {OriginWeatherDisplay}`).
  - Botão `+ ADICIONAR AO VOO` / `− REMOVER DO VOO` (`ToggleMissionBatchCommand` / `SelectedMissionBatchButtonText`).
  - Cartão `PRÉ-DESPACHO DO VOO` (`BatchSummary.Headline`, `BatchMissions`, totais de PAX/CARGA/BAGAGEM/PAGAMENTO/XP TOTAL e nota do briefing) e CTA `AcceptSelectedMissionsCommand` / `CtaButtonText`.

### Itens novos e onde aparecem
1. **`ActiveAircraftSpecsDisplay`** (e `ActiveAircraftRangeNm` para a 5C): no cabeçalho da lista (Coluna 0, logo abaixo de `Base … disponíveis • … no lote`), em fonte mono 10.5 `#00E5FF` com reticências e `ToolTip`.
2. **`FirstDispatchWarning`** (`⚠ <aviso>`): na 5ª linha do cartão da missão (Coluna 0, `ListBox.ItemTemplate`), visível quando `HasDispatchWarnings == true`, em mono 10 `#FF8A80` com reticências e `ToolTip`.
3. **`ContractCode` (`#XXXXXXXX`)**: no cabeçalho da `MISSÃO SELECIONADA` (Coluna 2), à direita de `RouteDisplay`, em selo `#0B0F14` com borda `#263545` e texto `#00E5FF` Bold 11.
4. **Cartões `ORIGEM (DEP)` e `DESTINO (ARR)`**: na Coluna 2 logo após o destino detalhado, em `Grid` de 2 colunas com ICAO (`#FFB300` na origem, `#00E5FF` no destino), nome (`OriginName`/`DestinationName`) e `ELEV … • PISTA …` (`OriginElevationDisplay`/`OriginRunwayDisplay` e `DestElevationDisplay`/`DestRunwayDisplay`).
5. **METAR bruto (`OriginRawMetar` e `SelectedMissionItem.RawMetar`)**: dentro do cartão de meteorologia (Coluna 2), abaixo de `ORIGEM: {OriginWeatherDisplay}`, ocultando cada linha quando vazia; `OriginQnhDisplay` e `OriginWindDisplay` também ficam expostos em `MainViewModel` para a 5C.
6. **Cartão `PESO & BALANCEAMENTO`**: na Coluna 2 logo após o cartão de METAR (visível quando `HasDispatchEstimate == true`), com `AircraftDisplay`, `PayloadCapacityDisplay` (cor dinâmica `PayloadBarColor`), `ProgressBar` (`PayloadBarValue`, verde/âmbar/vermelha) e 3 mini-cartões: `PASSAGEIROS` (`PaxCapacityDisplay`), `COMB. TOTAL` (`TotalFuelDisplay`, ToolTip `"Viagem {TripFuelDisplay} + reserva de 45 min {ReserveFuelDisplay}"`) e `ETE` (`EteFormatted`).
7. **Cartão `DEMONSTRATIVO ESTIMADO`**: na Coluna 2 logo após `PESO & BALANCEAMENTO` (visível quando `HasDispatchEstimate == true`), com `Pagamento` (`+ RewardMoney`), `Combustível ({TripFuelDisplay})` (`− FuelCostDisplay`), `Taxas no destino` (`− FeesDisplay`), `Manutenção` (`conforme desgaste` itálico) e `RESULTADO ESTIMADO (sem manutenção)` (`NetEstimateDisplay` em `#00E676` ou `#FF5252`).
8. **Cartão `⚠ ATENÇÃO NO DESPACHO`**: na Coluna 2 entre o demonstrativo e o botão adicionar/remover (visível quando `HasDispatchWarnings == true`), exibindo a lista completa `DispatchWarnings`.

## Diff de `MainViewModel.cs`
```diff
diff --git a/src/FlightCareer.UI/ViewModels/MainViewModel.cs b/src/FlightCareer.UI/ViewModels/MainViewModel.cs
index bb71832..087a08b 100644
--- a/src/FlightCareer.UI/ViewModels/MainViewModel.cs
+++ b/src/FlightCareer.UI/ViewModels/MainViewModel.cs
@@ -81,6 +81,11 @@ namespace FlightCareer.UI.ViewModels
         public ObservableCollection<MissionDisplayItem> BatchMissions { get; } = new();
         [ObservableProperty] private MissionBatchSummary _batchSummary = MissionBoardText.Batch(Array.Empty<MissionBatchEntry>());
         [ObservableProperty] private string _originWeatherDisplay = "METAR da origem: consultando...";
+        [ObservableProperty] private string _activeAircraftSpecsDisplay = "Sem aeronave ativa";
+        [ObservableProperty] private double _activeAircraftRangeNm;
+        [ObservableProperty] private string _originRawMetar = string.Empty;
+        [ObservableProperty] private string _originQnhDisplay = "—";
+        [ObservableProperty] private string _originWindDisplay = "—";
 
         public string MaxDistanceDisplay => MaxDistanceFilter >= 990 ? "ILIMITADO" : $"{MaxDistanceFilter:N0} NM";
 
@@ -1216,6 +1221,29 @@ namespace FlightCareer.UI.ViewModels
             var activeAircraft = pilot.Hangar.FirstOrDefault(a => a.Id == pilot.ActiveAircraftId);
             if (activeAircraft != null)
             {
+                var activeType = activeAircraft.AircraftType;
+                var specParts = new List<string>();
+                var prefix = activeAircraft.Prefix?.Trim();
+                var model = activeType?.Model?.Trim();
+                if (!string.IsNullOrEmpty(prefix)) specParts.Add(prefix);
+                if (!string.IsNullOrEmpty(model)) specParts.Add(model);
+                if (activeType != null)
+                {
+                    if (activeType.MaxPayloadLbs > 0 && activeType.MaxPax > 0)
+                        specParts.Add($"CAP {activeType.MaxPayloadLbs:N0} lb / {activeType.MaxPax} PAX");
+                    else if (activeType.MaxPayloadLbs > 0)
+                        specParts.Add($"CAP {activeType.MaxPayloadLbs:N0} lb");
+                    else if (activeType.MaxPax > 0)
+                        specParts.Add($"{activeType.MaxPax} PAX");
+
+                    if (activeType.RangeNM > 0)
+                        specParts.Add($"ALC {activeType.RangeNM:N0} NM");
+                    if (activeType.CruiseSpeedKts > 0)
+                        specParts.Add($"{activeType.CruiseSpeedKts} KT");
+                }
+                ActiveAircraftSpecsDisplay = specParts.Count > 0 ? string.Join(" · ", specParts) : "Sem aeronave ativa";
+                ActiveAircraftRangeNm = activeType?.RangeNM ?? 0;
+
                 CurrentAirportICAO = activeAircraft.CurrentLocationICAO;
                 if (pilot.CurrentAirportICAO != CurrentAirportICAO)
                 {
@@ -1225,6 +1253,8 @@ namespace FlightCareer.UI.ViewModels
             }
             else
             {
+                ActiveAircraftSpecsDisplay = "Sem aeronave ativa";
+                ActiveAircraftRangeNm = 0;
                 CurrentAirportICAO = pilot.CurrentAirportICAO;
             }
 
@@ -1372,10 +1402,16 @@ namespace FlightCareer.UI.ViewModels
                         if (metars.TryGetValue(CurrentAirportICAO, out var originMetar))
                         {
                             OriginWeatherDisplay = $"{CurrentAirportICAO} {originMetar.FlightCategory} · {MissionBoardText.Wind(originMetar.WindDir, originMetar.WindSpeedKt, originMetar.WindGustKt)}";
+                            OriginRawMetar = originMetar.RawMetar ?? string.Empty;
+                            OriginQnhDisplay = originMetar.AltimeterHpa is double q ? $"{q:F0} hPa" : "—";
+                            OriginWindDisplay = MissionBoardText.Wind(originMetar.WindDir, originMetar.WindSpeedKt, originMetar.WindGustKt);
                         }
                         else
                         {
                             OriginWeatherDisplay = $"{CurrentAirportICAO}: METAR indisponível";
+                            OriginRawMetar = string.Empty;
+                            OriginQnhDisplay = "—";
+                            OriginWindDisplay = "—";
                         }
                     }
                 });
```

## Critérios de aceite
- [x] 1. `dotnet build src/FlightCareer.slnx` com **0 erros**; `dotnet test src/FlightCareer.Tests` **1.514/1.514 aprovados** (saída filtrada).
- [x] 2. `missions_golden.json` igual (`git diff --exit-code -- src/FlightCareer.Tests/Missions/Golden/missions_golden.json` retornou código 0).
- [x] 3. Diff do `MainViewModel.cs` contém apenas a § 4.3 (colado acima); `MissionDisplayItem.cs` contém somente acréscimos (nenhuma linha existente alterada além da inserção ao fim do bloco `if (activeAircraft != null)`).
- [x] 4. **Inventário:** confirmado acima que tudo o que o painel e o cartão mostravam antes continua lá, com lista de cada item novo e onde aparece.
- [x] 5. Lista para o usuário conferir na tela incluída abaixo.
- [x] 6. Declaração explícita de não conferido visualmente na tela, não testado no MSFS e caráter estimativo do demonstrativo incluída abaixo.
- [x] 7. `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados conforme especificado.
- [x] 8. Relatório `docs/reviews/QUADRO-MAPA-5B-relatorio.md` criado com a checklist de `docs/agents/ORQUESTRACAO.md` item a item.
- [x] 9. Um commit: `feat(missions): dados de despacho no quadro (QUADRO-MAPA-5B)` apenas com os arquivos da tarefa.

## Checklist de `docs/agents/ORQUESTRACAO.md`
- [x] 1. **Escopo:** apenas os arquivos da spec (`MissionDispatchEstimator.cs`, `MissionDispatchEstimatorTests.cs`, `MissionDisplayItem.cs`, `MainViewModel.cs`, `MissionsView.xaml`, `missoes-quadro.md`, `CHANGELOG.md` e este relatório); nenhum arquivo de § 4.5 (`FlightMapControl`, regras de aceite, `FlightService`, `FuelPriceService`, `GroundServiceCalculator`, catálogos, `missions_golden.json`, briefing, HUD) foi tocado.
- [x] 2. **Critérios de aceite:** todos os itens 1–9 verificados por build, testes, `git diff` e inspeção direta dos arquivos editados.
- [x] 3. **Regras de `AGENTS.md` › 5 e 6:** lógica pura em `FlightCareer.Domain/Missions/MissionDispatchEstimator.cs`, sem `new Random()`, sem alteração em `SimConnect`/`SimTelemetry`/banco e sem `catch {}` novo.
- [x] 4. **Testes novos:** 11 testes em `MissionDispatchEstimatorTests` cobrindo cálculos de viagem/reserva/total, valores padrão quando zero, tempo mínimo, custo/taxas/resultado, percentual de carga (normal e máximo zero), os 4 avisos na ordem com texto exato em `pt-BR`, ausência de avisos quando válido ou alcance/pista desconhecidos, `ContractCode`, `RunwayDisplay` e `ElevationDisplay`.
- [x] 5. **Build e testes:** `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 1.514 aprovados, 0 falhas.
- [x] 6. **Documentação e declaração:** `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados; limitações de conferência visual, MSFS e estimativa declaradas abaixo.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)` (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests`: **1.514 aprovados, 0 falhas, 0 ignorados** (`49 s`).
- `dotnet test src/FlightCareer.Tests --no-build --filter "FullyQualifiedName~MissionDispatchEstimatorTests"`: **11 aprovados, 0 falhas**:
  - `Estimate_CombustivelViagemReservaETotal`
  - `Estimate_PadroesQuandoZero`
  - `Estimate_TempoMinimo`
  - `Estimate_CustoTaxasEResultado`
  - `Estimate_PercentualDeCarga`
  - `Estimate_AvisosNaOrdemComTextoExato`
  - `Estimate_SemAvisos`
  - `Estimate_AlcanceOuPistaDesconhecidos_SemAviso`
  - `ContractCode_OitoHexMaiusculos`
  - `RunwayDisplay_Formatos`
  - `ElevationDisplay_Formatos`

## Lista para o usuário conferir na tela
- Aeronave ativa no topo da lista de contratos com prefixo, modelo, `CAP`, `ALC` e `KT` (ou `"Sem aeronave ativa"` quando não houver).
- 5ª linha `⚠ ...` no cartão da missão quando houver aviso de despacho (sobrepeso, fora do alcance, pista curta ou carga perigosa com passageiros).
- Selo do código do contrato (`#XXXXXXXX`) no cabeçalho do painel direito junto da rota.
- Cartões `ORIGEM (DEP)` e `DESTINO (ARR)` com ICAO, nome completo, elevação e comprimento/pavimento da pista.
- Linhas de METAR bruto de origem e de destino dentro do cartão de meteorologia (ocultas quando vazias).
- Cartão `PESO & BALANCEAMENTO` com barra de carga (verde ≤ 85%, âmbar > 85% até 100%, vermelha > 100%), passageiros × assentos, combustível total e ETE.
- Tooltip do mini-card `COMB. TOTAL` detalhando `"Viagem X gal + reserva de 45 min Y gal"`.
- Cartão `DEMONSTRATIVO ESTIMADO` com pagamento, combustível, taxas no destino, manutenção `"conforme desgaste"` e `"RESULTADO ESTIMADO (sem manutenção)"` em verde (≥ 0) ou vermelho (< 0).
- Cartão `⚠ ATENÇÃO NO DESPACHO` listando todos os avisos quando houver (sem impedir o aceite do contrato).
- Todos os elementos e ações anteriores do quadro seguem presentes e funcionais.

## Não testado
- **Visual não conferido na tela** do aplicativo (layout dos novos cartões, barra de carga, quebra de linha de METAR bruto e tooltips).
- **Nada testado no MSFS.**
- **Valores do demonstrativo são estimativa:** usam consumo nominal, preço de combustível da origem e taxas estimadas do destino sem estacionamento; o fim de voo continua calculando os valores reais (`FlightService`).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. Nota técnica de compilação: `MissionDisplayItem.cs` possuía ambiguidade de namespace entre `FlightCareer.Application.Services.FuelPriceService` e `FlightCareer.Infrastructure.Services.FuelPriceService`, resolvida qualificando explicitamente `FlightCareer.Application.Services.FuelPriceService.GetCurrentPrice(...)` sem alterar outros arquivos.
