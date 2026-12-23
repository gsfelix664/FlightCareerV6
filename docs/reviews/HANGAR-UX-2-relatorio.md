# HANGAR-UX-2 — ViewModels e coluna central do Hangar

**Branch:** feat/hangar-ux · **Commit:** (preenchido no resumo final; não editado após commit) · **Data:** 2026-12-22

## Plano (antes de codar)
- Criar `HangarActionRowViewModel.cs` e guardar `ReplaceCost` em `PartRowViewModel` (`ComponentRowViewModel.cs`) para evitar replanejamento de troca individual.
- Atualizar `HangarZoneViewModel.cs` com `StateSummaryText` e `InspectionServices` (um botão por serviço de inspeção com peças incertas na área).
- Ligar `PilotAircraftWrapper.cs` a `HangarDecisionPlanner.Build` via `RebuildDecision()`, expondo `Actions`, `VisibleActions`, `MainAction`, `CertaintyText`, `PartsLine` e `ShowTopRepairAllButton`, mantendo as propriedades legadas para HANGAR-UX-3.
- Atualizar `HangarViewModel.cs` com `RunActionCommand`, `RunInspectionCommand` (removendo `InspectPartCommand`), contagem da frota pelo veredito e reset de `ShowAllActions` na troca de aeronave.
- Refazer apenas a coluna central de `HangarView.xaml(.cs)`, atualizar `HangarZonePanel.xaml(.cs)` e ajustar a linha 1142 de `DebugOverlayWindow.xaml` para `StatusBadgeText`, sem tocar nas colunas laterais.

## O que foi feito
- `src/FlightCareer.UI/ViewModels/HangarActionRowViewModel.cs`: novo ViewModel para ações (`Item`, `Title`, `Detail`, `Tooltip`, `PriorityLabel`, `PriorityBrush`, `ButtonText` com `grátis` no walkaround e preço final com dificuldade nos demais).
- `src/FlightCareer.UI/ViewModels/ComponentRowViewModel.cs`: adicionada propriedade `ReplaceCost` e parâmetro opcional `replaceCost` no construtor de `PartRowViewModel`.
- `src/FlightCareer.UI/ViewModels/HangarZoneViewModel.cs`: adicionados `HangarZoneInspectionServiceViewModel`, `InspectionServices`, `HasInspectionServices` e `StateSummaryText` (`HangarZoneSummary.CountsLabel`; no modo clássico, `{n} em atenção` ou `em bom estado`).
- `src/FlightCareer.UI/ViewModels/PilotAircraftWrapper.cs`: adicionados `Decision`, `RebuildDecision()` (chamado no fim de `UpdateReplacementPlans` nos dois caminhos, `SetOpenDefects`, `Refresh`, setter de `CareerClock` e `OnSelectedPlanIdChanged`), `Actions`, `VisibleActions` (4 primeiras + `ToggleActionsCommand`), `MainAction`, `HasMainAction`, `CertaintyText`, `PartsLine`, `HasPartsLine`, `EngineClassText` em caixa normal e tooltips das barras de revisão (`WalkaroundTooltip`, `OilBarTooltip`, `AnnualBarTooltip`, `IgnitionBarTooltip`, `OverhaulBarTooltip`). `StatusText`, `StatusBadgeText`, `StatusDetail`, `StatusBrush` e `IsCrashed` passam a vir de `Decision`. `ShowTopRepairAllButton` agora exige `HasRepairs` e 2 ou mais ações `RepairDefect`/`ReplacePart`/`RepairComponent`. Propriedades legadas preservadas para a limpeza de HANGAR-UX-3. `UpdateReplacementPlans` passa `replaceCost` para `PartRowViewModel` e `RebuildZones` passa custos de óleo e anual para `UpdateParts`.
- `src/FlightCareer.UI/ViewModels/HangarViewModel.cs`: adicionados `RunInspectionCommand` (substituindo `InspectPartCommand`) e `RunActionCommand` (roteando aos fluxos já existentes); `ReadyCountText`/`MaintenanceCountText` passaram a usar `Decision.Verdict is CanFly or CanFlyWithRemarks`; troca de aeronave redefine `ShowAllActions = false` mantendo a zona aberta em recargas do mesmo avião.
- `src/FlightCareer.UI/Views/Controls/HangarZonePanel.xaml(.cs)`: `InspectPartCommand` renomeado para `RunInspectionCommand`; botão `‹ Áreas` (`Voltar às áreas (Esc)`); bloco de `InspectionServices` no topo da lista de peças; removido botão `"Inspecionar"` por linha de peça (mantido `ReplaceText` para as demais, inclusive `"Inspeção antiga"`); adicionada dica explicativa em `LifeNote` nos dois templates.
- `src/FlightCareer.UI/Views/HangarView.xaml(.cs)`: coluna central refeita com cartão de decisão (borda esquerda na cor de `StatusBrush`, ação principal responsiva via `DecisionMainGrid_SizeChanged`, `Ficha técnica` recolhida por padrão sem siglas), cartão `O que fazer`, painel `Áreas do avião` ao lado do diagrama (`AreasPanel` substituindo `ReviewsPanel` em `DiagramOrReviews_SizeChanged`) e faixa `Revisões` sempre visível abaixo do diagrama (`Walkaround · grátis` + `UniformGrid Rows="1"` com as 4 barras). Adicionado `VerticalContentAlignment="Stretch"` em `HgMaintenanceBarTile` para manter altura uniforme das barras. Colunas esquerda, direita e sobreposições intactas (verificado em `git diff`).
- `src/FlightCareer.UI/Views/DebugOverlayWindow.xaml`: linha 1142 alterada de `StatusText` para `StatusBadgeText`.
- `docs/CHANGELOG.md`: entrada `HANGAR-UX-2` adicionada ao fim.

