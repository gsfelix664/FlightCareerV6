# H-4g — Pernas de uma gravação e desfecho esperado do blackbox original

**Branch:** `feat/h4g-pernas-desfecho` · **Data:** 2026-12-09

## Plano (antes de codar)
- Implementar `FlightTimeline.FindLegEndUtc(DateTime startUtc)` e `FlightTimeline.Slice(DateTime fromUtc, DateTime toUtc)` em `FlightCareer.Infrastructure/Replay/FlightTimeline.cs` para recortar a linha do tempo na fronteira de corte do motor após pouso (antes de tela de carregamento, reinício do motor, nova decolagem ou teleporte > 1 NM).
- Criar `src/FlightCareer.TestPilot/Audit/OriginalBlackbox.cs` para leitura (`Read`/`ReadFinalStatus`) e localização por janela local (`Find`) do blackbox original e resolução de `ExpectedOutcome` (`Concluido`, `Forcado`, `Perda`).
- Integrar recorte (`--cut auto|off`), expectativa (`--expect`, `--blackbox-dir`) e auditoria (`CheckFim`, `CheckResultado`, `CheckXp`, `CheckDesfecho`, `CheckAcidente`) em `ReplayModels.cs`, `ReplayRunner.cs`, `FlightAuditor.cs`, `ReportWriter.cs` e `Program.cs`.
- Estender o `fuzz` (`SeedFlightLibrary`, `FuzzCase`, `FuzzCaseSampler`, `FuzzRunner`) com `--flights <arquivo>@<início>`, resolução única de `Expect` por semente, `inicio`/`desfecho` no `caso.json` e comando `--repro`, preservando exatamente o consumo de RNG do `FuzzCaseSampler`.
- Criar testes unitários e de integração (`FlightTimelineTests.cs`, `LegAndOutcomeTests.cs`, ajuste em `MutationTests.cs`), executar build/testes filtrados, medições reais e atualizar documentação (`COMANDOS.md`, `piloto-teste-automatico.md`, `BACKLOG.md`, `CHANGELOG.md`).

## O que foi feito
- `src/FlightCareer.Infrastructure/Replay/FlightTimeline.cs`:
  - `FindLegEndUtc(DateTime startUtc)`: após o primeiro `tel` válido no ar, encontra o primeiro `tel` válido no solo com `!IsEngineRunning` e parada (`|GroundSpeed| < 5 kt`), encerrando no último evento com `Utc` anterior à primeira fronteira seguinte (`!IsValidPosition`, `IsEngineRunning`, `!IsOnGround` ou salto `> 1 NM`), ou no último evento da linha do tempo se não houver fronteira; retorna `null` se não houver corte no solo.
  - `Slice(DateTime fromUtc, DateTime toUtc)`: retorna nova `FlightTimeline` com os eventos em `[fromUtc, toUtc]` preservando a ordem.
- `src/FlightCareer.TestPilot/Audit/OriginalBlackbox.cs`:
  - `Read` / `ReadFinalStatus`: leitura com `FileShare.ReadWrite` do timestamp da 1ª linha de dados (`DateTimeKind.Unspecified`) e `# Status Final:`.
  - `Find`: busca entre `flight_*.csv` cujo horário local convertido por `TimeZoneInfo` cai em `[legStartUtc - 60s, legEndUtc]`, escolhendo o mais cedo.
  - `NormalizeExpect`, `FormatOutcome`, `ResolveExpectedOutcome`: mapeamento de `VOO_CONCLUIDO`, `POUSO_FORCADO` e `PERDA_TOTAL_DESTRUIDA` com prioridade para `--expect`.
- `src/FlightCareer.TestPilot/Engine/ReplayModels.cs` e `ReplayRunner.cs`:
  - `ExpectedOutcome` (`Concluido`, `Forcado`, `Perda`), opções `Cut` (`auto` padrão), `Expect` (`auto` padrão) e `BlackboxDir`.
  - Com `--cut auto`, recorta `timeline` antes da extração da trajetória, `FinalGroundTel`, `MutationContext`, `TimelineMutator`, `ChaosInjector` e `FlightPipeline`, preservando estados pré-recorte (`fuel`/`weight`/`integrity`/`failure`/`frame`) anteriores a `sliceFrom`, e registra `Perna:` e `Desfecho esperado:`.
