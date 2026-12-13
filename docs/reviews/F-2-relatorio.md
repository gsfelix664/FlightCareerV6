# F-2 — AIRSIM-3: missões só com aeroportos que existem no simulador

**Branch:** feat/f2-missoes-so-simulador · **Commit:** commit único desta entrega · **Data:** 2026-12-13

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Missions/MissionAirports.cs` (`ForBoard` e `ForAccepted`) e `src/FlightCareer.Application/Services/SimAirportAvailability.cs` (`OnlyInSimulator`, `FindMissingAsync`, `FindUnavailableContractsAsync`, `CountOutsideSimulator`).
- Atualizar `MissionGenerator.GenerateMissionsAsync` para limpar do quadro missões não aceitas com aeroporto ausente e retornar quadro vazio se a origem no banco estiver fora do simulador, sem consumir `_random`.
- Alinhar os simuladores de carreira (`CareerProgressionSimulator` e `CareerSimulator`) e os relatórios do `FlightCareer.Replay` (`BoardReporter` com `--db` e contagem no `--coverage`, `RadiusCoverageReporter`, `Program.cs`).
- Atualizar `MainViewModel` e `MissionsView.xaml` para avisar e devolver sem multa contratos aceitos com aeroporto ausente e atualizar `EmptyBoardText` quando a origem sair do simulador.
- Criar testes em `MissionAirportsTests.cs` e `SimAirportAvailabilityTests.cs`, validar build, testes, `board-report --coverage --boards 5`, documentação e commitar.

## O que foi feito
- [MissionAirports.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Domain/Missions/MissionAirports.cs): extração pura de ICAOs em `ForBoard` (origem, destino, todas as escalas, pista STOL) e `ForAccepted` (destino, escalas restantes via `MissionProgressCodec`/`MultiLegContract.RemainingStops`, pista STOL, e origem apenas quando `!ManifestScope.IsAtAircraft`), ignorando `OverflyWaypoints` e tratando JSON inválido com `Debug.WriteLine` sem lançar.
- [SimAirportAvailability.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Application/Services/SimAirportAvailability.cs): `OnlyInSimulator` mantendo a ordem original (ou devolvendo todos sem sincronização), `FindMissingAsync` em lote único (`Contains` com variantes exata/maiúscula sem `ToUpper()` na coluna, `AsNoTracking`), `FindUnavailableContractsAsync` e `CountOutsideSimulator`.
- [MissionGenerator.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Application/Services/MissionGenerator.cs): em `GenerateMissionsAsync`, após expiração e antes do churn, remove missões não aceitas do quadro atual que citem aeroporto ausente e retorna vazio se a origem estiver marcada `IsInSimulator = false` no banco (sem consumir `_random` e preservando aceitas).
- [CareerProgressionSimulator.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Application/Simulation/CareerProgressionSimulator.cs) e [CareerSimulator.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Application/Simulation/CareerSimulator.cs): mantêm `airportLookup` completo e filtram `allAirports` via `SimAirportAvailability.OnlyInSimulator`.
- [BoardReporter.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Replay/BoardReporter.cs), [RadiusCoverageReporter.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Replay/RadiusCoverageReporter.cs) e [Program.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Replay/Program.cs): suporte a `--db` no `board-report`, pulo de origem fora do simulador, filtro de `BoardCache`/gerador com `OnlyInSimulator`, contagem de missões fora do simulador no `--coverage` (com até 10 exemplos) e ajuda atualizada.
- [MainViewModel.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/ViewModels/MainViewModel.cs) e [MissionsView.xaml](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/Views/MissionsView.xaml): alerta `AEROPORTO FORA DO SIMULADOR` (sticky, uma vez por contrato por sessão) com devolução sem multa e sem pagamento (relendo e revalidando do banco em contexto curto), delegação em `RemoveMission` e `EmptyBoardText` ligado ao XAML da linha 663.
- [MissionAirportsTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Tests/Missions/MissionAirportsTests.cs) e [SimAirportAvailabilityTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Tests/Missions/SimAirportAvailabilityTests.cs): 18 novos testes (7 de domínio + 11 de disponibilidade/gerador SQLite em memória).
- [aeroportos-tiers.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/sistemas/aeroportos-tiers.md), [COMANDOS.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/agents/COMANDOS.md) e [CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/CHANGELOG.md): documentação atualizada conforme o escopo.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros (incluindo `FlightCareer.UI`) — verificado após a última alteração de código.
- [x] `dotnet test src/FlightCareer.Tests` e `dotnet test src/FlightCareer.TestPilot.Tests` 100 % aprovados — 2.083/2.083 e 171/171.
- [x] `missions_golden.json` igual — confirmado via `git diff --name-only` e passagem dos testes de golden snapshot.
- [x] `board-report --coverage --boards 5`: `Missões para aeroportos fora do simulador: 0 (tem de ser 0)`
- [x] Relatório declara o que depende do MSFS e da interface — ver seção "Não testado".
- [x] Documentação (`CHANGELOG.md`, `aeroportos-tiers.md`, `COMANDOS.md`) atualizada sem tocar em `HANDOFF.md` nem `BACKLOG.md`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos nos arquivos novos/alterados (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: 2.083 aprovados, 0 falhas, 0 ignorados (`TESTS_EXIT=0`), incluindo os 7 novos testes de `MissionAirportsTests` e os 11 novos testes de `SimAirportAvailabilityTests`.
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 171 aprovados, 0 falhas, 0 ignorados (`TP_EXIT=0`).
- `dotnet run --no-build --project src/FlightCareer.Replay -- board-report --coverage --boards 5 --out <pasta temporária>`: `Missões para aeroportos fora do simulador: 0 (tem de ser 0)` (`BR_EXIT=0`).

## Não testado
- Não testado no MSFS (sincronização real e voo com aeroporto ausente).
- A UI não foi vista na tela (`MainViewModel` alerta sticky, devolução sem multa e `EmptyBoardText` em `MissionsView.xaml`).
- `board-report --coverage --db` com cópia real do `flightcareer.db` (ficará para verificação do revisor).

## Dúvidas e decisões para o revisor
- Nenhuma.
