# MP-3 — Ordem da rota do manifesto (otimizada + manual)

**Branch:** feat/mp-3-rota · **Commits:** `46fb695` (parte 1) + commit rodada 2 a seguir · **Data:** 2026-12-05 · **Status:** PRONTO

## Plano (antes de codar)
- **Rodada 1 (`46fb695`):** adicionar `Mission.RouteOrder`, coluna `RouteOrder` em `AppDbContext.EnsureSchemaUpdatedAsync`, limpeza em `MultiLegContract.ApplyCancellation`, `RouteOrderPlanner` (`ExactLimit = 7`) e os 10 primeiros testes em `RouteOrderPlannerTests.cs`; parar como `BLOQUEADO` para decisão sobre `BriefingLegPlannerTests.Plan_MultiPernaComTrechoCoincidente_NaoAbsorveSimples` e injeção de `IDbContextFactory<AppDbContext>`.
- **Rodada 2 (após autorização do revisor):**
  1. Atualizar `BriefingLegPlanner.Plan` com a sobrecarga `(accepted, originIcao, airportByIcao)` chamando `RouteOrderPlanner.Order` quando houver lookup e entregando contratos simples já embarcados nas escalas `ContractStop` `full_stop` (valendo com e sem lookup).
  2. Atualizar `BriefingLegPlannerTests.Plan_MultiPernaComTrechoCoincidente_NaoAbsorveSimples` → `Plan_MultiPernaComTrechoCoincidente_EntregaSimplesNaEscala` (`Ordem 1`) e adicionar os 4 testes `Plan_*` da spec § 5 em `RouteOrderPlannerTests.cs`.
  3. Adicionar propriedades de unidade/reordenação em `FlightLegModel`, injetar `IDbContextFactory<AppDbContext>` no `BriefingViewModel`, carregar coordenadas em consulta única e implementar `▲`/`▼` + `"Rota automática"` gravando `RouteOrder` em contexto curto.
  4. Atualizar `MainViewModel` (`BriefingViewModel` ctor, lookup em `AcceptSelectedMissionsAsync` e `StartFlight`, `db.RouteOrder` em `StageMissionStateAsync`, reordenação de `flightMissions` antes de `_flightMonitor.StartMonitoring`).
  5. Validar build/testes completos e atualizar `docs/sistemas/missoes-quadro.md`, `docs/plans/multipernas-manifesto.md` e `docs/CHANGELOG.md`.

## O que foi feito
- **Rodada 1 (`46fb695`):**
  - `src/FlightCareer.Domain/Entities/Mission.cs`: `public int? RouteOrder { get; set; }`.
  - `src/FlightCareer.Infrastructure/Persistence/AppDbContext.cs`: `"ALTER TABLE Missions ADD COLUMN RouteOrder INTEGER NULL;",` em `EnsureSchemaUpdatedAsync`.
  - `src/FlightCareer.Domain/Missions/MultiLegContract.cs`: `mission.RouteOrder = null;` em `ApplyCancellation`.
  - `src/FlightCareer.Domain/Missions/RouteOrderPlanner.cs`: ordenação pura por menor distância (locais na origem primeiro, multi-escala com absorção em `full_stop`, simples agrupados por destino, `RouteOrder` manual crescente, permutação exata lexicográfica até `ExactLimit = 7`, vizinho mais próximo acima, sem coordenada ao fim).