- `src/FlightCareer.TestPilot/Audit/FlightAuditor.cs`, `ReportWriter.cs` e `Program.cs`:
  - `CheckFim`, `CheckResultado`, `CheckXp` adaptados para `Concluido`/`Forcado`/`Perda`; novos checks `desfecho` (`Esperado`, conferindo `# Status Final:` do blackbox do replay) e `acidente` (`Invariante`, só em `Perda`: condições ≤ 0,001, 1 voo com `Revenue=0` e `XP=0`, nenhuma transação `> 0`, missão devolvida).
  - Exibição de `Perna:` e `Desfecho esperado:` no `resumo.md` e no console; opções `--cut`, `--expect`, `--blackbox-dir` no `Program.cs`.
- `src/FlightCareer.TestPilot/Fuzz/SeedFlightLibrary.cs`, `FuzzCase.cs`, `FuzzCaseSampler.cs`, `FuzzRunner.cs`:
  - `ParseFlightSpec` para `--flights <arquivo>@<início>` (último `@` quando sufixo casa `^(auto|\d+([.,]\d+)?)$`; pasta rejeita `@`); leitura única de linha do tempo em cache por arquivo e deduplicação por `(caminho, início)`.
  - `FuzzCase` com `inicio` e `desfecho` (padrão `"auto"` para compatibilidade com JSON antigo); `FuzzCaseSampler` sem alteração no RNG; `FuzzRunner` resolve `Expect` uma vez por semente, casa `(ArquivoVoo, Start)`, passa `Start`/`Expect` no `replay` e `--repro`, e os inclui no `BuildReproCommand` quando ≠ `"auto"`.
- Testes: 7 novos em `src/FlightCareer.Tests/Replay/FlightTimelineTests.cs`, 9 novos em `src/FlightCareer.TestPilot.Tests/LegAndOutcomeTests.cs`, e atualização de `MutationTests.Replay_NoScenario_SameChecksAsBefore` para 26 checks (incluindo `desfecho`).
- Docs: `docs/agents/COMANDOS.md`, `docs/plans/piloto-teste-automatico.md` § 10, `docs/BACKLOG.md` (B-12 removido) e `docs/CHANGELOG.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx`: 0 erros; `FlightCareer.Tests` (2037/2037) e `FlightCareer.TestPilot.Tests` (160/160) 100 % aprovados após a última edição.
- [x] `missions_golden.json` inalterado (`git diff` vazio; nada do app alterado).
- [x] Medição 1 (`20261208-0542 --start 3290`):
  - `Perna: 2026-12-08T09:37:29.7897332Z → 2026-12-08T09:42:59.8200166Z (corte do motor em 2026-12-08T09:42:59.8200166Z)`
  - `Desfecho esperado: forcado (blackbox flight_20261208_063737_SIVE_SDAM_PR-NMS.csv)`
  - `Resultado      : Success=False | Receita=0,00 | XP=65 | POUSO FORA DE PISTA a 3,4 NM de SDOI. 1 contrato(s) mantido(s) em SDOI. Transporte da aeronave: R$ 267,28. XP parcial: +65.`
  - `Auditoria      : 24 OK | 2 AVISO | 0 FALHA (invariantes quebradas: 0)`
- [x] Medição 2 (`20261206-2316`, fecha B-12):
  - `Perna: 2026-12-07T02:16:52.5707923Z → 2026-12-07T02:26:52.5550935Z (sem corte)`
  - `Desfecho esperado: perda (blackbox flight_20261206_231812_SDAM_SDAM_PR-DJJ.csv)`
  - `Resultado      : PERDA TOTAL`
  - `Auditoria      : 25 OK | 2 AVISO | 0 FALHA (invariantes quebradas: 0)`
