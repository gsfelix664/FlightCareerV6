# H-4b — Lote `fuzz`: sorteio de casos, banco em memória, auditoria e exportação do caso que falhou

**Branch:** `feat/h-4b-fuzz` · **Data:** 2026-12-08

## Plano (antes de codar)
- Implementar `--state` (`Scenarios/State/StateSpec.cs`, `StateMutator.cs`) e `--mission-pick melhor|aleatoria` em `FlightPreparation.cs`, mantendo ordenação determinística das missões e aplicando o estado inicial na cópia antes de `CareerSnapshot` (`Before`).
- Criar `Engine/MemoryDatabase.cs` (mestre em memória compartilhada + clones com `Pooling=False` e conexão guardiã) e `Engine/TimelineExporter.cs` (`-input.jsonl.gz`), adaptando `WorkDbContextFactory`, `FlightPipeline`, `ReplayModels` e `ReplayRunner` sem alterar o comportamento padrão do `replay`.
- Criar o módulo `Fuzz/` (`FuzzProfile`, `SeedFlightLibrary`, `FuzzCase`, `FuzzCaseSampler` com SplitMix64, `FuzzReportWriter` com `fuzz.csv`/`resumo.md`, `FuzzRunner` sequencial + `--repro`) e integrá-lo em `Program.cs`.
- Cobrir com 10 testes em `FuzzTests.cs`, executar build, suítes de testes, regressão do `replay` (06/12 09h14), lote `fuzz --runs 100 --seed 1` e conferência de reprodução, atualizando `COMANDOS.md`, `piloto-teste-automatico.md` e `CHANGELOG.md`.

## O que foi feito
- `src/FlightCareer.TestPilot/Scenarios/State/StateSpec.cs` e `StateMutator.cs`: suporte a `wornparts[=n]`, `fullparts`, `balance[=valor]`, `inspdue` e `tbo`, validando exclusividade entre `wornparts` e `fullparts`, usando `SystemRandomSource(seed ^ 0x53544154)`.
- `src/FlightCareer.TestPilot/Engine/MemoryDatabase.cs`: `MemoryDatabaseMaster.LoadAsync` (backup somente leitura da origem para `Mode=Memory;Cache=Shared;Pooling=False` + `EnsureSchemaUpdatedAsync` único) e `MemoryDatabaseLease` (`Clone()`, `SaveTo()` e `Dispose()` fechando a conexão guardiã para liberar a memória).
- `src/FlightCareer.TestPilot/Engine/TimelineExporter.cs`: grava `meta` (`{"version":1,"app":"FlightCareer","fuzz":true}`) seguido das entradas `SimInputEntry` não-meta no formato JSONL `.gz`, preservando contagem exata na releitura por `SimInputLogReader.Read`.
- `src/FlightCareer.TestPilot/Engine/WorkDbContextFactory.cs`, `FlightPipeline.cs`, `ReplayModels.cs`, `FlightPreparation.cs`, `ReplayRunner.cs`:
  - `FromConnectionString`, construtor de `FlightPipeline` aceitando `WorkDbContextFactory`, `WorkDbConnectionString` e `UseOutDirDirectly` em `ReplayOptions`, `EffectiveTimeline` em `ReplayResult`;
  - `--mission-pick melhor|aleatoria` com ordenação determinística independente de `Guid` e sorteio via `SystemRandomSource(seed ^ 0x4D495353)`;
  - aplicação de `StateMutator` antes do snapshot `Before`, adicionando entradas `"estado: ..."` a `Adjustments` e `ScenarioLog`.
