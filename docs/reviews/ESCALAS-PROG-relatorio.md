# ESCALAS-PROG — Progresso de escalas e pontos de reporte guardado entre voos

**Branch:** fix/escalas-progresso · **Commit:** `9a4a853` (Rodada 1: commit novo nesta branch) · **Data:** 2026-11-30

## Plano (antes de codar)
- 1. Criar `MissionProgress` e `MissionProgressCodec` (`Serialize`, `Deserialize`, `Merge`) em `Domain/Missions/MissionProgress.cs` e adicionar `ProgressData` em `Mission`.
- 2. Implementar `MultiStopTracker.RestoreProgress(completedStops, lastSegmentFuelGal)` com verificação de reabastecimento entre voos quando `RequireNoRefuel` está ativo, e `OverflyTracker.RestoreVisited(idents)` aceitando somente alvos configurados.
- 3. Adicionar `"ALTER TABLE Missions ADD COLUMN ProgressData TEXT NULL;"` em `AppDbContext.EnsureSchemaUpdatedAsync`.
- 4. Atualizar `FlightService.ProcessFlightFinishAsync` (com parâmetro opcional `finalFuelGal`) para gravar progresso monotônico em pousos intermediários, preservar em voos invalidados e limpar no retorno ao mercado (e em `ProcessTotalLossAsync`).
- 5. Restaurar `MultiStopTracker` e `OverflyTracker` em `FlightMonitor.StartMonitoring` a partir de `Mission.ProgressData` e passar `finalFuelGal: data.FuelTotalGallons` em `FinalizeFlightAsync`.
- 6. Adicionar testes unitários e de banco antigo em `FlightCareer.Tests`, validar build da solução, testes e documentação.

## O que foi feito
- `src/FlightCareer.Domain/Missions/MissionProgress.cs`: criados `MissionProgress` (`CompletedStops`, `VisitedWaypoints`, `LastSegmentFuelGal`) e `MissionProgressCodec` com `Serialize`, `Deserialize` (texto vazio/inválido retorna `null` com `Debug.WriteLine`) e `Merge` monotônico (mantém maior `CompletedStops`, união de pontos pertencentes à missão e combustível final).
- `src/FlightCareer.Domain/Entities/Mission.cs`: adicionada propriedade `string? ProgressData`.
- `src/FlightCareer.Domain/Missions/MultiStopTracker.cs`: adicionado `RestoreProgress(int completedStops, double? lastSegmentFuelGal)` após `Configure` (ajusta `_currentStopIndex = Math.Clamp(completedStops, 0, TotalStopsCount)`, zera `_waitingAirborne` e valida reabastecimento entre voos na primeira leitura válida com margem `max(1, 2 %)`, marcando `"Reabasteceu entre escalas (entre voos)."` se `RequireNoRefuel`).
- `src/FlightCareer.Domain/Missions/OverflyTracker.cs`: adicionado `RestoreVisited(IEnumerable<string>? idents)` marcando apenas alvos existentes na lista configurada.
- `src/FlightCareer.Infrastructure/Persistence/AppDbContext.cs`: adicionada instrução idempotente `"ALTER TABLE Missions ADD COLUMN ProgressData TEXT NULL;"` em `EnsureSchemaUpdatedAsync` (única linha alterada no arquivo quente).
- `src/FlightCareer.Application/Services/FlightService.cs`: adicionado `double? finalFuelGal = null` em `ProcessFlightFinishAsync`; no ramo de missão não cumprida, persiste `ProgressData` monotônico quando `!returnToMarket && !isFlightInvalidated`, não altera em voo invalidado e limpa `ProgressData = null` ao voltar ao mercado (também limpo em `ProcessTotalLossAsync`).
- `src/FlightCareer.UI/Services/FlightMonitor.cs`: em `StartMonitoring`, restaura `_multiStopTracker` logo após `Configure` e `_overflyTracker` logo após `ConfigureWaypoints`; em `FinalizeFlightAsync`, passa `finalFuelGal: data.FuelTotalGallons`. Regra de encerramento e demais trechos preservados intactos.
- `src/FlightCareer.Tests/Missions/`: criados/atualizados testes em `MissionProgressCodecTests.cs`, `MultiStopTrackerTests.cs`, `OverflyTrackerTests.cs`, `VfrTriangleTests.cs` e `UndeliveredMissionTests.cs`.
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: atualizados com o registro da entrega.

