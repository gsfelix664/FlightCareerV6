# Spec QUADRO-MAPA-4 — Mapa do quadro limpo: um marcador por aeródromo de destino e anel radial paginado no clique

> **ABANDONADA em 2026-11-29 (decisão do usuário). Não executar.** Substituída pelas QUADRO-MAPA-5A e 5B (`docs/plans/quadro-mapa.md` § 4, itens 10 e 11).

> Pedido do usuário (2026-11-29), com um protótipo HTML como referência visual (não precisa ficar igual). **Substitui o visual de pinos, leque, hover e modal da QUADRO-MAPA-2.** Dados do quadro, painel direito, gaveta LISTA, rota e contrato da missão selecionada não mudam. Decisões registradas em `docs/plans/quadro-mapa.md` § 4 (itens 8 e 9).

## 0. Antes de começar
1. **Pré-requisito cumprido:** os ajustes pós-conferência da QUADRO-MAPA-2 estão no commit `d9e9344` do `feat/quadro-mapa-2` (build 0 erros, 1.496 testes). Se `git status` mostrar alterações que não são suas, **PARE e pergunte**.
2. Criar `feat/quadro-mapa-4` a partir do `feat/quadro-mapa-2`. Os números de linha abaixo valem para esse estado (`FlightMapControl.xaml.cs` com 2.755 linhas).

## 1. Objetivo
Cada aeródromo de destino vira um único marcador (ICAO + número de missões para ele), sem hover; o clique abre um anel de tamanho fixo com até 6 missões por página (setas ‹ › e roda do mouse para as demais); só o pino da missão tem hover (tipo, pagamento, distância); sem linha de prévia, sem loop de missão local, sem raios tracejados e sem modal no mapa.

## 2. Decisões que valem
**Do usuário (2026-11-29):**
1. Mapa limpo, com pouca poluição visual.
2. Cada ponto mostra só o aeródromo de destino e o número de missões com destino a ele.
3. Sem hover no aeródromo; o clique abre o radial com no máximo 6 missões; as demais ficam paginadas.
4. Hover só no pino da missão, com tipo, pagamento e distância.
5. Sem linha tracejada para voos locais. Ícones não precisam ser os do protótipo.

**Do Claude (dicas de design aceitas para esta spec):**
6. Agrupar pelo `DestinationICAO` literal. Missão local e ida e volta (destino = origem) entram no marcador da **origem**, que tem cor própria (âmbar = "sai e volta daqui"). Acaba o pino no ponto de interesse do contrato: a área e os pontos do contrato continuam aparecendo **ao selecionar** a missão (`ContractMissions`, sem mudança).
7. Pino da missão só com ícone (a pílula de distância e pagamento sai: isso vai para o hover). Uma cor por significado: ciano = destino, âmbar = sai e volta, verde = adicionada ao voo (com ✓), borda branca e pino maior = selecionada.
8. Clique na missão só seleciona: o painel direito já mostra tudo e tem o botão adicionar/remover. O modal de detalhes no mapa sai. Duplo clique continua adicionando/removendo do voo.
9. Foco: com o anel aberto, os outros marcadores ficam com 35 % de opacidade (continuam clicáveis). O nome completo do aeródromo aparece só no anel aberto, **acima** do anel (embaixo ele colidiria com os pinos de 30° e 150°, como acontece no protótipo).
10. Sem raios tracejados: um círculo fino e translúcido marca a órbita.
11. Ordem no anel: maior pagamento primeiro (a página 1 mostra as melhores).
12. Ícones da fonte de ícones do Windows (`Segoe Fluent Icons`, com `Segoe MDL2 Assets` de reserva, já usada em `RefuelWindow.xaml`), não emoji: o WPF desenha emoji monocromático e com tamanho irregular.
13. O marcador do aeródromo que contém a missão selecionada fica com borda branca mesmo com o anel fechado.
14. Zoom afastado: marcadores sobrepostos viram um círculo com a soma das missões; o clique aproxima (como hoje).

