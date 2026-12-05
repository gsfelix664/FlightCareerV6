# MP-5 — Fim da perna: atalhos no overlay e quadro com capacidade restante

**Branch:** feat/mp-5-fim-perna · **Commit:** (commit único na branch após este relatório) · **Data:** 2026-12-05

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Missions/ManifestFit.cs` com `RemainingCapacity`, `Remaining` (1ª perna de navegação via `BriefingLegPlanner.Plan`), `Fits` (via `ManifestRules.CheckLegs` sem alterar `ManifestRules`) e `FormatRemaining`.
- Estender `AlertToastViewModel`, `AlertOverlayViewModel`, `AlertOverlayService` e `AlertOverlayWindow.xaml` com `IReadOnlyList<AlertAction>?` opcional, mantendo compatibilidade com chamadas existentes.
- Atualizar `MainViewModel.cs` e `MissionsView.xaml` para exibir `RemainingCapacityText`, filtrar por `"Cabe a bordo"` (`FilterOnlyFitsOnboard`), recarregar antes do overlay em `OnFlightFinished` e adicionar os botões `"Quadro local"` e `"Próxima perna"` trazendo a janela principal à frente.
- Criar `src/FlightCareer.Tests/Missions/ManifestFitTests.cs` com todos os cenários da spec, rodar build/testes, manter `missions_golden.json` igual e atualizar documentação.

## O que foi feito
- `src/FlightCareer.Domain/Missions/ManifestFit.cs`: criado `RemainingCapacity(FreeSeats, FreePayloadLbs, CabinLocked)` e `ManifestFit` com `Remaining`, `Fits` (considerando candidato já a bordo por referência ou `Id` e avaliando todas as pernas em `ManifestRules.CheckLegs`) e `FormatRemaining` em `pt-BR`.
- `src/FlightCareer.UI/ViewModels/AlertOverlayViewModel.cs`: criado `AlertAction(Label, Execute)`; `AlertToastViewModel` ganhou `Actions` (vazio por padrão) e `HasActions`; `AlertOverlayViewModel` ganhou sobrecarga `Show(..., IReadOnlyList<AlertAction>? actions)` e `ExecuteActionCommand` (dispensa o toast dono e executa a ação).
- `src/FlightCareer.UI/Services/AlertOverlayService.cs`: adicionada sobrecarga `Show(..., IReadOnlyList<AlertAction>? actions)` preservando a assinatura anterior.
- `src/FlightCareer.UI/Views/AlertOverlayWindow.xaml`: adicionada lista de botões abaixo da mensagem (`HasActions`) estilizada no padrão escuro do overlay.
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: adicionados `_activeAircraftLimits`, `FilterOnlyFitsOnboard` (resetado em `ResetFilters`), `RemainingCapacityText` (atualizado em `InitializeForPilotAsync`, `ActiveMissions.CollectionChanged` e `ApplyMissionFilters`), `BringMainWindowToFront()`, parâmetro opcional `actions` em `ShowFlightMessage` e atalhos `"Quadro local"` / `"Próxima perna"` (quando há contratos a bordo) após `InitializeForPilotAsync` nos ramos `"ESCALA CONCLUÍDA"` e `"VOO CONCLUÍDO"` de `OnFlightFinished`.
- `src/FlightCareer.UI/Views/MissionsView.xaml`: adicionado `TextBlock` para `RemainingCapacityText` abaixo de `ActiveAircraftSpecsDisplay` e checkbox `"Cabe a bordo"` ao lado de `"Carga compatível"` com `Font*` de `Typography.xaml`.
- `src/FlightCareer.Tests/Missions/ManifestFitTests.cs`: criados 10 testes unitários cobrindo `Remaining_*`, `Fits_*` e `FormatRemaining_*`.
- `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/plans/multipernas-manifesto.md`: atualizados com a entrega da MP-5.

## Critérios de aceite
- [x] Build 0 erros; testes 100%, existentes sem edição — verificado com `dotnet build src/FlightCareer.slnx` (0 erros, 0 avisos novos) e `dotnet test src/FlightCareer.Tests` (1.927/1.927 aprovados).
- [x] `missions_golden.json` igual — verificado em `git status`.
- [x] Relatório documentando o que não foi testado na tela/MSFS — seção abaixo.
- [x] `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/plans/multipernas-manifesto.md` atualizados — verificado no diff.
- [x] Um commit: `feat(missions): atalhos no fim da perna e filtro cabe a bordo (MP-5)`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 87 avisos pré-existentes (0 avisos nos arquivos novos/editados).
- `dotnet test src/FlightCareer.Tests`: 1.927 aprovados, 0 falhas, 0 ignorados (novos: 10 testes em `ManifestFitTests.cs`, incluindo todos os 8 pedidos pela spec).

## Não testado
- Execução na tela do WPF e sobre o MSFS: renderização dos botões do overlay (`AlertOverlayWindow.xaml`) por cima do simulador, clique em `"Quadro local"` / `"Próxima perna"`, restauração e ativação da janela principal (`BringMainWindowToFront`), e layout visual de `RemainingCapacityText` e do checkbox `"Cabe a bordo"` em `MissionsView.xaml`.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. `ManifestRules.IsExclusiveBlocking` também foi considerada em `CabinLocked` além de `IsExclusiveCabin` (ambas convergem no catálogo atual).