## Critérios de aceite e Checklist (`ORQUESTRACAO.md`)
- [x] Build 0 erros (`dotnet build src/FlightCareer.slnx -v q -nologo` saiu com código 0 e 0 erros).
- [x] Testes 100% aprovados com os novos testes da § 5 (`1.574 / 1.574`).
- [x] `missions_golden.json` inalterado (verificado via `git status` e `git diff --stat`).
- [x] Escopo restrito ao pedido na spec; arquivos quentes (`AppDbContext.cs` e `FlightMonitor.cs`) alterados apenas nos pontos especificados.
- [x] Regras de `AGENTS.md` › 5 e 6 atendidas: lógica pura no `Domain`, sem `catch {}` vazio no código novo (apenas `Debug.WriteLine` no `Deserialize` inválido), `ALTER TABLE` idempotente + teste de banco antigo (`Schema_BancoAntigo_GanhaColunaProgressData`).
- [x] `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` atualizados e "não testado no MSFS" declarado abaixo.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos nos arquivos criados/alterados (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: 1.574 aprovados, 0 falhas, 0 ignorados (`TEST_EXIT=0`).
  - Novos testes (`17` novos casos/entradas):
    - `MissionProgressCodecTests`: `RoundTrip`, `TextoVazioOuInvalido_Null` (5 casos), `Merge_ProgressoNuncaDiminui_EFiltraPontosDaMissao`
    - `MultiStopTrackerTests`: `RestoreProgress_ContinuaDaSegundaEscala`, `RestoreProgress_NaoPassaDoTotal`, `RestoreProgress_ReabasteceuEntreVoos_ComRequireNoRefuel_Viola`, `RestoreProgress_ReabasteceuEntreVoos_SemRequireNoRefuel_NaoViola`
    - `OverflyTrackerTests`: `RestoreVisited_SoMarcaAlvosExistentes`
    - `VfrTriangleTests`: `TrianguloEmDuasPartes_CompletaNoPousoFinal`
    - `UndeliveredMissionTests`: `Pouso_intermediario_salva_progresso_e_mantem_maior_entre_voos`, `Voo_invalidado_nao_altera_progresso_da_missao`, `Missao_que_volta_ao_mercado_limpa_progresso`, `Schema_BancoAntigo_GanhaColunaProgressData`

## Não testado
- **Não testado no MSFS:** execução de voo real em múltiplas partes no simulador (parada intermediária com corte de motor, encerramento/reabertura do app e retomada do voo seguinte até o pouso final).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante.
- Pendência registrada fora do escopo (spec § 6): no pouso intermediário, `FlightService` continua recalculando `DistanceNM` como linha reta até `DestinationICAO`; futuramente essa distância deve somar as escalas restantes do contrato.
- Pendências registradas na revisão (Rodada 1 — **não corrigidas agora**):
  - (a) duas missões multi-escala aceitas juntas usam o mesmo `MultiStopTracker`, e o progresso de uma é gravado na outra;
  - (b) ponto restaurado de uma missão também conta para outra missão aceita com o mesmo identificador.

## Correções (Rodada 1)
- **O que foi feito:**
  - `src/FlightCareer.Domain/Missions/MissionProgress.cs`: adicionados ao fim do record os campos opcionais `bool RefuelViolation = false`, `bool OrderViolation = false` e `string? FailureReason = null` (mantendo compatibilidade com JSON antigo); atualizado `MissionProgressCodec.Merge` com OU monotônico para `RefuelViolation`/`OrderViolation` e preservando o primeiro `FailureReason` somente quando há violação.
  - `src/FlightCareer.Domain/Missions/MultiStopTracker.cs`: adicionada propriedade `ViolationReason` (nula quando não há violação) e estendido `RestoreProgress` com os três parâmetros opcionais para restaurar `_refuelViolation`, `_orderViolation` e `_failureReason`.
  - `src/FlightCareer.Application/Services/FlightService.cs`: apenas missões multi-escala (`multi_stop`, `vfr_triangle`, `round_trip`) passam `RefuelViolationDetected`, `OrderViolationDetected` e `ViolationReason` (nunca o texto calculado `"Escala X não visitada."`) ao `MissionProgressCodec.Merge`.
  - `src/FlightCareer.UI/Services/FlightMonitor.cs`: alterada somente a chamada `_multiStopTracker.RestoreProgress(...)` para repassar `progress.RefuelViolation`, `progress.OrderViolation` e `progress.FailureReason`.
  - `src/FlightCareer.Tests/Missions/`: atualizados `MissionProgressCodecTests.RoundTrip` (compatibilidade com JSON antigo) e `UndeliveredMissionTests.Pouso_intermediario_salva_progresso_e_mantem_maior_entre_voos`, e adicionados `Merge_ViolacaoNuncaEsquecida`, `RestoreProgress_ViolacaoDoVooAnterior_Persiste` e `Pouso_intermediario_com_violacao_grava_no_ProgressData`.
- **Build e testes (Rodada 1):**
  - `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros (`BUILD_EXIT=0`).
  - `dotnet test src/FlightCareer.Tests --no-build`: 1.577 aprovados, 0 falhas, 0 ignorados (`TEST_EXIT=0`).