## 3. Fatos já levantados (não redescobrir)
- Só o quadro liga `MissionsSource` (`MissionsView.xaml` l. 90–100). `BriefingView`, `FlightLogsView`, `DebugWindow` e `DebugOverlayWindow` usam o mesmo controle sem missões e **não podem mudar de comportamento**.
- Todas as missões do quadro saem do aeroporto atual (`MainViewModel` l. 500: `m.OriginICAO == currentAirportIcao`). No quadro, `OriginIcao` = `CurrentAirportICAO`. O avião (`_aircraftMarker`, `ZIndex` 200) fica em cima do aeroporto atual, por isso os marcadores do quadro precisam de `ZIndex` > 200 para o da origem ser clicável.
- `MissionDisplayItem` (não mexer): `DestinationICAO`, `DestinationName` (nome do aeródromo; cai no ICAO quando não há nome), `DestLat`/`DestLon` (na missão local = a origem), `FlightTypeDisplay`, `RewardMoney` (formatar `C0`), `DistanceNM`, `IsSelectedForBatch` (notifica `PropertyChanged`), `Mission`.
- `FlightMapControl.xaml.cs`:
  - Campos l. 34–42: `_missionClusterMarkers`, `_expandedFanCenter`, `_suppressNextMapClick`, `_cachedPlacements`, `_subscribedMissionItems`, `_rebuildPlacementsPending`, `_detailModalMission`, `_hoverPreviewRoutes`, `_batchMissionRoutes`.
  - DPs do quadro: `ToggleBatchCommand`, `OriginWeatherText` (só alimenta o modal), `AutoFrameOnRouteChange`.
  - `InitMap` (l. 142; `Unloaded += HideAllPopupsImmediate` na l. 165), `MainMap_OnMapZoomChanged` (l. 175), `FrameSelectedMission` (l. 195, usa `_cachedPlacements`), `OnIcaoChanged` (l. 266), `OnMissionsSourceChanged` (l. 689), `Missions_CollectionChanged` (l. 711), `OnSelectedMissionChanged` (l. 724), `OnOriginWeatherTextChanged` (l. 750).
  - Região `#region Clustering Dinâmico de Missões no Mapa` (l. 1185–2421): `GetActiveOriginPoint`, `RebuildMissionPlacements`, `MissionItem_PropertyChanged`, `UpdateMissionClusters`, `RenderMissionFan`, `GlyphFor`, `ResolvePinVisual`, `GetAnchorTopLeftOnMap`, `ShowQuickTooltip`, `HideQuickTooltip`, `ShowMissionDetailModal`, `RefreshOpenDetailModal`, `PositionPopupNearAnchor`, `HideDetailModalImmediate`, `HideAllPopupsImmediate`, `ClearHoverPreviewRoutes`, `DrawHoverPreviewRoute`, `UpdateBatchRoutes`, `BuildRoutePreviewPoints`, `SmoothArcs`, `GenerateLocalLoopPoints`, `BuildQuickTooltipContent`, `BuildMissionDetailContent`, `MainMap_BackgroundMouseDown`, `SelectMissionFromMap`, `GetMissionCoords`.
  - **Clique (armadilha já corrigida, não regredir):** o GMap captura o mouse no `MouseLeftButtonDown` para arrastar, então todo clique em marcador é tratado no `MouseLeftButtonDown` com `e.Handled = true` e `_suppressNextMapClick = true`. Nunca `MouseLeftButtonUp`, nunca `Button`/`Click` dentro do mapa. `MainMap_BackgroundMouseDown` (registrado com `handledEventsToo`) fecha o anel no clique no fundo.
  - `MainMap.IgnoreMarkerOnMouseWheel = true`: a roda sobre um marcador dá zoom no mapa, a menos que o marcador trate `PreviewMouseWheel` com `e.Handled = true`.
- `FlightMapControl.xaml`: `MissionQuickTooltipPopup` (hover, `IsHitTestVisible=False`), `MissionDetailPopup` (modal), `MissionLegendBorder` (legenda), `BtnFitSelection` (⊡).
- `Domain/Missions/MissionPinFan.cs`: `Offsets(count, minSpacingPx, minRadiusPx)`. Com `minSpacingPx: 0, minRadiusPx: 64` todos os pinos ficam no raio fixo de 64 px, distribuídos por igual a partir do topo, no sentido horário. Não mexer na classe.
- `Domain/Missions/MissionPinLayout.cs`: `GroupOf` (6 grupos), `IsLocal`, `Cluster(pins, thresholdPx)` (centróide correto, testado) continuam em uso.
- `BriefingLegPlanner.ReadStops(mission)` devolve as escalas (usado hoje na rota do lote).