- [x] Medição 3 (`20261207-0633`):
  - `Perna: 2026-12-07T09:33:00.6448541Z → 2026-12-07T09:51:26.6591813Z (corte do motor em 2026-12-07T09:51:26.6591813Z)`
  - `Desfecho esperado: concluido (blackbox flight_20261207_063343_SDAM_SDAM_PR-NMS.csv)`
  - `Resultado      : Success=True | Receita=637,84 | XP=127 | Rating: POUSO DURO (MANUTENÇÃO) (63%)`
  - `Auditoria      : 26 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)`
- [x] Medição 4 (`20261208-0542 --start 1240`):
  - `Perna: 2026-12-08T09:03:19.7987900Z → 2026-12-08T09:23:16.7988594Z (corte do motor em 2026-12-08T09:23:16.7988594Z)`
  - `Desfecho esperado: concluido (blackbox flight_20261208_060323_SSPZ_SDAM_PR-NMS.csv)`
  - `Resultado      : Success=True | Receita=0,00 | XP=250 | Rating: EXCELENTE (MANTEIGA) (98%)`
  - `Auditoria      : 26 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)`
- [x] Medição 5 (`20261208-0542` perna 1 com `--mutate divert` e `--mutate offfield`):
  - `divert`: `Desfecho esperado: concluido (blackbox flight_20261208_054424_SDAM_SDAM_PR-NMS.csv)` · `Auditoria: 26 OK | 1 AVISO | 0 FALHA (invariantes quebradas: 0)` · `cenario_divert = OK` (`Dest=SDJA, !OffField, Avião=SDJA, ReceitaMissão=False, MissãoAceita=True`)
  - `offfield`: `Desfecho esperado: concluido (blackbox flight_20261208_054424_SDAM_SDAM_PR-NMS.csv)` · `Auditoria: 25 OK | 2 AVISO | 0 FALHA (invariantes quebradas: 0)` · `cenario_offfield = OK` (`OffField=True, Dest=SSPZ, ReceitaMissão=False`)
- [x] Medição 6 (`fuzz --runs 20 --seed 1 --flights <0542>@auto --flights <0542>@3290 --flights <0633>`):
  - `Iterações: 20/20 (falhas: 0)` · `Tempo total: 41.97 s` · `WorkingSet64: 1247.4 MB` · `Quebras de invariantes: Nenhuma invariante quebrada.` · `Exceções: Nenhuma exceção capturada.`

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros.
- `dotnet test src/FlightCareer.Tests --no-build`: 2037 aprovados, 0 falhas, 0 ignorados (novos: 7 em `FlightTimelineTests`).
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 160 aprovados, 0 falhas, 0 ignorados (novos: 9 em `LegAndOutcomeTests`; `MutationTests.Replay_NoScenario_SameChecksAsBefore` atualizado para 26 checks).

## Não testado
- Não testado no MSFS (nada do app foi alterado; escopo restrito a `FlightCareer.Infrastructure/Replay`, `FlightCareer.TestPilot` e testes).

## Dúvidas e decisões para o revisor
- **Ajuste em `FindLegEndUtc` (corte após parada `< 5 kt`):** na medição 1 (`0542 --start 3290`), o motor apagou em voo (`09:40:28Z`), então o 1º `tel` no solo já tinha `!IsEngineRunning` a `40,6 kt` (`09:42:29.794Z`), seguido de um quique de 1 s (`!IsOnGround` a `38,1 kt` em `09:42:30.794Z`), antes de parar em `09:42:36Z` (`gs=0`). A regra literal sem checar velocidade cortava a perna no quique (antes da parada e da finalização do voo). Passamos a exigir `double.IsFinite(tel.GroundSpeed) && Math.Abs(tel.GroundSpeed) < 5.0` no passo 2 para marcar o corte do motor no solo, coberto pelo teste `FindLegEndUtc_EngineCutInFlightWithBounce_WaitsForStop`.
