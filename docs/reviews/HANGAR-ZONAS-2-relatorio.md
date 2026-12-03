# HANGAR-ZONAS-2 — Lista completa recolhida, busca e panes no topo

**Branch:** feat/hangar-zonas-2 · **Commit:** `feat(hangar): lista de peças recolhida, busca e panes no topo (HANGAR-ZONAS-2)` · **Data:** 2026-12-03

## Plano (antes de codar)
- Criar `Domain/Parts/HangarPartListRules.cs` e `Tests/Parts/HangarPartListRulesTests.cs` com busca sem acento/maiúscula (`NormalizationForm.FormD` sem `NonSpacingMark`), combinação filtro + busca, seleção da primeira categoria com pior estado (`HangarZoneOrder.Rank`), regra de uma categoria por vez (`IsSingleOpen`) e alternância (`ApplyToggle`).
- Extrair o menu `"⋯"` para `UI/Views/Controls/PartMenuHelper.cs` e adicionar o link `"Ver todas as peças ↓"` no rodapé de `HangarZonePanel.xaml(.cs)`.
- Remover `FlaggedParts`/`HasFlaggedParts`/`FlaggedPartViewModel`/`SetFlaggedParts` de `ComponentRowViewModel.cs` e `PilotAircraftWrapper.cs`, substituindo `LoadFlaggedPartsForSelectedAircraftAsync` por `RefreshSelectedAircraftParts` em `HangarViewModel.cs` (sem consulta ao banco, preservando `UpdateReplacementPlans()` e `SyncSelectedZoneState()`), além de persistir o estado da lista no `HangarViewModel` para sobreviver à recarga do mesmo avião e resetar na troca real.
- Reorganizar a coluna central de `HangarView.xaml(.cs)`: panes logo abaixo da faixa de status antes do diagrama, link `"Ver todas as peças ↓"` abaixo do diagrama com rolagem após layout (`DispatcherPriority.Loaded`), cartão recolhível `"TODAS AS PEÇAS"` recolhido por padrão no modo peças (aberto no clássico), busca com `×`/`Esc`, remoção da legenda de 5 cores e chips, palavra do estado nas peças, botão `"Inspecionar"` para peças ocultas, `"⋯"` para peças boas, fonte mínima 11 px e `"Reparar tudo"` como único `HgPrimary` fora do painel de zona.
- Atualizar `docs/sistemas/manutencao-hangar.md` e `docs/CHANGELOG.md`, validar build/testes/diffs e commitar na branch.