## 4. Arquivos
- **Criar:** `src/FlightCareer.Domain/Missions/MissionAirportGroups.cs` (§ 5.1) e `src/FlightCareer.Tests/Missions/MissionAirportGroupsTests.cs` (§ 6).
- **Mexer:**
  - `FlightMapControl.xaml.cs`: só a região do quadro (l. 1185–2421), os campos e DPs do quadro, os callbacks `OnMissionsSourceChanged`, `Missions_CollectionChanged`, `OnSelectedMissionChanged`, `OnOriginWeatherTextChanged`, `MainMap_OnMapZoomChanged`, `FrameSelectedMission`, a linha do `Unloaded` em `InitMap` e **uma linha** no fim de `OnIcaoChanged` (§ 5.2).
  - `FlightMapControl.xaml`: remover o modal, ajustar o tooltip e a legenda (§ 5.6, § 5.8, § 5.10).
  - `MissionsView.xaml`: só apagar a linha `OriginWeatherText="{Binding OriginWeatherDisplay}"` do `FlightMapControl` (a propriedade continua no VM; o painel usa).
- **Fora do escopo (não tocar):** `MainViewModel`, `MissionDisplayItem`, `MissionPinLayout.cs` e `MissionPinLayoutTests.cs` (nada apagado: `Place`, `PointOfInterest`, `PinLabel` e `ClusterLabel` só deixam de ser chamados pela UI; a limpeza fica para outra tarefa), `MissionPinFan.cs`, `ContractMarkerBuilder`, `UpdateContractVisuals`, `UpdateDestinationRoute`, `UpdateMultiLegRoute`, `ApplyCombinedFraming`, `UpdateAircraftPosition`, `UpdateAirportMarkers`, `UpdateRecordedPath`, `CreateContractMarker`, `CreatePinBadge`, painel direito e gaveta LISTA da `MissionsView`, briefing, HUD, catálogos e `missions_golden.json`.

## 5. Contrato

### 5.1 `Domain/Missions/MissionAirportGroups.cs` (puro, sem WPF)
```csharp
namespace FlightCareer.Domain.Missions;

public sealed record AirportMissionInput(object Key, string? DestinationIcao, double Lat, double Lon, double RewardMoney);

public sealed record AirportMissionGroup(string Icao, double Lat, double Lon, bool IsOrigin, IReadOnlyList<object> Members);

/// <summary>Agrupa as missões do quadro por aeródromo de destino e pagina o anel do mapa.</summary>
public static class MissionAirportGroups
{
    public const int PageSize = 6;
    public static string NormalizeIcao(string? icao);                       // null → ""; Trim + ToUpperInvariant
    public static IReadOnlyList<AirportMissionGroup> Build(IReadOnlyList<AirportMissionInput>? inputs, string? originIcao);
    public static int PageCount(int memberCount, int pageSize = PageSize);  // ≤ 0 → 0; senão teto(memberCount / pageSize)
    public static int WrapPage(int page, int pageCount);                    // pageCount ≤ 0 → 0; senão ((page % n) + n) % n
    public static IReadOnlyList<T> PageItems<T>(IReadOnlyList<T> items, int page, int pageSize = PageSize); // aplica WrapPage antes
    public static int PageOf(int memberIndex, int pageSize = PageSize);     // < 0 → 0; senão memberIndex / pageSize
}
```
Regras de `Build`:
- `inputs` nulo ou vazio → lista vazia.
- Ignora entrada com ICAO normalizado vazio ou com `Lat == 0 && Lon == 0`.
- Agrupa por `NormalizeIcao(DestinationIcao)`. Posição do grupo = a da 1ª entrada desse ICAO (na ordem de entrada).
- `Members`: `RewardMoney` decrescente; empate mantém a ordem de entrada (ordenação estável, `OrderByDescending`).
- `IsOrigin` = ICAO do grupo igual a `NormalizeIcao(originIcao)`; origem vazia → sempre `false`.
- Grupos em ordem ordinal do ICAO (`StringComparer.Ordinal`).

