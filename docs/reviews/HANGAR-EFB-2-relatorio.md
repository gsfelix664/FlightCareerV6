# HANGAR-EFB-2 — Tela do Hangar no estilo EFB (diagrama MRO e sanfona)

**Branch:** `feat/hangar-efb-2` · **Commit:** (único da parte 2 na branch) · **Data:** 2026-11-30

## Plano (antes de codar)
- 1. Adicionar `PartDiagramTone` (`Green`, `Lime`, `Amber`, `Red`, `Gray`) e `PartHangarView.DiagramTone(PartDisplayState)` em `FlightCareer.Domain/Parts/PartHangarView.cs`.
- 2. Adicionar a tabela de posições `DiagramPositionFor(ComponentKind)` em `HangarIcons.cs` e expor `DiagramTone`, `DiagramBrush`, `IsDiagramCritical`, `DiagramLeft`/`DiagramTop`, `DiagramTooltip` e `ToggleExpandedCommand` em `ComponentRowViewModel.cs`.
- 3. Adicionar em `PilotAircraftWrapper.cs` a expansão inicial da sanfona (`ApplyDefaultGroupExpansion`), `ExpandAllGroupsCommand`/`CollapseAllGroupsCommand`, `UninspectedPartsHint`, barras de revisão (`OilRemainingFill`/`AnnualRemainingFill`/`IgnitionRemainingFill`/`TboRemainingFill`), propriedades de combustível da frota/tanque (`FuelFillWidth`, `TargetFuelLbs`, `RefuelCostPrice`, `RefuelDeltaLabel`) e `SetFuelTargetCommand` (`+10%`, `50%`, `100%`, sem drenar).
- 4. Criar `src/FlightCareer.UI/Views/Controls/AircraftDiagram.xaml` e `.xaml.cs` com a silhueta do protótipo (`C:\Users\gsfel\Desktop\flightcareer_efb_hangar_frota_manuten_o.html`, linhas 230–246), grade de 20 px, eixo tracejado, nós clicáveis e anel pulsante no vermelho.
- 5. Reescrever `HangarView.xaml` e atualizar `HangarView.xaml.cs` no layout EFB 3 colunas (`26* | 44* | 30*` com `GridSplitter`, rolagem fina de `Themes/Quadro.xaml`), ligando o clique do diagrama à expansão + `BringIntoView`.
- 6. Criar `src/FlightCareer.Tests/Parts/HangarDiagramTests.cs`, rodar `dotnet build` e `dotnet test`, conferir recursos/bindings XAML, atualizar documentação e commitar.

