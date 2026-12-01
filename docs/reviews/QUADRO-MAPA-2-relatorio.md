# QUADRO-MAPA-2 — Pinos por grupo e estado, missão local no ponto e cartão de hover

**Branch:** `feat/quadro-mapa-2` · **Commit:** pendente (ajustes pós-conferência na tela aguardando nova validação) · **Data:** 2026-11-29

## O que foi feito
- [MissionPinLayout.cs](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.Domain/Missions/MissionPinLayout.cs): implementados `MissionPinGroup`, `MissionPinInput`, `MissionPinPlacement`, `ScreenPin`, `PinCluster` e `MissionPinLayout` (`GroupOf`, `IsLocal`, `PointOfInterest`, `Place`, `Cluster`, `ExtractStopIcaos`, `PinLabel`, `RouteDisplay`, `ClusterLabel`) em lógica pura de domínio.
- [MissionPinLayoutTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.Tests/Missions/MissionPinLayoutTests.cs): 34 casos (19 iniciais + 15 dos novos rótulos de pino, itinerário ida-e-volta/local e bolha de aeródromo).
- [MissionDisplayItem.cs](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.UI/ViewModels/MissionDisplayItem.cs): adicionadas `RouteDisplay` e `HasIntermediateStops`.
- [MainViewModel.cs](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.UI/ViewModels/MainViewModel.cs): `InitializeForPilotAsync(..., preserveUiState: true)` no timer de 60 s evita recarregar/resetar seleção, lote e mapa quando as missões não mudaram, e `ApplyMissionFilters(preferredSelectedId)` preserva a seleção quando o quadro atualiza.
- [MissionsView.xaml](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.UI/Views/MissionsView.xaml): ligadas `ToggleBatchCommand`, `OriginWeatherText` e `AutoFrameOnRouteChange="False"` no `FlightMapControl`; cabeçalho de rota no painel direito usa `SelectedMissionItem.RouteDisplay`.
- [FlightMapControl.xaml](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.UI/Utils/FlightMapControl.xaml): separados `MissionQuickTooltipPopup` (micro-tooltip de hover sem captura de mouse) e `MissionDetailPopup` (modal completo aberto somente no clique), botão `⊡` (`BtnFitSelection`, visível apenas no quadro) e legenda compacta de estados (`MissionLegendBorder`).
- [FlightMapControl.xaml.cs](file:///C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs): DPs novas (`ToggleBatchCommand`, `OriginWeatherText`, `AutoFrameOnRouteChange`), cache em `RebuildMissionPlacements`, `UpdateMissionClusters` com bolha de aeródromo estilo badge + cluster regional circular + pinos individuais sem hover de bolha, `RenderMissionFan` com círculo por tipo/estado e mini-pílula compacta (distância em NM + pagamento) e duplo clique, `ShowQuickTooltip` (2 linhas + prévia com gota local `GenerateLocalLoopPoints`), `ShowMissionDetailModal` somente no clique (com botão `×` e botão adicionar/remover), rotas do lote em verde (`_batchMissionRoutes`), preservação do leque em atualizações quando o grupo permanece, e enquadramento sob demanda (`FrameSelectedMission`).
- [CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6/docs/CHANGELOG.md) e [missoes-quadro.md](file:///C:/PROJETOS/FLIGHTCAREERV6/docs/sistemas/missoes-quadro.md): histórico e estado atualizados.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)`.
- `dotnet test src/FlightCareer.Tests --no-build --verbosity minimal`: `1496 Passed, 0 Failed, 0 Skipped` (inclui os 34 testes de `MissionPinLayoutTests`).

## Não testado
- Ajustes visuais pós-conferência (rótulos, remoção do hover de bolha, câmera fixa, prévia no hover, botão `⊡` e timer silencioso de 60 s) pendentes de conferência na tela pelo usuário.
- Nada testado no MSFS.
