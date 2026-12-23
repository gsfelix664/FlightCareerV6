# Comandos de ferramentas

Lido sob demanda (`AGENTS.md` › 3). Execute a partir da raiz.

```bash
dotnet run --project src/FlightCareer.SimVarProbe [--probe-only] [--duration <seg>] [--filter <regex>]
dotnet run --project src/FlightCareer.SimVarProbe -- circuits [--max-circuit <n>] [--settle-ms <ms>] [--out <pasta>] [--read-only] [--pull <n>] [--yes]
dotnet run --project src/FlightCareer.Replay -- <csv|csv.gz> [--aircraft <modelo>]
dotnet run --project src/FlightCareer.Replay -- fuzz [--runs <n>] [--aircraft <modelo>] [--seed <n>]
dotnet run --project src/FlightCareer.Replay -- career --aircraft "<modelo>,<modelo>" [--bots <n>] [--days <n>] [--hours-per-day <h>] [--seed <n>] [--policy best|random] [--fast] [--out <pasta>]
dotnet run --project src/FlightCareer.Replay -- career-stab [--days <n>] [--bots <n>] [--seed <n>] [--difficulty easy|medium|hard|all] [--policy all|cauteloso|equilibrado|agressivo] [--fast] [--out <pasta>]
dotnet run --project src/FlightCareer.Replay -- board-report [--boards 100] [--seed 7] [--airports <lista>] [--level <n>] [--coverage] [--db <cópia do flightcareer.db>] [--out <pasta>]
dotnet run --project src/FlightCareer.Replay -- board-report --radius-coverage [--airports SBMT] [--boards 50] [--seed 7] [--level <n>] [--types <ids>] [--db <cópia do flightcareer.db>] [--out <pasta>]
```

## Piloto de teste

Executa voos gravados pelo pipeline real (`FlightMonitor` → `FlightService`, peças e panes) em processo único com relógio virtual, sobre uma cópia isolada do banco (sem alterar o original):

```bash
dotnet run --project src/FlightCareer.TestPilot -- replay <input.jsonl.gz> [--rec <csv>]... [--db <banco>] [--pilot <nome|id>] [--aircraft <prefixo>] [--mission <subId>] [--mission-pick melhor|aleatoria] [--start auto|<segundos>] [--cut auto|off] [--legs 1|2] [--refuel truck|none] [--expect auto|concluido|forcado|perda] [--blackbox-dir <pasta>] [--seed <n>] [--out <pasta>] [--keep-db] [--mutate <lista>] [--chaos <lista>] [--state <lista>]
dotnet run --project src/FlightCareer.TestPilot -- fuzz [--runs <n>] [--seed <n>] [--flights <caminho[@início]>]... [--db <banco>] [--blackbox-dir <pasta>] [--pilot <nome|id>] [--out <pasta>] [--db-mode memory|file] [--max-failures <n>] [--keep-failed-db] [--repro <caso.json>] [--keep-db]
```