- `src/FlightCareer.TestPilot/Fuzz/`:
  - `FuzzProfile.cs`: pesos, arrays `MutationTokens`, `GroundMutationTokens`, `ChaosTokens`, `StateTokens` e `ExclusivePairs`;
  - `SeedFlightLibrary.cs`: carrega as sementes uma vez; na varredura de pasta, ignora com aviso (`Console.Error`) arquivos com `IOException` por estarem em uso por outro processo (como o voo em gravação ativa `20261208-0542-Cessna_C152-input.jsonl.gz`);
  - `FuzzCase.cs` e `FuzzCaseSampler.cs`: fórmula SplitMix64 `CaseSeed(master, iteration)` e sorteio na ordem exata do contrato (com reforço de solo em 1/3 dos casos com mutação);
  - `FuzzReportWriter.cs`: grava `fuzz.csv` (`;`, UTF-8 com BOM, 21 colunas) e `resumo.md` (falhas no topo, exceções, totais por resultado, top 10 avisos, tabela de desgaste de solo, `WorkingSet64`);
  - `FuzzRunner.cs`: laço sequencial com política do fuzz (`Esperado` falho → `AVISO`; só `Invariante` falho ou exceção conta como falha), exportação de `caso.json` + `voo-efetivo-input.jsonl.gz` + blackbox + relatório individual + banco opcional, limpeza das pastas de casos bons e `ReproduceAsync` para `--repro`.
- `src/FlightCareer.TestPilot/Program.cs`: subcomando `fuzz` (`--runs`, `--seed`, `--flights`, `--db`, `--pilot`, `--out`, `--db-mode`, `--max-failures`, `--keep-failed-db`, `--repro`, `--keep-db`, Ctrl+C gracioso) e novas opções `--mission-pick` e `--state` no `replay`, com parsers públicos `TryParseReplayArgs`, `TryParseFuzzArgs` e `PrintResult`.
- `src/FlightCareer.TestPilot.Tests/FuzzTests.cs`: todos os 10 testes especificados (19 execuções com `[Theory]`).
- Documentação atualizada: `docs/agents/COMANDOS.md`, `docs/plans/piloto-teste-automatico.md` (§ 10) e `docs/CHANGELOG.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos (`BUILD_EXIT=0`).
- [x] `dotnet test src/FlightCareer.Tests --no-build`: 2003 aprovados, 0 falhas, 0 ignorados (`TESTS_EXIT=0`).
- [x] `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 77 aprovados, 0 falhas, 1 ignorado (`Replay_ChaosRefinish_DoesNotPayTwice`, pré-existente do achado H-4a) (`TP_EXIT=0`).
- [x] `src/FlightCareer.Tests/Fixtures/missions_golden.json` sem alterações (`git diff --stat` vazio).
- [x] `replay` sem opções novas em `20261206-0914-C172SP_G1000_Passengers-input.jsonl.gz`: idêntico à H-4a (`Auditoria      : 24 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)`).
- [x] Medição `fuzz --runs 100 --seed 1` executada e conferência de reprodução (`comando` e `fuzz --repro`) validada em `casos/0013-903603774`.
- [x] `docs/CHANGELOG.md`, `docs/plans/piloto-teste-automatico.md` § 10 e `docs/agents/COMANDOS.md` atualizados.

## Medições

### 1. Regressão do `replay` (voo 06/12 09h14, sem opções novas)
Comando:
`dotnet run --no-build --project src/FlightCareer.TestPilot -- replay "$env:LOCALAPPDATA\FlightCareer\sensor-logs\20261206-0914-C172SP_G1000_Passengers-input.jsonl.gz" --db "C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db"`
```text
Resultado      : Success=True | Receita=1152,72 | XP=203 | Rating: BOM (87%) | Lucro Líquido: R$ 1.124,44 | XP: +203 (...)
Duração virtual: 00:36:43 (36,7 min)
Auditoria      : 24 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)
```

### 2. Lote `fuzz --runs 100 --seed 1`
Comando:
`dotnet run --no-build --project src/FlightCareer.TestPilot -- fuzz --runs 100 --seed 1 --db "C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db"`