## O que foi feito
- `src/FlightCareer.Domain/Parts/PartHangarView.cs`: enum `PartDiagramTone` e método `DiagramTone(PartDisplayState)` (`Uncertain` → `Gray`, `Broken`/`Red` → `Red`, `Yellow` → `Amber`, `Worn` → `Lime`, `Green` → `Green`).
- `src/FlightCareer.UI/ViewModels/HangarIcons.cs`: tabela `DiagramPositions` e `DiagramPositionFor(ComponentKind)` com as coordenadas do protótipo (Motor 64,85; Seção quente 84,85; Elétrica 105,85; Trem 142,116; Célula 155,42) e fallbacks sem sobreposição para modo clássico.
- `src/FlightCareer.UI/ViewModels/ComponentRowViewModel.cs`: `HangarPalette.ForDiagramTone`, `DiagramTone`, `DiagramBrush`, `IsDiagramCritical`, `DiagramX`/`DiagramY`/`DiagramLeft`/`DiagramTop`, `DiagramTooltip` e `ToggleExpandedCommand`.
- `src/FlightCareer.UI/ViewModels/PilotAircraftWrapper.cs`: `ApplyDefaultGroupExpansion` (abre grupos `Broken`/`Red`/`Yellow` ou o primeiro se todos bons), `ExpandAllGroupsCommand`, `CollapseAllGroupsCommand`, `UninspectedPartsHint`/`UninspectedPartsHintBrush`, propriedades `RemainingFill`/`RemainingEmpty` das 4 barras de revisão/TBO, indicadores de combustível/seguro do cartão da frota, `TargetFuelLbs`/`FuelAmountLbs`/`FuelCapacityLbs`, `RefuelCostPrice`, `RefuelDeltaLabel` e `SetFuelTargetCommand` (sem drenar abaixo de `Aircraft.FuelAmount`).
- `src/FlightCareer.UI/Views/Controls/AircraftDiagram.xaml` e `AircraftDiagram.xaml.cs`: `UserControl` com `DependencyProperty Groups` (sem sobrescrever `DataContext`), grade 20 px, eixo tracejado, paths copiados do protótipo HTML (`#38BDF8` a 45 % / `#0F172A` a 85 %), nós clicáveis com anel pulsante no crítico e evento `GroupClicked`.
- `src/FlightCareer.UI/Views/HangarView.xaml` e `HangarView.xaml.cs`: layout EFB `26* | 44* | 30*` com `GridSplitter` e rolagem fina de `Themes/Quadro.xaml`; coluna esquerda com chips Prontas/Manut./AOG/Saldo, cards da frota e botão para `ShowMarketCommand`; coluna central com cartão técnico, diagrama MRO, barras de revisão, serviços no pátio em 3 colunas (mantendo `Tag` e hover de realce), panes em aberto e sanfona em 1 coluna (sem "Reparar" parcial e sem %, mantendo modo clássico e filtros); coluna direita com abastecimento em tanque único (atalhos `+10 %`, `50 %`, `Cheio`, sem drenar), seguro em 3 planos + cartão DOC (sem $/h de seguro) e cabine conversível; sobreposições "Perda total" e hangar vazio mantidas. Em `HangarView.xaml.cs`, `AircraftDiagram_GroupClicked` expande o grupo, limpa filtro se oculto e executa `BringIntoView()` no item.
- `src/FlightCareer.Tests/Parts/HangarDiagramTests.cs`: testes `DiagramState_UncertainViraCinza` (6 casos via `[Theory]`) e `DiagramState_PiorEstadoDoGrupo`.
- `docs/sistemas/manutencao-hangar.md` e `docs/CHANGELOG.md`: atualizados com o estado da parte 2.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx --no-incremental` com 0 erros e 0 avisos novos nos arquivos alterados (`85 Warning(s)` pré-existentes na solução).
- [x] `dotnet test src/FlightCareer.Tests` 100 % (1.580 aprovados, 0 falhas), incluindo `HangarDiagramTests` (§ 4.4: `DiagramState_UncertainViraCinza` e `DiagramState_PiorEstadoDoGrupo`).
- [x] `missions_golden.json` inalterado (`git diff --name-only` não lista `missions_golden.json` nem arquivos fora do escopo da § 5).
- [x] Conferência estática de `HangarView.xaml` e `AircraftDiagram.xaml`: todos os 30 `StaticResource` estão definidos em `App.xaml` ou `HangarView.xaml`, e todos os caminhos de `{Binding ...}` correspondem a propriedades/comandos existentes nos ViewModels e no controle.
- [ ] Capturas da tela (critério 4 da § 6) — não geradas automaticamente para não abrir o app nem tocar no banco real (`C:\PROJETOS\FLIGHTCAREERV6`); a conferência visual ficou para o usuário.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/manutencao-hangar.md` atualizados.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo --no-incremental`: `0 Error(s)` (85 avisos pré-existentes).
- `dotnet test src/FlightCareer.Tests --no-build --filter "FullyQualifiedName~HangarDiagramTests"`: `Passed: 7, Failed: 0`.
- `dotnet test src/FlightCareer.Tests --no-build`: `Passed! - Failed: 0, Passed: 1580, Skipped: 0, Total: 1580` (novos: 7 testes em `HangarDiagramTests`).

## Não testado
- Conferência visual na tela do app (`HangarView` com aeronave com peças como C152 e sem peças, seguro ativo e vencido, grupo vermelho com anel pulsante e grupo não inspecionado cinza, redimensionamento dos `GridSplitter` e rolagem `BringIntoView` ao clicar nos nós do diagrama).
- Fluxo conectado ao simulador MSFS (`SimConnect`).

## Dúvidas e decisões para o revisor
- **Protótipo HTML:** localizado e lido em `C:\Users\gsfel\Desktop\flightcareer_efb_hangar_frota_manuten_o.html` (somente leitura); os `path` da silhueta e as coordenadas dos nós foram copiados fielmente da § 4.3 e linhas 230–246 do protótipo.
- **Comprimento do `HangarView.xaml` e `PilotAircraftWrapper.cs`:** como o layout inteiro da tela foi reescrito conforme § 4.1, o diff de `HangarView.xaml` e os acréscimos de código somam mais de 300 linhas; mantido em um único commit da parte 2 conforme critério 7 da § 6 (`feat(hangar): ... (HANGAR-EFB-2)`).
- Sem dúvidas impeditivas.
