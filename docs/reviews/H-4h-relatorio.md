# H-4h — Fluxo único de perna no piloto de teste

**Branch:** feat/h-4h-fluxo-perna · **Data:** 2026-12-16

## Plano (antes de codar)
- Medir linha de base antes de editar (`FlightCareer.TestPilot.Tests`, `fuzz --runs 20 --seed 7`, `replay --start auto` e `replay --start auto --legs 2`).
- Extrair `SimStateCursor.cs` em `src/FlightCareer.TestPilot/Engine/` para encapsular `LastTel/LastFuel/LastWeight/LastIntegrity/LastFailure/LastFrame`, `Update`, `AdvancePreSlice`, `AdvanceToStart`, `Clone`, `InjectInto`, `IsMotionFrozen` e `ComputeTotalOnboardFuelGallons`.
- Extrair `LegExecution.cs` em `src/FlightCareer.TestPilot/Engine/` para unificar assinaturas de eventos do `FlightMonitor`, acumuladores de tempo simulado/virtual, entrega de eventos (`DeliverEvent`/`DeliverRangeAsync`), dreno de 6 s + timeout de 60 s (`WaitForFinishAsync`), fecho da perna (`CloseLeg`), `TakeSnapshotAsync` e busca de blackbox.
- Refatorar `ReplayRunner.cs` (`RunAsync`, `RunChainAsync` e `RunCtdRecoveryAsync`) para reutilizar `SimStateCursor`, `LegExecution` e helpers privados (`StartMonitoringFromDbAsync`, `FindInterLegFuelRise`), mantendo todas as diferenças comportamentais e reduzindo `RunChainAsync` para menos de 350 linhas.
- Validar build da solução, 100 % dos testes (`FlightCareer.TestPilot.Tests` e `FlightCareer.Tests`) e equivalência exata antes/depois em `relatorio.csv`, `resumo.md`, `fuzz.csv` e `execucao.log`.

## O que foi feito
- `src/FlightCareer.TestPilot/Engine/SimStateCursor.cs`: criada a classe interna `SimStateCursor` que unifica o estado corrente (`LastTel`, `LastFuel`, `LastWeight`, `LastIntegrity`, `LastFailure`, `LastFrame`), `IsMotionFrozen`, `Update`, `AdvancePreSlice`, `AdvanceToStart`, `Clone`, `InjectInto` (com flags `includeFailure`, `includeFrame` e `restampFrameUtc` para preservar exatamente cada ponto de injeção) e `ComputeTotalOnboardFuelGallons`.
- `src/FlightCareer.TestPilot/Engine/LegExecution.cs`: criada a classe interna `LegExecution` que assina uma única vez os eventos do `FlightMonitor` (`OnAlert`, `OnStatusChanged`, `OnFlightFinished`, `OnMonitoringCancelled`, `OnTotalLoss`), controla `_activeStartUtc`/`_activeEndUtc`/`_simAccUtc`/`_finishedTcs`, troca de perna (`SwitchLeg`), entrega síncrona de evento (`DeliverEvent`) e de faixa (`DeliverRangeAsync`), dreno final de 6 s + timeout de 60 s (`WaitForFinishAsync`), fecho da perna (`CloseLeg`), `TakeSnapshotAsync`, `SnapshotBlackboxes` e `FindUpdatedBlackbox`.
- `src/FlightCareer.TestPilot/Engine/ReplayRunner.cs`: refatorados `RunAsync`, `RunChainAsync` (reduzido para **264 linhas**, abaixo do teto de 350) e `RunCtdRecoveryAsync`, adicionando os helpers privados `StartMonitoringFromDbAsync` e `FindInterLegFuelRise` e removendo `UpdateLastStates`, `SnapshotBlackboxes` e `FindUpdatedBlackbox`. API pública de `ReplayRunner` e `ReplayResult` mantida intacta.
- `docs/CHANGELOG.md`: registrada a entrada `## 2026-12-16 - Fluxo único de perna no piloto de teste (H-4h) (Gemini)`.

### Diferenças preservadas entre `RunAsync` (perna única) e `RunChainAsync` (cadeia)
1. **Prefixo nos logs:** `RunAsync` usa `useLegPrefix: false`; `RunChainAsync` usa `useLegPrefix: true`, emitindo `[P1]` e `[P2]` em alertas, status, fim, cancelamento, perda total, `[MARCA]` e `[TIMEOUT]`.
2. **Recorte, mutações e caos (só perna única):** `RunAsync` aceita `--cut auto|off`, carrega `MutationContext`, aplica `TimelineMutator` e `ChaosInjector`, executa pausas (`InjectDebugPause`, `PausedSeconds`, `clockShift`, restamp de `SensorFrame` e `ResetSimTimeAnchor`), corte abrupto `CTD` (no meio ou no fim da linha do tempo, com `RunCtdRecoveryAsync`) e `Refinish` (`ReplayLastFinishAsync` + `AfterRefinish`). `RunChainAsync` exige `--cut auto`, sem mutações nem caos.
3. **Bloqueio de `StartMonitoring` na perna 1:** em `RunAsync`, `!started` retorna sem tirar `result.After`; em `RunChainAsync`, `!started1` registra `[BLOQUEADO] Perna 1: ...`, tira `leg1.After` e preenche `leg1.Chain`.
4. **Fim da perna 1 na cadeia:** `RunChainAsync` para a entrega da perna 1 em `w.Start2Utc` (`DeliverRangeAsync(..., stopAtUtc: w.Start2Utc)`), **não** executa o dreno de 6 s nem o timeout de 60 s (`WaitForFinishAsync`) antes de `CloseLeg`/`leg1.After`, e aborta a cadeia antes da perna 2 se houve corte em `Start2Utc`, não finalizou, houve perda total ou cancelamento.
5. **Fase inter-pernas e abastecimento:** exclusiva da cadeia — analisa subida de combustível `> 0,5 gal` no solo (`FindInterLegFuelRise`), entrega eventos entre as pernas mantendo `leg1` ativo nos eventos do monitor (sem logar `[MARCA]`) e injeta `REQUEST_FUEL_KEY` quando `--refuel truck`.
6. **Início e `Before` da perna 2:** em `RunChainAsync`, a perna 2 chama `SwitchLeg(leg2)` antes de `StartMonitoringFromDbAsync` (com entidades recarregadas via `AsNoTracking`) e captura `leg2.Before` **depois** do `StartMonitoring` (para refletir o débito do caminhão); `leg2.Prepared.StartFuelGallons` é preenchido a partir de `leg2.Before.FuelAmount`.
7. **Snapshots extras da cadeia:** ao final (ou no bloqueio da perna 2), `RunChainAsync` captura `leg2.After` (contra `leg2.Before`) e `chainAfter` (contra `leg1.Before`) para compor `leg1.Chain`.
8. **Dreno final sem falha/frame:** em ambos os fluxos, os 6 s finais injetam apenas `fuel`, `weight`, `integrity` e `tel` (`includeFailure: false, includeFrame: false`); na injeção inicial de `RunAsync`/`RunChainAsync` todos os tipos disponíveis são injetados, e no `RunCtdRecoveryAsync` usa-se `includeFrame: false`.