### 5.2 `FlightMapControl`: estado, cache e callbacks
- Campos: trocar `_cachedPlacements` por `private IReadOnlyList<AirportMissionGroup> _cachedGroups = Array.Empty<AirportMissionGroup>();` e `_expandedFanCenter` por `private string? _expandedAirportIcao;` + `private int _radialPage;`. Apagar `_detailModalMission` e `_hoverPreviewRoutes`. Manter os demais.
- `RebuildMissionPlacements` → renomear para `RebuildMissionGroups`. Mantém a troca de assinaturas de `PropertyChanged`. Entrada: `new AirportMissionInput(mdi, mdi.DestinationICAO, mdi.DestLat, mdi.DestLon, mdi.RewardMoney)` para cada `MissionDisplayItem`; `_cachedGroups = MissionAirportGroups.Build(inputs, OriginIcao)`. Se `_expandedAirportIcao` não existir mais em `_cachedGroups`, fechar (`null`, página 0); se existir, manter aberto (o ciclo de 60 s não fecha o anel nem muda a página, só aplica `WrapPage`). Depois `UpdateMissionClusters()` e `UpdateBatchRoutes()`.
- `MissionItem_PropertyChanged`: só reage a `IsSelectedForBatch` → `UpdateMissionClusters(); UpdateBatchRoutes();`. Apagar o ramo de METAR.
- `OnMissionsSourceChanged`: `_expandedAirportIcao = null; _radialPage = 0; map.HideQuickTooltip(); map.RebuildMissionGroups();` (mantém a visibilidade de `BtnFitSelection` e da legenda).
- `Missions_CollectionChanged`: igual, chamando `HideQuickTooltip()` e `RebuildMissionGroups()`.
- `OnSelectedMissionChanged`: a parte da rota não muda. Depois, se `MissionsSource != null`: se o anel está aberto no grupo que contém a nova seleção (`ReferenceEquals`), `_radialPage = PageOf(índice dela em Members)`; então `UpdateMissionClusters()`. **Não** abrir o anel automaticamente. Apagar `RefreshOpenDetailModal()`.
- `OnIcaoChanged`: acrescentar no fim do `if` a linha `if (map.MissionsSource != null) map.RebuildMissionGroups();` (a origem decide qual marcador é âmbar). Nada mais nesse método.
- `MainMap_OnMapZoomChanged`: `HideQuickTooltip(); UpdateMissionClusters();`.
- `InitMap`: `Unloaded += (_, _) => HideQuickTooltip();`.
- Apagar a DP `OriginWeatherText` (registro, propriedade e `OnOriginWeatherTextChanged`).
- `FrameSelectedMission`: trocar a busca em `_cachedPlacements` pelo que hoje é o `else` (`GetMissionCoords(SelectedMission)`).

### 5.3 `UpdateMissionClusters` (reescrever)
1. Remover os marcadores de `_missionClusterMarkers`. `_cachedGroups` vazio → `_expandedAirportIcao = null`, `_radialPage = 0`, sair.
2. Projetar cada grupo com `MainMap.FromLatLngToLocal`. Se `MainMap.Zoom >= MainMap.MaxZoom - 1`, não agrupar (cada grupo sozinho); senão `MissionPinLayout.Cluster(screenPins, 52.0)`.
3. `selectedIcao` = ICAO do grupo que contém `SelectedMission` (`ReferenceEquals`), ou `null`.
4. Se `_expandedAirportIcao` está num cluster com mais de um grupo (ou não existe), fechar (`null`, página 0). `ringOpen` = `_expandedAirportIcao != null`.
5. Para cada cluster: com mais de um grupo → bolha (§ 5.4 C); com um grupo → marcador do aeródromo (§ 5.4 A), ou o anel (§ 5.5) se for o grupo aberto. `dimmed` = `ringOpen` e não é o grupo aberto.

### 5.4 Visual (valores exatos)
Fontes: ICAO e números `JetBrains Mono, Consolas, monospace`; texto `Inter, Segoe UI, sans-serif`; ícones `new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets")`.