- `--rec`: arquivos CSV do REC (se omitido, descobre `<prefixo>.csv` e `<prefixo>-<N>.csv` irmãos do `-input.jsonl.gz`).
- `--db`: banco de origem copiado via backup online (padrão: `src/FlightCareer.UI/bin/Debug/net10.0-windows/flightcareer.db`).
- `--pilot`: nome (sem diferenciar maiúsculas) ou Guid do piloto (opcional quando há apenas um piloto).
- `--aircraft`: prefixo da aeronave (opcional; por padrão casa `AircraftType.Model` com `Title` do início).
- `--mission`: `SubId` da missão desejada.
- `--mission-pick`: `melhor` (padrão, prioriza destino/trajetória/recompensa) ou `aleatoria` (sorteio uniforme entre candidatas da origem pela semente).
- `--start`: `auto` (2 s após o último reabastecimento no solo antes da decolagem, ou primeiro `tel` válido no solo) ou segundos a partir do início da gravação.
- `--cut`: `auto` (padrão; recorta a linha do tempo no último `tel` até `--start` e no fim da perna — corte do motor parado no solo `< 5 kt`, antes de tela de carregamento/reinício/decolagem/teleporte) ou `off` (gravação inteira).
- `--legs`: `1` (padrão) ou `2` (cadeia de duas pernas seguidas no mesmo `FlightPipeline`, mantendo o contrato entre elas e usando `--expect` na perna 2; não aceita `--cut off`, `--mutate` nem `--chaos`).
- `--refuel`: `truck` (padrão com `--legs 2`; injeta `REQUEST_FUEL_KEY` antes da subida gravada entre as pernas com monitoramento desligado) ou `none` (não injeta o pedido do caminhão, testando a trava `COMBUSTÍVEL DIVERGENTE`).
- `--expect`: desfecho esperado na auditoria (`auto` padrão — lê o blackbox original em `--blackbox-dir`; `concluido`, `forcado`, `perda`).
- `--blackbox-dir`: pasta dos blackboxes originais (padrão: `<pasta do --db>/logs/flights`).
- `--seed`: semente determinística para `IRandomSource` e sorteio de cenários (padrão `1`).
- `--out`: pasta base das execuções (padrão `<pasta do exe>/logs/test-pilot/<yyyyMMdd-HHmmss>/`, ou `fuzz-<yyyyMMdd-HHmmss>/` no `fuzz`).
- `--keep-db`: copia o banco de trabalho para a pasta da execução antes de limpar a pasta temporária.
- `--mutate`: mutações separadas por `;` (`vs`, `g`, `bank`, `tdspeed`, com valor opcional e `@n` do toque; valem de 3 s antes do toque até 1 s depois do último quique, contado até 10 s após o contato anterior; `noflaps`, `nolights`; `engcut[=t]`; mutações de solo sem `@n`: `taxispeed[=k]`, `steer[=k]`, `brakes[=f]`, `skid[=s]`; mutações de ambiente sem `@n`: `lights[=PTBSN|0]`, `toflaps[=n]`, `ldgflaps[=n]`, `carbheat[=on|off|random|need]`, `carbice[=t]`, `weather[=claro|vento|chuva|neve|gelo|nevoeiro]`; mutações de rota e abastecimento: `divert[=nm]`, `offfield`, `stopgo[=min][@n]`, `groundfuel[=gal]`). Valor omitido é sorteado pela semente; `divert` e `offfield` são exclusivos.
- `--chaos`: eventos de caos separados por `;` (`fuelzero[=t]`, `teleport[=t[,nm]]`, `slewair[=t[,dur]]`, `pause[=t[,dur]]`, `ctd[=t]`, `refinish`). Tempo omitido é sorteado no cruzeiro pela semente; `refinish` repete `ProcessFlightFinishAsync` após o fim para testar idempotência.
- `--state`: mutações do estado inicial da carreira na cópia antes da foto `Before`, separadas por `;` (`wornparts[=n]`, `fullparts`, `balance[=valor]`, `inspdue`, `tbo`; `wornparts` e `fullparts` são exclusivos).
- Saída do `replay` na pasta da execução: `execucao.log`, `relatorio.csv` (UTF-8 com BOM, `;`, inclui coluna `classe`) e `resumo.md` (semente, perna recortada, desfecho esperado e fonte, mutações/caos/rota efetivos e invariantes quebradas no topo). As invariantes incluem `saldo` (< 0,5 centavo), `horimetro_logbook`, `pecas_limites`, `custo_manutencao`, `contrato_pago_uma_vez`, `contrato_falho`, `combustivel_pago`, `acidente` (em perda total), `cenario_refinish`, `cenario_divert`, `cenario_offfield` e `cenario_stopgo`, além de `desfecho` (`Esperado`, conferindo o `# Status Final:` do blackbox do replay). Com `--legs 2`, `resumo.md` traz as seções `Cadeia`, `Perna 1` e `Perna 2`, e `relatorio.csv` traz prefixos `p1.*`, `p2.*` e invariantes `cadeia_perna1`, `cadeia_contrato`, `cadeia_horas`, `cadeia_combustivel`, `cadeia_saldo` e `cadeia_local`.
- Lote `fuzz`:
  - `--runs`: número de iterações (padrão `100`).
  - `--flights`: arquivo `-input.jsonl.gz` (com `@<início>` opcional, ex.: `arquivo.jsonl.gz@3290` ou `@auto`, para selecionar uma perna específica) ou pasta de sementes (repetível; padrão `%LOCALAPPDATA%\FlightCareer\sensor-logs`, ignorando com aviso arquivos em uso por outro processo na varredura de pasta).
  - `--blackbox-dir`: pasta dos blackboxes originais usada para resolver o desfecho esperado de cada semente uma única vez antes do lote.
  - `--db-mode`: `memory` (padrão, mestre + clones isolados em memória com `Pooling=False`) ou `file` (cópia em arquivo por iteração).
  - `--max-failures`: interrompe o lote após N casos falhos (`0` = sem limite).
  - `--keep-failed-db`: salva `flightcareer.db` na pasta do caso falho.
  - `--repro <caso.json>`: reproduz um caso exportado usando banco em arquivo (mesma saída do `replay`, com política de cenário do fuzz).
  - Saída do `fuzz`: `fuzz.csv` (`;`, UTF-8 com BOM, inclui `pernas`, `rota`, `d_pneus_principais`, `d_pneu_bequilha`, `d_freios`, `d_direcao_bequilha`), `resumo.md` (quebras agrupadas, exceções, totais por resultado, top 10 avisos, tabela de desgaste de solo e `WorkingSet64`) e `casos/<i:D4>-<semente>/` apenas para casos falhos (`caso.json` com `pernas` `1|2`, `voo-efetivo-input.jsonl.gz`, `relatorio.csv`, `resumo.md`, blackbox e opcionalmente `flightcareer.db`). O sorteio de aeronave explícita restringe-se aos prefixos do hangar cujo `AircraftType.Model` casa com o `Title` da semente; 15 % dos casos de sementes encadeáveis viram cadeia de 2 pernas (`pernas=2`, `--refuel truck`, sem mutações, caos ou estado), e nos demais 25 % sorteiam uma combinação de rota (`divert`, `offfield`, `stopgo`, `groundfuel`).
