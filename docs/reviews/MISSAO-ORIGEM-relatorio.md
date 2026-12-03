# MISSAO-ORIGEM — Contrato com escalas não pode mudar de origem com o avião

**Branch:** fix/missao-origem · **Commit:** `fix(missoes): contrato com escalas mantém a origem (MISSAO-ORIGEM)` · **Data:** 2026-12-03

## Plano (antes de codar)
- Adicionar `MultiLegContract.FollowsAircraft(string? generator, bool isAcceptedInDb)` para permitir atualização de origem/distância seguindo o avião apenas para contratos simples ainda aceitos no banco.
- Proteger os dois trechos de atualização de missões em `FlightMonitor.cs` (`CancelMonitoringAsync` e `UpdateHangarStateAsync`), consultando `dbMission` primeiro e pulando quando `FollowsAircraft` for falso.
- Em `FlightService.ProcessFlightFinishAsync`, quando um voo de contrato multi-perna for invalidado na primeira perna (`ProgressData` nulo), gravar `ProgressData` com 0 escalas e apenas `OriginalOriginIcao`/`OriginalDistanceNm` antes de atualizar a origem, mantendo o cálculo de distância pela rota.
- Criar `MissionOriginRepair` em `FlightCareer.Infrastructure/Services` usando EF para reparar contratos fechados (`vfr_triangle` e `round_trip`) devolvidos ao quadro com origem diferente do destino, ligando na inicialização do `App.xaml.cs`.
- Adicionar testes unitários e de integração (`FollowsAircraft`, `MissionOriginRepairTests` e voo invalidado na 1ª perna em `UndeliveredMissionTests`), atualizar `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`, e validar build e testes.

## O que foi feito
- `src/FlightCareer.Domain/Missions/MultiLegContract.cs`: adicionado `FollowsAircraft(string? generator, bool isAcceptedInDb)` (`isAcceptedInDb && !IsMultiLeg(generator)`).
- `src/FlightCareer.UI/Services/FlightMonitor.cs`: nos trechos de `CancelMonitoringAsync` (~1001) e `UpdateHangarStateAsync` (~1922), passa a buscar `dbMission` primeiro via `FindAsync(mission.Id)`, obtém o generator com `MissionCatalog.Shared.Get(mission.SubId)?.Generator` e ignora atualização em memória e no banco quando `dbMission == null` ou `MultiLegContract.FollowsAircraft(generator, dbMission.IsAccepted)` for falso.
- `src/FlightCareer.Application/Services/FlightService.cs`: em `ProcessFlightFinishAsync` (~434), quando `isFlightInvalidated && isMultiStop`, se `previous == null` grava `ProgressData` com `CompletedStops = 0`, `VisitedWaypoints = []`, `LastSegmentFuelGal = null`, sem violações e com `OriginalOriginIcao`/`OriginalDistanceNm` antes de atualizar `OriginICAO`; também preenche `merged` e `parsedContract` para recalcular `DistanceNM` pela rota restante em vez de linha reta.
- `src/FlightCareer.Infrastructure/Services/MissionOriginRepair.cs` e `src/FlightCareer.UI/App.xaml.cs`: criado reparo idempotente via EF (`RepairAsync`) para missões `IsAccepted = false`, `ProgressData` vazio, `ContractData` válido com escalas, `OriginICAO != DestinationICAO` e generator `vfr_triangle` ou `round_trip`, restaurando `OriginICAO = DestinationICAO` e `DistanceNM = Math.Round(RouteDistanceNm(...), 0)`, carregando aeroportos em lote único e chamado no startup logo após `RepairAirportTextAsync`.
- `src/FlightCareer.Tests/Missions/MultiLegContractTests.cs`, `MissionOriginRepairTests.cs` e `UndeliveredMissionTests.cs`: testes para `FollowsAircraft`, reparo (`vfr_triangle`, `round_trip`, aceita, `multi_stop`, origem = destino, com progresso, idempotência na 2ª execução) e voo invalidado na 1ª perna seguido de cancelamento.
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: estado do sistema e histórico atualizados.

## Verificações solicitadas
- **Geradores fechados (`MissionGenerator.cs`):** confirmado que `CreateVfrTriangleMissionSync` (todas as variantes: `out_and_back`, `triangle`, `triangle_tgl`, `triangle_long`, linhas 1401 e 1521) e `CreateRoundTripMissionSync` (linha 2417) sempre chamam `CreateMissionObjectSync(origin, origin, ...)`, nascendo com `OriginICAO == DestinationICAO`. Ambos entram em `MissionOriginRepair`.
- **Dependências da reescrita no `FlightMonitor` para multi-perna:** confirmado que nada depende dela:
  - Rastreadores: `MultiStopTracker` usa `ContractData.Stops` e `ProgressData`; `OverflyTracker` usa `OverflyWaypoints` (em `vfr_triangle` com `RefElevationFt` próprio e fallback na origem original).
  - Briefing da perna 2: `BriefingViewModel` obtém `originIcao` de `HangarAircraftLocation` (`PilotAircraft.CurrentLocationICAO`) e `BriefingLegPlanner.Plan` encadeia pelas `Stops`; a atualização de `OriginICAO` e `DistanceNM` da perna concluída ocorre em `FlightService.ProcessFlightFinishAsync` (~435-465).
  - "Missões a bordo": `MainViewModel.LoadDataAsync` (~1439) carrega por `m.PilotId == pilot.Id && m.IsAccepted`, sem depender de `OriginICAO`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros (`BUILD_EXIT=0`, 0 avisos novos nos arquivos da tarefa).
- [x] `dotnet test src/FlightCareer.Tests`: 100% aprovados (1.783/1.783, 0 falhas, 0 pulados).
- [x] `missions_golden.json` inalterado (`git status -s` sem modificação).
- [x] Relatório completo em `docs/reviews/MISSAO-ORIGEM-relatorio.md`, entrada no `docs/CHANGELOG.md` (`(MISSAO-ORIGEM) (Gemini)`) e `docs/sistemas/missoes-quadro.md` atualizado.
- [x] Commit único na branch `fix/missao-origem` com mensagem `fix(missoes): contrato com escalas mantém a origem (MISSAO-ORIGEM)` (sem push).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos.
- `dotnet test src/FlightCareer.Tests --no-build`: 1.783 aprovados, 0 falhas, 0 pulados (novos: `FollowsAircraft_AvaliaAceiteETipo` [8 casos], `Repara_CasoReal_VfrTriangle_E_IdempotenteNaSegundaExecucao`, `Repara_RoundTrip_E_NaoTocaEmAceitaMultiStopOuOrigemIgualDestino`, `MultiStop_VooInvalidadoNaPrimeiraPerna_GuardaOrigemOriginalECancelamentoVoltaAEla`).

## Não testado
- Não testado no MSFS (execução em voo real no simulador, gravação periódica de `UpdateHangarStateAsync` durante voo ativo e `CancelMonitoringAsync` com SimConnect ativo).
- Não testado interativamente na interface WPF do aplicativo (`App.OnStartup` com banco real).

## Dúvidas e decisões para o revisor
- Nenhuma.