| Token | Hex |
|---|---|
| Fundo de marcador | `#F00F172A` |
| Destino (ciano) | `#38BDF8` |
| Origem, sai e volta (âmbar) | `#F59E0B` |
| No voo (verde) | `#10B981` |
| Selecionada | `#FFFFFF` |
| Texto escuro | `#0B1120` |
| Badge de contagem | fundo `#F59E0B`, borda `#0F172A`, texto `#0B1120` |

`accent` do grupo = âmbar se `IsOrigin`, senão ciano.

**A. Marcador de aeródromo (fechado).** `Grid` com `Cursor = Cursors.Hand`, **sem `ToolTip`, sem `MouseEnter`/`MouseLeave`**:
- `Border` MinWidth 44, Height 26, CornerRadius 7, Padding (7,0), Background fundo de marcador, BorderBrush = branco se `group.Icao == selectedIcao`, senão `accent`; BorderThickness 2 se contém a selecionada, senão 1,5. Filho: `TextBlock` com o ICAO, cor `accent`, mono, Bold, 10,5, centralizado.
- Badge (igual ao atual, l. 1339–1361): MinWidth 18, Height 18, CornerRadius 9, Padding (4,0), Margin (0,−8,−8,0), alinhado em cima à direita, texto = `Members.Count`, mono Bold 9,5.
- `Opacity` 0,35 se `dimmed`.
- `GMapMarker` na posição do grupo, `Offset` (−22, −13), `ZIndex` 202 (203 se `IsOrigin`, 204 se contém a selecionada).
- `MouseLeftButtonDown`: `e.Handled = true; _suppressNextMapClick = true; HideQuickTooltip();`; se `e.ClickCount > 1`, sair (o 2º clique de um duplo clique não fecha o anel). Se `_expandedAirportIcao == group.Icao`, fechar (`null`, página 0). Senão abrir: `_expandedAirportIcao = group.Icao;` e `_radialPage` = `PageOf(índice da selecionada em Members)` se a selecionada estiver nesse grupo, senão 0. Depois `UpdateMissionClusters()`. **Não mexer em zoom nem em posição do mapa.**

**B. Centro do anel (marcador aberto).** Mesmo tamanho, offset e badge de A, com Background = `accent`, BorderBrush branco 1,5, texto `#0B1120`, `ZIndex` 207. Mesmo `MouseLeftButtonDown` de A (clicar fecha). Nome do aeródromo num `GMapMarker` à parte, na posição do grupo: `StackPanel` Width 240 (sem Background) com um `Border` centralizado (Background `#E60B1120`, BorderBrush `#1E293B` 1, CornerRadius 4, Padding (6,2)) e `TextBlock` = `(group.Members[0] as MissionDisplayItem)?.DestinationName ?? group.Icao` (Inter Medium 10, `#CBD5E1`, MaxWidth 220, `TextTrimming.CharacterEllipsis`); `IsHitTestVisible = false`; `Offset` (−120, −107) (acima do pino do topo); `ZIndex` 207.

**C. Bolha de vários aeródromos.** Como a atual (l. 1370–1390): círculo 34×34, CornerRadius 17, fundo de marcador, borda ciano 1,8, texto = soma de `Members.Count` dos grupos (branco, mono Bold 11,5); `Offset` (−17, −17); `ZIndex` 201; `Cursor` Hand; sem `ToolTip`; `Opacity` 0,35 se `ringOpen`. `MouseLeftButtonDown`: `e.Handled`, `_suppressNextMapClick`, `HideQuickTooltip()`, `MainMap.Position` = média lat/lon dos grupos do cluster, `MainMap.Zoom += 2`.