Pasta gerada: `src\FlightCareer.TestPilot\bin\Debug\net10.0-windows\logs\test-pilot\fuzz-20261208-062915\`
- **Sementes carregadas (3):** `20261206-0914-C172SP_G1000_Passengers`, `20261206-2316-C172SP_G1000_Passengers`, `20261207-0633-Cessna_C152` (o 4º arquivo `20261208-0542-Cessna_C152-input.jsonl.gz` estava aberto por outro processo e foi ignorado com `[AVISO] Semente ignorada (em uso por outro processo)`).
- **Iterações:** 100 / 100 (falhas: 34)
- **Tempo total:** 157,72 s · **médio/iteração:** 1,47 s · **máximo:** 6,32 s
- **Memória (`WorkingSet64` ao fim):** `799.8 MB (838643712 bytes)`
- **Exceções:** Nenhuma exceção capturada.

#### Totais por resultado
| Resultado | Qtde | % |
|---|---|---|
| ENTREGUE | 50 | 50.0% |
| PERDA_TOTAL | 32 | 32.0% |
| INVALIDADO | 14 | 14.0% |
| CTD | 4 | 4.0% |

#### Quebras de invariantes agrupadas (com 1 comando de reprodução de cada)
- **`pecas_saude` (16 ocorrências)** — ex. `casos/0004-596231002`:
  `dotnet run --project src/FlightCareer.TestPilot -- replay "C:\Users\gsfel\AppData\Local\FlightCareer\sensor-logs\20261206-0914-C172SP_G1000_Passengers-input.jsonl.gz" --seed 596231002 --aircraft "PS-CIB" --mission-pick melhor --mutate "nolights" --chaos "teleport" --state "wornparts" --db "C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db"`
- **`cenario_refinish` (8 ocorrências)** — ex. `casos/0006-1496452567`:
  `dotnet run --project src/FlightCareer.TestPilot -- replay "C:\Users\gsfel\AppData\Local\FlightCareer\sensor-logs\20261206-0914-C172SP_G1000_Passengers-input.jsonl.gz" --seed 1496452567 --aircraft "PR-NMS" --mission-pick melhor --mutate "taxispeed" --chaos "refinish;pause" --db "C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db"`
- **`missao_fechada` (6 ocorrências)** — ex. `casos/0013-903603774`:
  `dotnet run --project src/FlightCareer.TestPilot -- replay "C:\Users\gsfel\AppData\Local\FlightCareer\sensor-logs\20261206-0914-C172SP_G1000_Passengers-input.jsonl.gz" --seed 903603774 --aircraft "PS-CIB" --mission-pick aleatoria --mutate "steer;brakes" --state "inspdue" --db "C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db"`
- **`xp` (5 ocorrências)** — ex. `casos/0054-882848540`:
  `dotnet run --project src/FlightCareer.TestPilot -- replay "C:\Users\gsfel\AppData\Local\FlightCareer\sensor-logs\20261206-2316-C172SP_G1000_Passengers-input.jsonl.gz" --seed 882848540 --mission-pick melhor --db "C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db"`
- **`cenario_pause` (4 ocorrências)** — ex. `casos/0042-1800400776`:
  `dotnet run --project src/FlightCareer.TestPilot -- replay "C:\Users\gsfel\AppData\Local\FlightCareer\sensor-logs\20261207-0633-Cessna_C152-input.jsonl.gz" --seed 1800400776 --mission-pick aleatoria --mutate "noflaps" --chaos "pause;slewair" --state "balance" --db "C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db"`
- **`cenario_ctd_reinicio` (1 ocorrência)** — `casos/0011-434016003`:
  `dotnet run --project src/FlightCareer.TestPilot -- replay "C:\Users\gsfel\AppData\Local\FlightCareer\sensor-logs\20261206-2316-C172SP_G1000_Passengers-input.jsonl.gz" --seed 434016003 --aircraft "PS-CIB" --mission-pick aleatoria --mutate "taxispeed" --chaos "ctd" --state "fullparts" --db "C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db"`

#### Tabela de desgaste de solo (`Before.Health − After.Health`)
| Grupo | Casos | `tires.main` (méd / máx) | `tires.nose` (méd / máx) | `brakes.pads_discs` (méd / máx) | `gear.nosewheel_steering` (méd / máx) |
|---|---|---|---|---|---|
| geral | 100 | 34.82 / 100.00 | 35.16 / 100.00 | 32.05 / 100.00 | 32.05 / 100.00 |
| com taxispeed | 15 | 24.56 / 84.82 | 24.79 / 88.33 | 23.26 / 92.78 | 26.10 / 99.67 |
| sem taxispeed | 85 | 36.64 / 100.00 | 36.99 / 100.00 | 33.60 / 100.00 | 33.10 / 100.00 |
| com steer | 16 | 29.41 / 100.00 | 29.41 / 100.00 | 24.93 / 100.00 | 21.04 / 100.00 |
| sem steer | 84 | 35.86 / 100.00 | 36.26 / 100.00 | 33.41 / 100.00 | 34.15 / 100.00 |
| com brakes | 15 | 33.85 / 84.82 | 33.51 / 88.33 | 28.46 / 92.78 | 29.48 / 99.67 |
| sem brakes | 85 | 35.00 / 100.00 | 35.45 / 100.00 | 32.68 / 100.00 | 32.50 / 100.00 |
| com skid | 21 | 31.77 / 84.82 | 31.44 / 88.33 | 24.68 / 92.78 | 25.04 / 99.67 |
| sem skid | 79 | 35.64 / 100.00 | 36.15 / 100.00 | 34.01 / 100.00 | 33.91 / 100.00 |

#### Conferência de reprodução (`casos/0013-903603774`)
- **Caso original (`fuzz`):** `22 OK | 0 AVISO | 2 FALHA` (`missao_fechada`, `pecas_saude` — 89 peças aumentaram no `PS-CIB`, missão `SDAM → SDLP` permaneceu aceita após pouso em `SDAM`).
- **Execução do `comando` (`replay ...`, `CMD_EXIT=1`):** `Auditoria      : 22 OK | 0 AVISO | 2 FALHA (invariantes quebradas: 2)` (`missao_fechada`, `pecas_saude`).
- **Execução de `fuzz --repro ".../casos/0013-903603774/caso.json"` (`REPRO_EXIT=1`):** `Auditoria      : 22 OK | 0 AVISO | 2 FALHA (invariantes quebradas: 2)` (`missao_fechada`, `pecas_saude`). Todos os 24 checks tiveram exatamente os mesmos status.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos.
- `dotnet test src/FlightCareer.Tests --no-build`: 2003 aprovados, 0 falhas, 0 ignorados.
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 77 aprovados, 0 falhas, 1 ignorado (`InvariantTests.Replay_ChaosRefinish_DoesNotPayTwice`, pré-existente da H-4a; novos: 19 casos em `FuzzTests`).

## Não testado
- **Não testado no MSFS** ao vivo (toda a execução e o lote `fuzz` rodaram offline em processo sobre cópias/clones isolados do banco).

## Dúvidas e decisões para o revisor
- **Decisão — arquivos bloqueados na varredura de sementes:** `20261208-0542-Cessna_C152-input.jsonl.gz` estava aberto por outro processo durante a execução, causando `IOException` em `File.OpenRead`. Em `SeedFlightLibrary.LoadAsync`, entradas descobertas via pasta (`fromDirectory == true`) que lançarem `IOException` são ignoradas com aviso no `stderr`; caminhos passados explicitamente via `--flights` continuam falhando.
- **Achados observados no lote de 100 (mantidos intactos, fora do escopo):**
  1. `pecas_saude` (16×): ao voar com `PS-CIB`, até 89 peças tiveram `After.Health > Before.Health` (ex.: `airframe.flaps: 58,30 → 58,90`), provavelmente por sincronização/cálculo no avião já desgastado no banco.
  2. `missao_fechada` (6×): entregas com `Success=true` e `Receita=0,00` onde a missão sorteada (`--mission-pick aleatoria`) tinha destino diferente do pouso real permaneceram `IsAccepted=true`.
  3. `cenario_ctd_reinicio` (1× em `0011-434016003`), `cenario_pause` (4× quando combinado com outros eventos de caos/acidente), `xp` (5× no acidente real `20261206-2316`) e `cenario_refinish` (8×, já conhecido da H-4a).