## Prova de equivalência
Comandos executados **antes** (em `%TEMP%\h4h-equiv\before`) e **depois** (em `%TEMP%\h4h-equiv\after`):
1. `dotnet run --no-build --project src/FlightCareer.TestPilot -- fuzz --runs 20 --seed 7 --flights "C:/Users/gsfel/AppData/Local/FlightCareer/sensor-logs/20261208-0542-Cessna_C152-input.jsonl.gz@auto" --db "C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.UI/bin/Debug/net10.0-windows/flightcareer.db" --out "$base\<fase>\fuzz"`
   - Resultado antes/depois: `Iterações: 20/20 (falhas: 2)`, `FUZZ_EXIT=1`, mesmas 2 cadeias (`pernas=2`: caso 7 `EXCECAO` e caso 18 `ENTREGUE 58/0/0`).
   - `fuzz.csv`: **100 % idêntico** em todas as 20 linhas e todas as colunas exceto `segundos_reais`.
   - `resumo.md`: idêntico fora cabeçalho de data/hora, tempos (`Tempo total/médio/máximo`) e `WorkingSet64`.
   - `casos/` (`0002-1270807992` e `0006-868405494`): `relatorio.csv` idêntico byte a byte; `resumo.md` idêntico fora cabeçalho e `Tempo real`; `execucao.log` e `caso.json` idênticos após normalização de caminhos, datas reais e Guids.
2. `dotnet run --no-build --project src/FlightCareer.TestPilot -- replay "C:/Users/gsfel/AppData/Local/FlightCareer/sensor-logs/20261208-0542-Cessna_C152-input.jsonl.gz" --start auto --db "C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.UI/bin/Debug/net10.0-windows/flightcareer.db" --out "$base\<fase>\replay"`
   - Resultado antes/depois: `REPLAY_EXIT=0`, `26 OK | 0 AVISO | 0 FALHA`, `Success=True | Receita=0,00 | XP=290`, `62409 eventos`.
   - `relatorio.csv`: **EXACT MATCH** (idêntico byte a byte).
   - `resumo.md`: idêntico fora cabeçalho de data/hora e `Tempo real`.
   - `execucao.log`: **NORM MATCH** (idêntico linha a linha após normalização de caminhos, datas reais e Guids).
3. `dotnet run --no-build --project src/FlightCareer.TestPilot -- replay "C:/Users/gsfel/AppData/Local/FlightCareer/sensor-logs/20261208-0542-Cessna_C152-input.jsonl.gz" --start auto --legs 2 --db "C:/PROJETOS/FLIGHTCAREERV6/src/FlightCareer.UI/bin/Debug/net10.0-windows/flightcareer.db" --out "$base\<fase>\chain"`
   - Resultado antes/depois: `CHAIN_EXIT=0`, `58 OK | 0 AVISO | 0 FALHA` (`26/0/0` + `26/0/0` + `6/0/0`), `65844 eventos`.
   - `relatorio.csv`: **EXACT MATCH** (idêntico byte a byte).
   - `resumo.md`: idêntico fora cabeçalho de data/hora e `Tempo real`.
   - `execucao.log`: **NORM MATCH** (idêntico linha a linha após normalização de caminhos, datas reais e Guids).

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `FlightCareer.TestPilot.Tests` + `FlightCareer.Tests` 100 % aprovados.
- [x] Equivalência antes/depois demonstrada (`fuzz --runs 20 --seed 7`, `replay --start auto` e `replay --start auto --legs 2`).
- [x] Blocos repetidos eliminados em `SimStateCursor.cs`, `LegExecution.cs` e `ReplayRunner.cs`; `RunChainAsync` com 264 linhas (< 350).
- [x] `docs/CHANGELOG.md` atualizado com a entrada da tarefa H-4h.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros (0 avisos em `FlightCareer.TestPilot`; avisos pré-existentes apenas em projetos de teste).
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 186 aprovados, 0 falhas, 0 ignorados.
- `dotnet test src/FlightCareer.Tests --no-build`: 2191 aprovados, 0 falhas, 0 ignorados.

## Não testado
- Execução ao vivo no MSFS (fora do escopo do piloto de teste por replay).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida.