- Códigos de saída: `0` = nenhuma verificação `FALHA` (no `fuzz`, nenhuma invariante quebrada ou exceção); `1` = alguma verificação `FALHA` ou erro de execução; `2` = erro de uso/argumentos/arquivo não encontrado.

### Notas de uso do piloto de teste
- `replay` num worktree precisa de `--db <banco do UI>`: o banco padrão e a pasta dos blackboxes originais são procurados ao lado dele.
- Cadeias no `fuzz`: `--flights "<sensor-logs>/20261208-0542-Cessna_C152-input.jsonl.gz@auto"` (com `--seed 7`, 2 cadeias em 20 casos).
- Voos gravados bons como semente: 06/12 09h14 e 23h16 (acidente real), 07/12 06h33, 16/12 05h08 (SDOI → SDLU, 16x) e 08/12 05h42 (4 pernas: `--start` auto, 1240, 2440 e 3290; a 3290 é a pane com pouso forçado; abastecimento real entre 1→2 e 3→4).
- Gravações reais começam com pacotes da tela de carregamento (posição 0/90, no ar): código que varre a linha do tempo deve ignorá-los.
- O blackbox grava em horário local; REC e `-input`, em UTC (a H-4g converte pelo fuso do PC).
- O piloto de teste não escreve no banco do usuário. Cadeia de vários voos com contratos do quadro: arnês fora do git em `src/FlightCareer.TestPilot/bin/Debug/net10.0-windows/logs/test-pilot/cadeia-c152-20261217/arnes/`. Gravar no banco real só com o app fechado, backup e conferência de que o banco não mudou.