**D. Pino de missão (no anel).**
- `Grid` 30×30 (34×34 se selecionada), `Cursor` Hand. Filho: `Border` com CornerRadius 15 (17), Background = verde se `IsSelectedForBatch`, senão `accent`; BorderBrush = branco se selecionada, senão `#6EE7B7` (no voo), `#FDE68A` (origem) ou `#BAE6FD` (destino); BorderThickness 2,5 se selecionada, senão 1,5. Dentro, `TextBlock` com o ícone do grupo (§ 5.11), FontSize 14, cor `#0B1120`, centralizado.
- No voo: selo ✓ por cima (`Border` 14×14, CornerRadius 7, Background `#0B1120`, BorderBrush verde 1, em cima à direita, Margin (0,−4,−4,0), `TextBlock` `""` na fonte de ícones, 8, verde).
- `GMapMarker` em `MainMap.FromLocalToLatLng(centro + deslocamento)`, `Offset` (−15, −15) ou (−17, −17) se selecionada, `ZIndex` 208 (209 se selecionada).
- `MouseEnter` → `ShowQuickTooltip(pino, mdi)`; `MouseLeave` → `HideQuickTooltip()`.
- `MouseLeftButtonDown`: `e.Handled = true; _suppressNextMapClick = true; HideQuickTooltip();`. Se `e.ClickCount == 2`: `ToggleBatchCommand.Execute(mdi)` se `CanExecute`, e sair. Senão `SelectMissionFromMap(...)` como hoje (l. 1646–1650). **Sem modal.**
- `PreviewMouseWheel`: só se o grupo tiver mais de uma página: `e.Handled = true; _radialPage = WrapPage(_radialPage + (e.Delta < 0 ? 1 : -1), pageCount); HideQuickTooltip(); UpdateMissionClusters();`. Com uma página, não tratar (a roda dá zoom).

### 5.5 `RenderRadialRing(AirportMissionGroup group)` (substitui `RenderMissionFan`)
- Raio fixo `R = 64` px (constante no topo da região).
- Órbita: `Ellipse` 128×128, Stroke = `accent` com 25 % de opacidade (`#4038BDF8` ou `#40F59E0B`), StrokeThickness 1, Fill = `accent` com 4 % (`#0A38BDF8` ou `#0AF59E0B`), `IsHitTestVisible = false`, marcador na posição do grupo com `Offset` (−64, −64), `ZIndex` 206. **Sem raios** do centro aos pinos.
- `pageCount = PageCount(Members.Count)`; `_radialPage = WrapPage(_radialPage, pageCount)`; `visible = PageItems(Members, _radialPage)`.
- Deslocamentos: `MissionPinFan.Offsets(visible.Count, minSpacingPx: 0, minRadiusPx: R)`; um pino D por missão visível.
- Centro B e nome B.
- Se `pageCount > 1`, paginador num `GMapMarker` na posição do grupo, `Offset` (−42, 88), `ZIndex` 210: `Border` Width 84, Height 22, Background `#F20F172A`, BorderBrush `accent` 1, CornerRadius 11, com `StackPanel` horizontal centralizado: área "‹" (`Border` 20×20, Background `Transparent`, `Cursor` Hand, `TextBlock` `""` na fonte de ícones, 10, `accent`), texto `$"{_radialPage + 1}/{pageCount}"` (mono Bold 10, `#E2E8F0`, Margin (4,0)), área "›" (`""`). Nas setas, `MouseLeftButtonDown`: `e.Handled`, `_suppressNextMapClick`, `_radialPage = WrapPage(_radialPage ∓ 1, pageCount)`, `UpdateMissionClusters()`. No resto do paginador, `MouseLeftButtonDown` só marca `e.Handled` e `_suppressNextMapClick`. `PreviewMouseWheel` igual ao do pino.

### 5.6 Hover (só no pino da missão)
- `ShowQuickTooltip(FrameworkElement anchor, MissionDisplayItem mdi)`: sem prévia de rota, sem parâmetros de leque. Conteúdo em `BuildQuickTooltipContent(mdi)`:
  - Linha 1 (horizontal): ícone do grupo (fonte de ícones, 11, `#94A3B8`, Margin (0,0,5,0)) + `FlightTypeDisplay` (Inter SemiBold 11, `#E2E8F0`, `CharacterEllipsis`).
  - Linha 2 (horizontal, Margin (0,2,0,0)): `RewardMoney.ToString("C0", CultureInfo.CurrentCulture)` (mono Bold 11, `#34D399`) + `" · "` (`#64748B`) + `$"{DistanceNM.ToString("N0", CultureInfo.CurrentCulture)} NM"` (mono 11, `#CBD5E1`).
  - Nada mais (sem título, rota, ETE, METAR).
- Posição: `PositionPopupNearAnchor(MissionQuickTooltipPopup, MissionQuickTooltipBorder, topo-esquerdo do pino, largura, minW: 0, maxW: 240, fallbackH: 40, preferAbove: true)`.
- XAML: `MissionQuickTooltipBorder` com `MinWidth="0"` e `Padding="8,5"`.
- `HideQuickTooltip()` só fecha o popup.

