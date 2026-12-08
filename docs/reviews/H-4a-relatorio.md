# H-4a — Invariantes de carreira e finalização dupla no piloto de teste

**Branch:** `feat/h-4a-invariantes` · **Data:** 2026-12-08

## Plano (antes de codar)
- Tornar `FlightService.ProcessFlightFinishAsync` `virtual` (apenas essa linha), criar `RecordingFlightService` e expor `FlightService`, `ComponentCatalog` e `LimitResolver` em `FlightPipeline`.
- Adicionar o caos `refinish` em `ChaosSpec` e `ChaosInjector` (sem alterar a linha do tempo) e integrá-lo ao `ReplayRunner` e `ReplayResult` (`AfterRefinish`, `RefinishAttempted`, `RefinishError`).
- Expandir `CareerSnapshot` com `KnownHealth`, `Components`, `Conditions`, `CareerClockUtc`, `MissionCompletedStops`, `MissionPaymentsInDb`, `PaymentCountsForNewMissionTx` (consulta agrupada) e `MaintenanceCost` (plano de peças + componentes).
- Atualizar `FlightAuditor` com `MoneyTolerance = 0.005` (`<`), `horimetro_logbook` (no lugar de `horas_aviao`), `pecas_limites`, `custo_manutencao`, `contrato_pago_uma_vez`, `contrato_falho` e `cenario_refinish`.
- Cobrir com testes unitários e de integração em `InvariantTests.cs` (atualizando `MutationTests.Replay_NoScenario_SameChecksAsBefore`), executar build, testes e replays dos 3 voos gravados, e atualizar documentação.

## O que foi feito
- `src/FlightCareer.Application/Services/FlightService.cs`: adicionado apenas `virtual` em `ProcessFlightFinishAsync` (linha 35).
- `src/FlightCareer.TestPilot/Engine/RecordingFlightService.cs`: novo wrapper de `FlightService` que grava os argumentos da última chamada de `ProcessFlightFinishAsync` em closure, contabiliza `FinishCalls` e expõe `ReplayLastFinishAsync()`.
- `src/FlightCareer.TestPilot/Engine/FlightPipeline.cs`: passa a instanciar `RecordingFlightService` e expor `FlightService`, `ComponentCatalog` e `LimitResolver`.
- `src/FlightCareer.TestPilot/Scenarios/Chaos/ChaosSpec.cs` e `ChaosInjector.cs`: adicionado `ChaosKind.Refinish` (`refinish` sem valor; erro explícito se receber `=valor`), registrado em `ActiveChaos` e `ScenarioLog` sem consumir o `rng` nem alterar a linha do tempo, com `ChaosPlan.Refinish`.
- `src/FlightCareer.TestPilot/Audit/CareerSnapshot.cs`: `PartSnapshot` com `KnownHealth`; novos records `ComponentSnapshot`, `AircraftConditionSnapshot` e `MaintenanceCostSnapshot`; propriedades `CareerClockUtc`, `Conditions`, `Components`, `MissionCompletedStops`, `MissionPaymentsInDb`, `PaymentCountsForNewMissionTx` (consulta única agrupada no EF) e `MaintenanceCost` (`PartReplacementPlanner.Plan` + `ComponentMaintenance.RepairCost`, com `ResolveClassKey` alinhado ao `HangarViewModel`); `TakeAsync` recebe catálogos opcionais no fim.
- `src/FlightCareer.TestPilot/Engine/ReplayModels.cs` e `ReplayRunner.cs`: passados os catálogos do pipeline em todas as chamadas a `CareerSnapshot.TakeAsync` (incluindo `RunCtdRecoveryAsync`); adicionados `AfterRefinish`, `RefinishAttempted` e `RefinishError` com execução da 2ª finalização após `After` quando `--chaos refinish` está ativo e houve `Outcome`.
- `src/FlightCareer.TestPilot/Audit/FlightAuditor.cs`:
  - `MoneyTolerance = 0.005` e comparação `<` em `saldo` (com falha para valores não finitos);
  - `horimetro_logbook` (`AuditClass.Invariante`, tolerância `1e-7` h, aceita `Δhorímetro = 0` em `TotalLoss` exigindo `Δpiloto = Σ logbook`) no lugar de `horas_aviao`;
  - `pecas_limites` e `custo_manutencao` com regra "já estava no banco" comparando chaves com `Before` (rebaixando para `AVISO` se todas pré-existentes);
  - `contrato_pago_uma_vez` e `contrato_falho` logo após `missao_fechada`;
  - `cenario_refinish` em `AddChaosChecks`.
