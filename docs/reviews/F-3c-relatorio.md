# F-3c — Pane elétrica do flap por disjuntor (C152 e C172 G1000)

**Branch:** feat/f-3c-disjuntor-flap · **Data:** 2026-12-21

## Plano (antes de codar)
- Adicionar `ElectricalMap` (domínio), `ElectricalMap?` em `AircraftLimitProfile`, `FailureEffect.FlapCircuitOpen`, filtro `RequiresCircuit` em `FailureModeDefinition`/`ModesFor`/`ModesForPart`/`FailureEngine`/`PartFailureEngine`, causa opcional sem sorteio e `HarnessDamagePercent` em `CircuitBreakerFault`/`CircuitBreakerSettings`, e código `FLAP_CIRCUIT` em `DefectCatalog`/`DefectText`.
- Atualizar `component_catalog.json` (`harnessDamagePercent` e modo `electrical.flap_breaker`), `_schema.json`, `cessna-c152.json` (`dataVersion: 11`), `c172sp-g1000.json` (`dataVersion: 6`) e validação no `AircraftLimitCatalogLoader`.
- Estender `SimConnectService` na faixa `6000 + n` (`WatchCircuitBreaker`, `SetCircuitBreaker`, `OnCircuitBreakerReceived`, `InjectDebugBreaker`), adicionar `case FailureEffect.FlapCircuitOpen` vazio em `SimFailureActuator`, integrar `CircuitBreakerFault` no `PersistentFailureService` (incluindo corrida `SaveAsync` × resolução e preservação de `_breakersOpenedInThisLoad` em `Stop()`), repassar `AvailableCircuits` em `PartFlightSession` e conectar tudo no `FlightMonitor` (busca só pelo título).
- Cobrir com testes unitários em `FlightCareer.Tests` e novo `BreakerFailureEffectTests.cs` em `FlightCareer.TestPilot.Tests`.
- Atualizar `docs/sistemas/panes-persistentes.md`, `docs/sistemas/simconnect.md` e `docs/CHANGELOG.md`.