### 5.7 Linhas no mapa
- Prévia de rota no hover: **apagar** (`DrawHoverPreviewRoute`, `ClearHoverPreviewRoutes`, `_hoverPreviewRoutes`).
- `UpdateBatchRoutes` (missões adicionadas ao voo): percorrer `MissionsSource.OfType<MissionDisplayItem>().Where(m => m.IsSelectedForBatch)`; pontos de `BuildBatchRoutePoints(mdi)` (substitui `BuildRoutePreviewPoints`): origem = `GetActiveOriginPoint()`; com escalas (`BriefingLegPlanner.ReadStops`) → origem + escalas + (origem se local, senão destino), via `SmoothArcs`; sem escalas e não local com destino ≠ (0,0) → `SmoothArcs([origem, destino])`; local sem escalas → **nenhuma linha**. Traço `#8C10B981`, espessura 2, **contínuo** (sem `StrokeDashArray`), `IsHitTestVisible = false`, `ZIndex` 88.
- Apagar `GenerateLocalLoopPoints`.
- A rota da missão selecionada (`UpdateDestinationRoute`) e os visuais do contrato não mudam.

### 5.8 Modal e código morto
- `FlightMapControl.xaml`: apagar o bloco `MissionDetailPopup` inteiro.
- `FlightMapControl.xaml.cs`: apagar `ShowMissionDetailModal`, `RefreshOpenDetailModal`, `HideDetailModalImmediate`, `HideAllPopupsImmediate` (chamadas viram `HideQuickTooltip()`), `BuildMissionDetailContent`, `RenderMissionFan`, `GlyphFor`, `ResolvePinVisual`, `DrawHoverPreviewRoute`, `ClearHoverPreviewRoutes`, `BuildRoutePreviewPoints`, `GenerateLocalLoopPoints` e a DP `OriginWeatherText`. Manter `GetAnchorTopLeftOnMap`, `PositionPopupNearAnchor`, `SmoothArcs`, `SelectMissionFromMap`, `GetMissionCoords`, `GetActiveOriginPoint`, `MainMap_BackgroundMouseDown` (com `_expandedAirportIcao = null; _radialPage = 0;` no lugar de `_expandedFanCenter = null`).
- Conferência obrigatória (colar a saída vazia no relatório):
  `grep -rn "MissionDetail\|_detailModalMission\|GenerateLocalLoopPoints\|HoverPreview\|OriginWeatherText\|_expandedFanCenter\|_cachedPlacements\|HideAllPopupsImmediate\|GlyphFor\|RenderMissionFan" src/FlightCareer.UI --include=*.cs --include=*.xaml`

### 5.9 Sem regra no code-behind
O code-behind só chama `MissionAirportGroups` (grupos, páginas), `MissionPinLayout.GroupOf`/`IsLocal`/`Cluster`, `MissionPinFan.Offsets` e desenha. `IconFor(MissionPinGroup)` (tabela § 5.11) fica no code-behind por ser só visual.

### 5.10 Legenda (`MissionLegendBorder`)
Quatro itens, nesta ordem: `●` `#38BDF8` "Destino"; `●` `#F59E0B` "Sai e volta"; `●` `#10B981` "No voo"; `○` `#FFFFFF` "Selecionada". Resto do estilo igual.

### 5.11 Ícones (`Segoe Fluent Icons`, reserva `Segoe MDL2 Assets`)
| Uso | Código | Nome na fonte |
|---|---|---|
| `Instrucao` | `` | Education |
| `Turismo` | `` | Camera |
| `Passageiros` | `` | Contact |
| `Carga` | `` | Package |
| `TrabalhoAereo` | `` | Repair |
| `Translado` | `` | Airplane |
| Selo "no voo" | `` | CheckMark |
| Setas do paginador | `` / `` | ChevronLeft / ChevronRight |

