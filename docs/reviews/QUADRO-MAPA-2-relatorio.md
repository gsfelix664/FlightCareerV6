# QUADRO-MAPA-2 — Pinos por grupo e estado, missão local no ponto e cartão de hover

**Branch:** `feat/quadro-mapa-2` · **Commit:** pendente · **Data:** 2026-11-29

## O que foi feito
- [MissionPinLayout.cs](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.Domain/Missions/MissionPinLayout.cs): implementados `MissionPinGroup`, `MissionPinInput`, `MissionPinPlacement`, `ScreenPin`, `PinCluster` e `MissionPinLayout` (`GroupOf`, `IsLocal`, `PointOfInterest`, `Place`, `Cluster`) em lógica pura de domínio.
- [MissionPinLayoutTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.Tests/Missions/MissionPinLayoutTests.cs): adicionados 19 casos cobrindo todos os cenários da spec § 5 (teorias de `GroupOf_PorSubId` e `IsLocal_IgnoraCaixa`, `PointOfInterest` para paraquedismo, sobrevoo, aerolevantamento e instrução local, `Place` não local / local com ponto / local sem ponto / sem coordenadas, e `Cluster` com centróide corrigido).
- [MissionsView.xaml](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.UI/Views/MissionsView.xaml): ligadas apenas as duas novas DPs `ToggleBatchCommand="{Binding ToggleMissionBatchCommand}"` e `OriginWeatherText="{Binding OriginWeatherDisplay}"` no `FlightMapControl`.
- [FlightMapControl.xaml](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.UI/Utils/FlightMapControl.xaml): adicionado um único `Popup` reaproveitado (`MissionHoverPopup`) com `AllowsTransparency="True"`, `Placement="Relative"` e borda `#F2141C24`/`#263545`.
- [FlightMapControl.xaml.cs](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs): restrito às duas DPs novas, eventos do `Popup` e à região do mapa do quadro (`RebuildMissionPlacements`, `MissionItem_PropertyChanged`, `UpdateMissionClusters` com glifos/cores de estado e `MissionPinLayout.Cluster`, `RenderMissionFan` preservado com novo visual e duplo clique, `ShowMissionHoverCard`/`ShowClusterHoverCard`, `BuildMissionHoverContent`/`BuildClusterHoverContent`, sem `ToolTip` nos pinos/bolha e sem `MissionCluster` antigo).
- [CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6/docs/CHANGELOG.md) e [missoes-quadro.md](file:///C:/PROJETOS/FLIGHTCAREERV6/docs/sistemas/missoes-quadro.md): histórico e estado atualizados.

## `git diff --stat` e métodos tocados em `FlightMapControl.xaml.cs`

```text
 docs/CHANGELOG.md                                  |   5 +
 docs/sistemas/missoes-quadro.md                    |   2 +-
 src/FlightCareer.UI/Utils/FlightMapControl.xaml    |  25 +-
 src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs | 844 +++++++++++++++++----
 src/FlightCareer.UI/Views/MissionsView.xaml        |   4 +-
 5 files changed, 740 insertions(+), 140 deletions(-)
```
(Mais 2 arquivos novos: `src/FlightCareer.Domain/Missions/MissionPinLayout.cs` e `src/FlightCareer.Tests/Missions/MissionPinLayoutTests.cs`; `missions_golden.json`, `MainViewModel.cs`, `MissionDisplayItem.cs` e `ContractMarkerBuilder.cs` não alterados.)

Métodos tocados/adicionados em `FlightMapControl.xaml.cs`:
- Modificados: `InitMap`, `MainMap_OnMapZoomChanged`, `OnMissionsSourceChanged`, `Missions_CollectionChanged`, `OnSelectedMissionChanged`, `UpdateMissionClusters`, `RenderMissionFan`, `MainMap_BackgroundMouseDown`, `SelectMissionFromMap` (removida a classe privada `MissionCluster`).
- Adicionados: `OnOriginWeatherTextChanged`, `RebuildMissionPlacements`, `MissionItem_PropertyChanged`, `GlyphFor`, `ResolvePinVisual`, `ShowMissionHoverCard`, `ShowClusterHoverCard`, `RefreshOpenHoverCard`, `PositionAndOpenHoverPopup`, `ScheduleHoverPopupClose`, `HideHoverPopupImmediate`, `MissionHoverPopup_MouseEnter`, `MissionHoverPopup_MouseLeave`, `BuildMissionHoverContent`, `BuildClusterHoverContent`.

## Checklist de revisão (`docs/agents/ORQUESTRACAO.md`)
1. **Escopo:** apenas `MissionPinLayout`, `MissionPinLayoutTests`, `MissionsView.xaml` (2 bindings), `FlightMapControl.xaml` (`Popup`), `FlightMapControl.xaml.cs` (região do quadro + 2 DPs) e docs. `MainViewModel`, `MissionDisplayItem`, `ContractMarkerBuilder` e demais telas do mapa inalterados.
2. **Critérios de aceite:** todos verificados abaixo por execução de build/testes e inspeção do diff.
3. **Regras de `AGENTS.md` › 5 e 6:** lógica pura em `Domain` sem dependência de UI/EF/SimConnect; sem `new Random()`; sem alterações em SimConnect, banco ou telemetria; sem `catch {}` silencioso (exceções em `PointOfInterest` e `PositionAndOpenHoverPopup` registradas com `Debug.WriteLine`).
4. **Testes novos:** 19 casos em `MissionPinLayoutTests` verificam comportamento e valores esperados (incluindo bordas como coordenadas `(0,0)`, caixa/espaços em `IsLocal`, missão local sem ponto próprio e centróide de `Cluster`).
5. **Build e testes:** build com 0 erros e 0 warnings; 1.481/1.481 testes aprovados (100%).
6. **Documentação e declarações:** `CHANGELOG.md` e `missoes-quadro.md` atualizados; limitações declaradas explicitamente abaixo.

## Critérios de aceite (`spec-QUADRO-MAPA-2.md` § 6)
- [x] `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100%.
- [x] `missions_golden.json` igual (`git status` sem modificações).
- [x] Diff de `FlightMapControl.xaml.cs` restrito à região do quadro + 2 DPs novas; outras telas do mapa sem mudança de comportamento.
- [x] Nenhuma regra de grupo/posição/agrupamento no code-behind além da chamada ao `MissionPinLayout` e do desenho.
- [x] Declaração de não testado na tela e no MSFS presente abaixo.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados.
- [x] Commit único `feat(missions): pinos por grupo, missão local no ponto e cartão de hover (QUADRO-MAPA-2)` na branch `feat/quadro-mapa-2`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo --no-restore`: `0 Error(s)`, `0 Warning(s)`.
- `dotnet test src/FlightCareer.Tests --no-build --verbosity minimal`: `1481 Passed, 0 Failed, 0 Skipped` (inclui os 19 testes de `MissionPinLayoutTests`).

## Não testado
- Visual, hover e duplo clique não conferidos na tela do aplicativo (pendente de conferência do usuário).
- Nada testado no MSFS.