## O que foi feito
- `src/FlightCareer.Domain/Parts/HangarPartListRules.cs`: classe pura com `MatchesSearch`, `Matches`, `DefaultExpandedIndex`, `IsSingleOpen` e `ApplyToggle`.
- `src/FlightCareer.Tests/Parts/HangarPartListRulesTests.cs`: 19 execuções de teste (`[Theory]` + `[Fact]`) cobrindo busca sem acento/maiúscula/espaços, combinação filtro+busca, pior estado padrão, modo uma-por-vez e alternância.
- `src/FlightCareer.UI/Views/Controls/PartMenuHelper.cs`: helper compartilhado para abrir o `ContextMenu` de troca preventiva (`Trocar · $`).
- `src/FlightCareer.UI/Views/Controls/HangarZonePanel.xaml(.cs)`: reutiliza `PartMenuHelper` e expõe `ViewAllPartsCommand` com botão link sutil `"Ver todas as peças ↓"` no rodapé fixo.
- `src/FlightCareer.UI/ViewModels/ComponentRowViewModel.cs`: removidos `FlaggedParts`, `HasFlaggedParts`, `SetFlaggedParts`, `HasSecondLine` e `FlaggedPartViewModel`; adicionado callback `_onToggleExpanded`, `GroupKey`, `ApplyFilter` com filtro+busca sem expandir automaticamente sem necessidade, e `IsGoodState` / `ShowDirectReplaceButton` em `PartRowViewModel` (sem ler `Part.Health`).
- `src/FlightCareer.UI/ViewModels/PilotAircraftWrapper.cs`: removida `SetFlaggedParts`; adicionados `PartSearchQuery`, `HasPartSearchQuery`, `ClearPartSearchCommand`, `HasNoMatchingParts`, `IsExpandedAllActive`, `PartListStateChanged`, `ToggleGroupExpanded`, `ApplyDefaultGroupExpansion` (por pior estado ou menor `Range.Mid` no clássico), restauração ao limpar busca/filtro e `CaptureExpandedGroupKeys`/`RestorePartListState`.
- `src/FlightCareer.UI/ViewModels/HangarViewModel.cs`: estado persistente `PartListUiState` preservado em recargas (incluindo passagem de `SelectedAircraft` por `null`), resetado em troca real de aeronave (`_lastSelectedAircraftId`), `IsAllPartsExpanded`, `ToggleAllPartsExpandedCommand`, `ShowAllPartsCommand` com evento `ScrollToAllPartsRequested`, e `RefreshSelectedAircraftParts()` preservando `UpdateReplacementPlans()` e `SyncSelectedZoneState()` sem consulta ao banco.
- `src/FlightCareer.UI/Views/HangarView.xaml(.cs)`: panes em aberto movidas para logo abaixo da faixa de status; link `"Ver todas as peças ↓"` abaixo do diagrama; sanfona renomeada para `"TODAS AS PEÇAS"` recolhida por padrão (aberta no clássico) com busca, `×`, `Esc` limpando a busca sem fechar a zona, `"Nenhuma peça encontrada"`, remoção da legenda de 5 cores e dos chips, palavra do estado nas peças, botões `"Inspecionar"` / `"Trocar · $"` / `"⋯"`, fonte mínima 11 px no cartão técnico, panes e lista, rolagem via `Dispatcher.BeginInvoke(DispatcherPriority.Loaded)` apenas ao acionar `"Ver todas as peças ↓"`, e `"Reparar tudo"` mantido como único `HgPrimary` fora do painel de zona.
- `docs/sistemas/manutencao-hangar.md` e `docs/CHANGELOG.md`: estado do sistema e histórico atualizados.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros — verificado após a edição final (`0 Error(s)`).
- [x] `dotnet test src/FlightCareer.Tests` 100 % aprovados — 1.726/1.726 aprovados (1.707 base + 19 novos casos em `HangarPartListRulesTests`).
- [x] `missions_golden.json` inalterado — verificado via `git status -s` e `git diff --stat`.
- [x] `git diff --stat` restrito aos arquivos do escopo § 3 (+ relatório em `docs/reviews/`).
- [x] `git diff | Select-String '^\+.*\.Health\b'` vazio — verificado após a edição final.
- [x] `UpdateReplacementPlans()` e `SyncSelectedZoneState()` preservados após carga (`LoadFleetAsync`) e troca de avião (`OnSelectedAircraftChanged`) — conferido por revisão em `HangarViewModel.cs` (`RefreshSelectedAircraftParts`).
- [x] Fontes >= 11 px no cartão técnico, panes e `"TODAS AS PEÇAS"`, e `"Reparar tudo"` único `HgPrimary` fora do painel de zona na nova seção — verificado no XAML de `HangarView.xaml`.
- [ ] Conferência visual/interativa no app e voo no MSFS — não executada nesta sessão.

## Build e testes
- `dotnet build src/FlightCareer.slnx`: 0 erros, 0 avisos novos (10 avisos pré-existentes no projeto; eliminados os 4 `MVVMTK0034` após troca para propriedades geradas).
- `dotnet test src/FlightCareer.Tests --no-build`: 1.726 aprovados, 0 falhas, 0 ignorados (novos em `HangarPartListRulesTests`: `MatchesSearch_IgnoraAcentoEMaiuscula` [8], `Matches_BuscaEFiltro_PrecisaDosDois`, `DefaultExpandedIndex_RetornaPrimeiroComPiorEstado`, `IsSingleOpen_SoAtivoSemFiltroSemBuscaESemExpandirTodas` [8], `ApplyToggle_RespeitaSingleOpen`).

## Não testado
- Comportamento visual e de layout na interface WPF do aplicativo (posicionamento das panes no topo, altura e rolagem via `Ver todas as peças ↓`, foco/atalho `Esc` no campo de busca, menu `"⋯"` e bindings `InspectPartCommand`/`CanService` em tempo de execução).
- Fluxo completo integrado com o MSFS 2020/2024 (voo, geração de panes e retorno ao Hangar).

## Dúvidas e decisões para o revisor
- Nenhuma.