## 6. Testes (`MissionAirportGroupsTests`, nome → cenário → resultado)
Chaves podem ser `string` ("a", "b"...); não usar o gerador de missões.
- `Build_AgrupaPorDestino_IgnorandoCaixaEEspacos`: "SBJD"(100), " sbjd"(200), "SBMT"(50) → 2 grupos; "SBJD" com 2 membros; ICAO do grupo "SBJD".
- `Build_OrdenaPorPagamentoDecrescente_EmpateMantemOrdem`: a(100), b(300), c(300), d(200), mesmo ICAO → b, c, d, a.
- `Build_MarcaOrigem`: origem " sbsj " → SBSJ `IsOrigin` true e SBJD false; origem `null` → todos false.
- `Build_IgnoraSemIcaoOuSemCoordenada`: ICAO "" ou `null`, ou (0,0) → fora; `inputs` nulo ou vazio → lista vazia.
- `Build_PosicaoDoGrupo_PrimeiraEntrada`: duas entradas do mesmo ICAO com coordenadas diferentes → coordenadas da 1ª.
- `Build_GruposEmOrdemDeIcao`: SBSP, SBGR, SBJD → SBGR, SBJD, SBSP.
- `PageCount_Limites`: 0 → 0; 1 → 1; 6 → 1; 7 → 2; 20 → 4.
- `WrapPage_DaVolta`: (−1, 4) → 3; (4, 4) → 0; (5, 4) → 1; (2, 0) → 0.
- `PageItems_UltimaPaginaParcial`: 20 itens: página 3 → itens 18 e 19; página 0 → 0 a 5; página −1 → igual à página 3.
- `PageOf_Limites`: 0 → 0; 5 → 0; 6 → 1; 19 → 3; −1 → 0.

## 7. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 % (saída filtrada, `AGENTS.md` › 3).
2. `missions_golden.json` **igual**.
3. Relatório com `git diff --stat` e a lista de métodos tocados, criados e apagados no `FlightMapControl.xaml.cs`; nada fora do que a § 4 permite.
4. `grep` da § 5.8 sem resultado.
5. Relatório com esta lista para o **usuário conferir na tela** (nada disso foi visto pelo executor):
   - Zoom afastado: aeródromos sobrepostos viram círculo com a soma; o clique aproxima.
   - Cada aeródromo mostra só ICAO + número; passar o mouse não mostra nada (só a mãozinha).
   - O aeroporto atual aparece em âmbar com as missões locais e de ida e volta.
   - Clique no aeródromo: anel com até 6 ícones, nome acima do anel, demais marcadores apagados; com mais de 6, "‹ n/N ›" embaixo; a roda sobre o anel troca a página sem dar zoom; fora do anel a roda dá zoom.
   - Hover no ícone: só tipo, pagamento e distância; nenhuma linha aparece.
   - Clique no ícone: seleciona (painel direito atualiza, rota e contrato aparecem), sem modal. Duplo clique: adiciona/remove (verde com ✓; linha verde contínua para missão de rota; nenhuma para missão local sem escala).
   - Clique no centro ou no fundo fecha; clique em outro aeródromo troca o anel.
   - Seleção pela LISTA: o marcador do aeródromo ganha borda branca; com o anel aberto naquele aeródromo, ele vai para a página da missão.
   - O ciclo de 60 s não fecha o anel nem muda a página.
   - Briefing, histórico de voos e janelas de depuração com o mapa igual a antes.
6. Relatório declara: nada testado no MSFS; visual não conferido na tela.
7. `docs/CHANGELOG.md`: `## 2026-11-29 - Mapa do quadro limpo: marcador por aeródromo e anel paginado (QUADRO-MAPA-4) (Gemini)`. `docs/sistemas/missoes-quadro.md`: reescrever o parágrafo "Mapa do quadro (2026-11-29)" com o estado novo (marcador por aeródromo de destino via `MissionAirportGroups`, origem em âmbar, anel paginado de 6, hover curto, sem modal; `MissionPinLayout.Place`/`PointOfInterest`/`PinLabel`/`ClusterLabel` sem uso na UI).
8. Relatório em `docs/reviews/QUADRO-MAPA-4-relatorio.md` com a checklist de `docs/agents/ORQUESTRACAO.md` preenchida item a item.
9. Um commit: `feat(missions): mapa do quadro com marcador por aeródromo e anel paginado (QUADRO-MAPA-4)`. `git add` só dos arquivos desta tarefa (nunca `-A`); conferir o branch com `git status` antes.