- `src/FlightCareer.TestPilot.Tests/MutationTests.cs` e `InvariantTests.cs`: lista de 24 checks atualizada em `Replay_NoScenario_SameChecksAsBefore`; testes unitários de todas as invariantes e `ChaosSpec` para `refinish`, mais `Replay_ShortFlight_CareerInvariantsOk`, `Replay_ChaosRefinish_DoesNotPayTwice` (`Skip` documentado do achado) e `Replay_ChaosRefinish_ReportsFinding`. Adicionado `[assembly: CollectionBehavior(DisableTestParallelization = true)]` em `InvariantTests.cs` para evitar colisão paralela no arquivo de blackbox compartilhado entre as suítes de integração.
- `docs/agents/COMANDOS.md`, `docs/plans/piloto-teste-automatico.md` (§ 10) e `docs/CHANGELOG.md`: atualizados.

## Achado: `refinish` (finalização dupla)
Ao repetir `ProcessFlightFinishAsync` após o fim do voo com os mesmos argumentos (`--chaos refinish`), o `FlightService` executa novamente toda a finalização sem idempotência (a lista `activeMissions` em memória ainda contém a missão já removida do banco na 1ª chamada, `dbMission` vem `null`, e o serviço lança nova receita, novo registro em `Flights`, e soma horas novamente):
- **Voo curto (`InvariantTests.Replay_ChaosRefinish_ReportsFinding`):** `cenario_refinish` retornou `FALHA` (`Replay_ChaosRefinish_DoesNotPayTwice` marcado com `[Fact(Skip = "achado H-4a: FlightService paga de novo na 2ª finalização")]`).
- **Voo real 06/12 09h14 (`--chaos refinish`):** `cenario_refinish` retornou `FALHA` com `+1 pagamento(s), +1 voo(s), Δsaldo=1124,44, Δhorímetro=0,616667 h` e `Δpiloto=0,616667 h` adicionais na 2ª chamada.

## Medições nos voos gravados
Executados com `--db "..\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db"`:

### 1. `20261206-0914-C172SP_G1000_Passengers-input.jsonl.gz` (06/12 09h14)
```text
Auditoria      : 24 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)
```
| Verificação | Status | Observado |
|---|---|---|
| `saldo` | OK | `1124,44` (3 lançamento(s) novo(s)) |
| `contrato_pago_uma_vez` | OK | `pagamentos da missão no banco: 1` |
| `contrato_falho` | OK | `não se aplica` |
| `horimetro_logbook` | OK | `Δhorímetro=0,616667 h, Δpiloto=0,616667 h, logbook=0,616667 h` |
| `pecas_limites` | OK | `OK` (`73 peça(s), 9 componente(s)`) |
| `custo_manutencao` | OK | `peças R$ 141813,75 (73 itens), componentes R$ 561,13` |

### 2. `20261206-2316-C172SP_G1000_Passengers-input.jsonl.gz` (06/12 23h16 — acidente real / B-12)
```text
Auditoria      : 19 OK | 2 AVISO | 3 FALHA (invariantes quebradas: 1)
```
Falhas já conhecidas do acidente real (B-12): `fim`, `resultado`, `xp`. Nenhuma das 6 checagens novas falhou:

| Verificação | Status | Observado |
|---|---|---|
| `saldo` | OK | `0,00` (0 lançamento(s) novo(s)) |
| `contrato_pago_uma_vez` | OK | `pagamentos da missão no banco: 0` |
| `contrato_falho` | OK | `pagamentos novos=0, missão existe=Sim, escalas 0→0` |
| `horimetro_logbook` | OK | `Δhorímetro=0,000000 h, Δpiloto=0,128884 h, logbook=0,128884 h` (`perda total: horímetro não exigido`) |
| `pecas_limites` | OK | `OK` (`73 peça(s), 9 componente(s)`) |
| `custo_manutencao` | OK | `peças R$ 141813,75 (73 itens), componentes R$ 21050,00` |