## O que foi feito
- `src/FlightCareer.Domain/Limits/ElectricalMap.cs`: novo record com `Circuits`, `BreakersResettable`, `Source`, constante `FlapMotor = "flapMotor"` e `CircuitIndex(string?)` case-insensitive.
- `src/FlightCareer.Domain/Limits/AircraftLimitProfile.cs`: propriedade `public ElectricalMap? ElectricalMap { get; init; }` no corpo do record (parâmetros posicionais preservados).
- `src/FlightCareer.Domain/Components/ComponentKind.cs`: `FailureEffect.FlapCircuitOpen` adicionado no fim do enum.
- `src/FlightCareer.Domain/Components/ComponentCatalog.cs`: `FailureModeDefinition.RequiresCircuit` e `MatchesCircuits`; `ModesFor` exclui modos com `RequiresCircuit`; `ModesForPart` aceita `availableCircuits` opcional; validação `HarnessDamagePercent < 0`.
- `src/FlightCareer.Domain/Components/FailureEngine.cs` e `src/FlightCareer.Domain/Parts/PartFailureEngine.cs`: repasse opcional de `availableCircuits` / propriedade `AvailableCircuits`.
- `src/FlightCareer.Domain/Components/CircuitBreakerFault.cs`: `CircuitBreakerSettings.HarnessDamagePercent = 20.0` e parâmetro final opcional `BreakerFaultCause? cause = null` sem consumir `IRandomSource`.
- `src/FlightCareer.Domain/Services/DefectCatalog.cs` e `src/FlightCareer.Domain/Services/DefectText.cs`: `FLAP_CIRCUIT` ("Flap sem energia (disjuntor do motor)", `IsGrounding: false`, custo base 300, `Watchdog`), `CodeFor(FlapCircuitOpen)` e texto base em `DefectText.Bases`.
- `src/FlightCareer.Infrastructure/Data/component_catalog.json`: comentário de topo atualizado, `harnessDamagePercent: 20.0` em `circuitBreakers` e modo `electrical.flap_breaker` no fim de `Electrical.failureModes` (`partsOnly: true`, `requiresCircuit: "flapMotor"`, `parts: ["electrical.circuit_breakers_relays"]`, peso 60).
- `src/FlightCareer.Infrastructure/Data/aircraft/_schema.json`, `cessna-c152.json` (`dataVersion: 11`, `breakersResettable: false`, 17 circuitos), `c172sp-g1000.json` (`dataVersion: 6`, `breakersResettable: true`, 14 circuitos sem `gearMotor`) e `AircraftLimitCatalogLoader.cs` (DTO + validação lançando `InvalidDataException` com nome do arquivo).
- `src/FlightCareer.UI/Services/SimConnectService.cs`: faixa `6000 + n` (`CircuitBreakerIdBase`), `_definedCircuitBreakers` limpo em `Disconnect`, `WatchCircuitBreaker`, `SetCircuitBreaker` (`CB:n:1`/`CB:n:0`), `OnCircuitBreakerReceived` e `InjectDebugBreaker`; structs/definições existentes intocados.
- `src/FlightCareer.UI/Services/SimFailureActuator.cs`: apenas `case FailureEffect.FlapCircuitOpen:` vazio com comentário indicando `PersistentFailureService` como dono único.
- `src/FlightCareer.UI/Services/PersistentFailureService.cs`: parâmetros opcionais `random`, `breakerSettings`, `electricalMap`; `OnBreakerEvent`; sorteio único da causa em `DefaultParameterFor` (gravado em `Parameter`; sem mapa ou `BreakersResettable == false` grava `0` sem sorteio); `EnsureFlapBreaker` com retry de 3 s reais; `OnCircuitBreakerReceived` com `SimTimeStep.ToSimSeconds`; resolução assíncrona aguardando `SaveAsync` e impedindo ressuscitação em `WithUnsaved`; `OnAircraftReloaded` sem contar rearme; `ReleaseResolved` fechando o disjuntor (`CB:n:0`) se aberto neste carregamento; `Stop` sem fechar disjuntor.
- `src/FlightCareer.UI/Services/PartFlightSession.cs`: propriedade `AvailableCircuits` repassada ao `PartFailureEngine` no `Begin`.
- `src/FlightCareer.UI/Services/FlightMonitor.cs`: `SimElectricalMap()` usando `FindProfile(_simConnect.CurrentData.Title, null)?.ElectricalMap`, `AvailableCircuits` antes de `_parts.Begin`, e handler `OnBreakerEvent` (blackbox `DISJUNTOR`, alertas `DISJUNTOR REARMADO` e `CHICOTE DANIFICADO` com dano em `ComponentKind.Electrical`).
- Testes em `ElectricalLimitsTests.cs`, `PartFailureModeTests.cs`, `CircuitBreakerFaultTests.cs`, `DefectMappingTests.cs` e novo `BreakerFailureEffectTests.cs`.
- Documentação atualizada em `docs/sistemas/panes-persistentes.md`, `docs/sistemas/simconnect.md` e `docs/CHANGELOG.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros — verificado (`0 Warning(s)`, `0 Error(s)`).
- [x] `dotnet test src/FlightCareer.Tests` 100 % — verificado (2332/2332 aprovados após ajustar features válidas no JSON temporário do teste novo).
- [x] `dotnet test src/FlightCareer.TestPilot.Tests` 100 % — verificado (`213/213` aprovados).
- [x] `missions_golden.json` igual e nenhum teste existente relaxado — verificado via `git diff --stat`.
- [x] Sem execução de `career-stab` ou simulações longas — respeitado.
- [x] Declaração explícita de "não testado no MSFS" — incluída abaixo.
- [x] `docs/CHANGELOG.md`, `docs/sistemas/panes-persistentes.md` e `docs/sistemas/simconnect.md` atualizados.
- [x] Um único commit `feat(components): pane do flap por disjuntor no C152 e C172 G1000 (F-3c)` na branch `feat/f-3c-disjuntor-flap`.

## Build e testes
- `dotnet build src/FlightCareer.slnx`: 0 erros, 0 avisos novos.
- `dotnet test src/FlightCareer.Tests`: 2332 aprovados, 0 falhas (novos: `ElectricalMap_C152EC172_IndicesDoLevantamento`, `ElectricalMap_IndiceInvalido_LancaErro` [4 casos], `ModoComCircuito_SemMapa_NaoEntra`, `ModoComCircuito_ComFlapMotor_Entra`, `CircuitBreakerFault_CausaInformada_NaoConsomeSorteio` [2 casos], e linha `FlapCircuitOpen` em `DefectMappingTests`).
- `dotnet test src/FlightCareer.TestPilot.Tests`: 213 aprovados, 0 falhas (novo `BreakerFailureEffectTests.cs` com 10 testes: `C172_PaneDoFlap_AbreCircuito10`, `C152_AbreCircuito5`, `SemMapa_NaoEnviaComando`, `C172_Transitoria_RearmeResolveNoBanco`, `C172_Persistente_SaltaDeNovoDepoisDoTempo`, `C152_Fechado_ReabreNaHora`, `Recarregar_ReabreSemContarRearme`, `NovoVoo_MantemACausaGravada`, `ReparoNoHangar_FechaODisjuntor`, `InsistirNoRearme_DanificaOChicote`).

## Não testado
- **Não testado no MSFS**, em especial:
  - Corte efetivo do flap pelo circuito `5` no Cessna C152 padrão.
  - Leitura/escrita real de `CIRCUIT BREAKER PULLED:n` pela definição/requisição `6000 + n` no `SimConnectService` (incluindo reconexão e recarga de aeronave).
  - Interação visual dos alertas `DISJUNTOR REARMADO` e `CHICOTE DANIFICADO` e do fluxo completo de reparo no Hangar no app WPF.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. Nota técnica: `PersistentFailureService.Start()` chama `Stop()` antes de `ReleaseResolved(previousOpen)`, portanto `_breakersOpenedInThisLoad` não é limpo em `Stop()`, apenas em `OnAircraftReloaded`, `OnDisconnected`, `Cleared` e `ReleaseResolved`, garantindo que `CB:n:0` seja enviado no reparo via Hangar.
- Nota sobre a primeira rodada do teste `ElectricalMap_IndiceInvalido_LancaErro`: o JSON temporário tinha apenas `["piston", "singleEngine", "fixedGear"]` e falhou em `AircraftFeatures.ValidateCoherence` antes de chegar à validação de `electricalMap`. Acrescentamos `"carbureted"` e `"fixedPitchProp"` no JSON de teste e os 4 casos passaram.