## Critérios de aceite
- [x] Nenhum texto da coluna central ou `HangarZonePanel.xaml` tem AOG, FOB, TTAF, MRO, TBO, NO-GO, DIFERIDA ou "vida real" fora de dica — verificado com `Select-String` na seção da coluna central e em `HangarZonePanel.xaml` (0 ocorrências).
- [x] Nunca aparecem dois status diferentes para o mesmo avião — faixa de status antiga, selo de aeronavegabilidade e cartão vermelho de panes removidos; `StatusText`, `StatusBadgeText`, `StatusDetail`, `StatusBrush` e `IsCrashed` vêm todos de `Decision`.
- [x] A tela não mostra `Health` real de peça não inspecionada — `RebuildDecision` lê apenas `p.Row.Display.State`, `p.LifeNote` e `p.SourceInspectionKind`, e peças `Uncertain` aparecem apenas como contagem/serviço.
- [x] Sem `FontSize` literal nos arquivos editados e `AutomationProperties.Name` nos botões só com ícone — verificado via regex e por `TipografiaTests` (aprovado); `ReplaceText` preservado em `AutomationProperties.Name` no botão de troca preventiva do `HangarZonePanel.xaml`.
- [x] `Esc` continua fechando a zona — `HangarView_PreviewKeyDown` preservado intacto.
- [x] `InspectPartCommand` removido de toda a UI — verificado com `Select-String` (0 ocorrências).
- [x] Colunas laterais, sobreposições e `missions_golden.json` intactos; `career-stab` não rodado — verificado com `git diff` hunks e `git status`.
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100 % aprovados — ver seção abaixo.
- [ ] Sem erro de binding novo no `Output` em execução — não verificável sem abrir o app.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)` (apenas avisos pré-existentes em `MainViewModel.cs`, `FlightMonitor.cs` e `TestPilot.Tests`; 0 avisos nos arquivos criados ou alterados).
- `dotnet build src/FlightCareer.UI/FlightCareer.UI.csproj --no-restore -v q -nologo` (após desfazer uma linha indevida na coluna esquerda de `HangarView.xaml`): `0 Error(s), 10 Warning(s)` (mesmos avisos pré-existentes).
- `dotnet test src/FlightCareer.Tests --no-build --no-restore --verbosity minimal`: `Passed! - Failed: 0, Passed: 2359, Skipped: 0, Total: 2359, Duration: 1 m 55 s` (inclui `TipografiaTests`; sem testes novos porque `FlightCareer.Tests` não referencia a UI).

## Não testado
- Não testado no app nem no MSFS: renderização WPF real (incluindo largura mínima de 420 px na coluna central e quebra de linha), ausência de erros de binding no `Output`, cliques nas ações/serviços de inspeção, exibição de tooltips no mouse, destaque de hover no diagrama, `Esc` na janela aberta e HUD (`DebugOverlayWindow`).

## Dúvidas e decisões para o revisor
- Na Linha 2 do cartão de decisão, foi usado `Grid` + `DecisionMainGrid_SizeChanged` (quebra em 520 px) em vez de `WrapPanel`, porque em WPF o `WrapPanel` mede filhos com largura infinita e impede a quebra automática de `TextBlock`, podendo cortar texto a 420 px.
- `PartRowViewModel` (em `ComponentRowViewModel.cs`) recebeu a propriedade `ReplaceCost` conforme pedido na seção ViewModels da spec, evitando replanejamento ao montar `HangarDecisionInput`.