- **Rodada 2:**
  - `src/FlightCareer.Domain/Missions/BriefingLegPlanner.cs`: nova sobrecarga `Plan(IReadOnlyList<Mission> accepted, string originIcao, Func<string, GeoPoint?>? airportByIcao)` delegando o método de 2 argumentos para `airportByIcao: null`; no ramo `ContractStop` com `stopMode == "full_stop"`, contratos simples já embarcados com `DestinationICAO == target.Icao` passam para `Delivered` da escala e saem de `remainingCrossMissions`.
  - `src/FlightCareer.Tests/Missions/BriefingLegPlannerTests.cs`: renomeado e atualizado somente `Plan_MultiPernaComTrechoCoincidente_EntregaSimplesNaEscala` (`Ordem 1`: 2 pernas, `ContractStop` `SBMT→SBSJ` com `Delivered = [mSimples]`, depois `SBSJ→SBMT`). Nenhum outro teste existente alterado.
  - `src/FlightCareer.Tests/Missions/RouteOrderPlannerTests.cs`: adicionados os 4 testes `Plan_SimplesParaEscalaFullStop_EntregueNaEscalaSemPernaRepetida`, `Plan_SimplesParaEscalaTouchAndGo_NaoAbsorve`, `Plan_ComLookup_RotaDeQuatroDestinosNaOrdemOtima` e `Plan_SemLookup_MantemOrdemDeEntrada` (em `Plan_SimplesParaEscalaTouchAndGo_NaoAbsorve`, `multi` e `carga` receberam `routeOrder` 1 e 2 porque `RouteOrderPlanner` otimizaria `[carga, multi]` antes — 60 NM vs 120 NM — e já pousaria em `SNZG`, suprimindo a escala TGL).
  - `src/FlightCareer.UI/ViewModels/FlightLegModel.cs`: adicionados `RouteUnitIndex`, `CanReorder`, `CanMoveUp` e `CanMoveDown`.
  - `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`: injetado `IDbContextFactory<AppDbContext>`, criado `LoadAirportCoordsAsync` (consulta única `AsNoTracking`), mapeadas unidades não locais em `_routeUnits` com `HasManualRouteOrder`, e adicionados `MoveLegUnitUpCommand`, `MoveLegUnitDownCommand` e `ResetRouteOrderCommand` gravando `RouteOrder` em contexto curto e sincronizando entradas rastreadas no `_context`.
  - `src/FlightCareer.UI/Views/BriefingView.xaml`: botão `"Rota automática"` no cabeçalho de `ROTEIRO MULTI-LEG` (visível só quando `HasManualRouteOrder`) e botões `▲`/`▼` (`ToolTip="Antecipar"` / `"Adiar"`) nas pernas que fecham cada unidade não local, usando apenas recursos `FontCaption`/`FontBody`/`FontEmphasis`.
  - `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: passado `_contextFactory` para `BriefingViewModel`, passado lookup de coordenadas nas chamadas de `Plan` em `AcceptSelectedMissionsAsync` e `StartFlight`, copiado `db.RouteOrder = mission.RouteOrder` em `StageMissionStateAsync` e reordenada a lista `flightMissions` na ordem das pernas antes de `_flightMonitor.StartMonitoring`.
  - `docs/sistemas/missoes-quadro.md`, `docs/plans/multipernas-manifesto.md`, `docs/CHANGELOG.md`: atualizados conforme critérios da spec.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com `0` erros e `dotnet test src/FlightCareer.Tests` 100 % aprovado (`1.892/1.892`), com apenas o teste autorizado em `BriefingLegPlannerTests` atualizado.
- [x] `missions_golden.json` inalterado — confirmado por `git diff --stat`.
- [x] `AppDbContext.cs` sem alterações adicionais nesta rodada; `App.xaml.cs` intocado.
- [x] `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/plans/multipernas-manifesto.md` atualizados.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)`, `BUILD_EXIT=0` (11 warnings pré-existentes, 0 novos).
- `dotnet test src/FlightCareer.Tests --no-build`: `1.892` aprovados, `0` falhas, `0` ignorados (`TEST_EXIT=0`; 14 testes novos em `RouteOrderPlannerTests`, incluindo os 4 `Plan_*` da rodada 2).

## Não testado
- Execução visual na tela do app: botões `▲`/`▼`, botão `"Rota automática"`, gravação real de `Mission.RouteOrder` no SQLite ao reordenar e recarga do briefing.
- Execução em voo no MSFS: ordem das missões entregue ao `FlightMonitor.StartMonitoring` e seta/linha do HUD (`NextWaypointResolver`) seguindo a ordem da rota.

## Dúvidas e decisões para o revisor
- Nenhuma pendência aberta após a rodada 2.