### 3. `20261207-0633-Cessna_C152-input.jsonl.gz` (07/12 06h33)
```text
Auditoria      : 24 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)
```
| Verificação | Status | Observado |
|---|---|---|
| `saldo` | OK | `659,84` (3 lançamento(s) novo(s)) |
| `contrato_pago_uma_vez` | OK | `pagamentos da missão no banco: 1` |
| `contrato_falho` | OK | `não se aplica` |
| `horimetro_logbook` | OK | `Δhorímetro=0,300000 h, Δpiloto=0,300000 h, logbook=0,300000 h` |
| `pecas_limites` | OK | `OK` (`73 peça(s), 9 componente(s)`) |
| `custo_manutencao` | OK | `peças R$ 141813,75 (73 itens), componentes R$ 738,79` |

### 4. `20261206-0914-C172SP_G1000_Passengers-input.jsonl.gz --chaos refinish`
```text
Auditoria      : 24 OK | 0 AVISO | 1 FALHA (invariantes quebradas: 1)
```
| Verificação | Status | Observado |
|---|---|---|
| `saldo` | OK | `1124,44` (3 lançamento(s) novo(s)) |
| `contrato_pago_uma_vez` | OK | `pagamentos da missão no banco: 1` |
| `contrato_falho` | OK | `não se aplica` |
| `horimetro_logbook` | OK | `Δhorímetro=0,616667 h, Δpiloto=0,616667 h, logbook=0,616667 h` |
| `pecas_limites` | OK | `OK` (`73 peça(s), 9 componente(s)`) |
| `custo_manutencao` | OK | `peças R$ 141813,75 (73 itens), componentes R$ 575,43` |
| `cenario_refinish` | FALHA | `+1 pagamento(s), +1 voo(s), Δsaldo=1124,44, Δhorímetro=0,616667 h` (`2ª finalização alterou o banco (Δpiloto=0,616667 h).`) |

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx -v q -nologo` com 0 erros e 0 avisos; `dotnet test src/FlightCareer.Tests` 2.003/2.003; `dotnet test src/FlightCareer.TestPilot.Tests` 42 aprovados e 1 ignorado (`Skip` do achado H-4a).
- [x] `missions_golden.json` não modificado (`git diff --stat` verificado).
- [x] Medições nos 3 voos gravados + `09h14 --chaos refinish` executadas e coladas acima.
- [x] Relatório completo em `docs/reviews/H-4a-relatorio.md` com declaração explícita de não testado no MSFS.
- [x] `docs/CHANGELOG.md`, `docs/plans/piloto-teste-automatico.md` § 10 e `docs/agents/COMANDOS.md` atualizados.
- [x] Commit único na branch `feat/h-4a-invariantes` (`feat(testpilot): invariantes de carreira e caos refinish (H-4a)`), sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: 2.003 aprovados, 0 falhas, 0 ignorados (`TESTS_EXIT=0`).
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 42 aprovados, 0 falhas, 1 ignorado (`Replay_ChaosRefinish_DoesNotPayTwice` — achado H-4a) (`TESTPILOT_EXIT=0`).

## Não testado
- Não testado no MSFS ao vivo (toda a execução e os replays ocorreram offline em processo sobre cópia isolada do banco).

## Dúvidas e decisões para o revisor
- **Achado (bug para abrir):** `FlightService.ProcessFlightFinishAsync` não é idempotente quando chamada novamente após o encerramento (paga o contrato de novo, grava outro `Flight` e soma horas novamente ao avião e piloto). Mantido intacto fora do escopo conforme spec § 3.
- **Execução sequencial em `TestPilot.Tests`:** adicionado `[assembly: CollectionBehavior(DisableTestParallelization = true)]` em `InvariantTests.cs` para eliminar a corrida paralela nos arquivos de blackbox (`logs/flights/flight_*.csv`) entre as classes de integração (`MutationTests`, `ChaosTests`, `ShortFlightIntegrationTests`, `InvariantTests`), que compartilham o mesmo `StartUtc`.
