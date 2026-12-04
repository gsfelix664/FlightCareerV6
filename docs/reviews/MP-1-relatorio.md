# MP-1 — Voo leva só os contratos que estão no aeródromo da aeronave

**Branch:** fix/mp1-manifesto-local · **Commit:** (commit único na branch após este relatório) · **Data:** 2026-12-04

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Missions/ManifestScope.cs` (`ManifestSplit` e `IsAtAircraft`, `Split`, `ElsewhereWarning`) sem alterar schema nem adicionar colunas.
- Filtrar `MainViewModel.StartFlight` para usar `ManifestScope.Split(ActiveMissions, aircraft.CurrentLocationICAO).OnBoard` nas travas e em `StartMonitoring`.
- Atualizar `BriefingViewModel` (`_flightMissions`, `FlightMissions`, `ElsewhereContractsWarning`, totais, roteiro, economia e cartões) e `BriefingView.xaml` (aviso acima de `AcceptedContracts`).
- Criar `src/FlightCareer.Tests/Missions/ManifestScopeTests.cs` com os 9 testes especificados e atualizar `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/plans/multipernas-manifesto.md`.
- Validar build (`dotnet build src/FlightCareer.slnx`) e testes (`dotnet test src/FlightCareer.Tests`), conferir `git diff --stat` e commitar em `fix/mp1-manifesto-local`.

## O que foi feito
- `src/FlightCareer.Domain/Missions/ManifestScope.cs` (novo): `ManifestSplit(OnBoard, Elsewhere)` e métodos estáticos `IsAtAircraft`, `Split` e `ElsewhereWarning` em código puro de domínio. `IsAtAircraft` compara `OriginICAO` com `aircraftLocationIcao` usando `Trim()` e `StringComparison.OrdinalIgnoreCase`, retornando `true` quando o local da aeronave é nulo ou vazio (legado). `Split` ignora não aceitos (`!IsAccepted`) e preserva a ordem de entrada. `ElsewhereWarning` formata singular/plural em português listando no máximo 3 itens e resumindo os demais (`" e mais K."`).
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: em `StartFlight`, calcula `flightMissions = ManifestScope.Split(ActiveMissions, aircraft.CurrentLocationICAO).OnBoard.ToList()` logo após a checagem de interdição e substitui `ActiveMissions` por `flightMissions` nas travas de fase, cabine conversível (2 checagens), carga perigosa (`DangerousGoodsRules.CheckManifest`) e em `_flightMonitor.StartMonitoring`.
- `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`: adicionados `_flightMissions`, `FlightMissions`, `ElsewhereContractsWarning` e `HasElsewhereContractsWarning` (com `OnElsewhereContractsWarningChanged`). Em `RebuildItineraryAndValidateAsync`, após `LoadPilotAndAircraftContextAsync`, usa `HangarAircraftLocation` (quando não vazio e diferente de `"---"`) para separar `AcceptedMissions` via `ManifestScope.Split`, atualiza `_flightMissions`, `ElsewhereContractsWarning`, notificações de totais/`FlightMissions`, `ContractMissions`, o teste de lista vazia, `BriefingLegPlanner.Plan`, cálculo econômico e `AcceptedContracts`. Totais (`TotalManifestWeight`, `TotalPaxCount`, `TotalCargoWeight`, `HasAcceptedMissions`) passaram a refletir `_flightMissions`.
- `src/FlightCareer.UI/Views/BriefingView.xaml`: adicionado `TextBlock` de aviso logo acima de `<ItemsControl ItemsSource="{Binding AcceptedContracts}">` ligado a `ElsewhereContractsWarning` e `HasElsewhereContractsWarning` via `BooleanToVisibilityConverter`, usando `{StaticResource FontBody}` sem `FontSize` literal.
- `src/FlightCareer.Tests/Missions/ManifestScopeTests.cs` (novo): 9 testes unitários xUnit cobrindo todos os cenários da especificação.
- `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/plans/multipernas-manifesto.md`: registro da entrega, regra do sistema e atualização da tabela § 4 e decisões § 6.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros e `dotnet test src/FlightCareer.Tests` 100 % — verificado após todas as alterações de código (`0 Error(s)`, `0 Warning(s)`, `1834` aprovados, `0` falhas).
- [x] `missions_golden.json` inalterado — confirmado em `git status --short` e `git diff --stat`.
- [x] `git diff --stat` mostra apenas os arquivos da spec § 3 (+ este relatório), sem alteração de schema nem nos arquivos fora do escopo (`FlightMonitor.cs`, `FlightService.cs`, `AppDbContext.cs`, `Mission.cs`).
- [x] Relatório declara explicitamente o que não foi testado no app nem no MSFS — seção "Não testado" abaixo.
- [x] Documentação atualizada (`docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md`, `docs/plans/multipernas-manifesto.md`) conforme § 6 da spec.
- [x] Commit único na branch `fix/mp1-manifesto-local` com mensagem `fix(missions): voo leva só os contratos do aeródromo da aeronave (MP-1)`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: 1.834 aprovados, 0 falhas, 0 ignorados (`TEST_EXIT=0`, incluindo os 9 novos testes de `ManifestScopeTests` e `TipografiaTests`).

## Não testado
- Não testado visualmente nem interativamente no aplicativo WPF (`BriefingView`, aviso de contratos em outros aeródromos, troca de aeronave no Hangar e `MainViewModel.StartFlight`).
- Não testado em voo conectado ao MSFS 2020/2024 via SimConnect.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida em aberto.
