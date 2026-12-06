# Comandos de ferramentas

Lido sob demanda (`AGENTS.md` › 3). Execute a partir da raiz.

```bash
dotnet run --project src/FlightCareer.SimVarProbe [--probe-only] [--duration <seg>] [--filter <regex>]
dotnet run --project src/FlightCareer.Replay -- <csv|csv.gz> [--aircraft <modelo>]
dotnet run --project src/FlightCareer.Replay -- fuzz [--runs <n>] [--aircraft <modelo>] [--seed <n>]
dotnet run --project src/FlightCareer.Replay -- career --aircraft "<modelo>,<modelo>" [--bots <n>] [--days <n>] [--hours-per-day <h>] [--seed <n>] [--policy best|random] [--fast] [--out <pasta>]
dotnet run --project src/FlightCareer.Replay -- career-stab [--days <n>] [--bots <n>] [--seed <n>] [--difficulty easy|medium|hard|all] [--policy all|cauteloso|equilibrado|agressivo] [--fast] [--out <pasta>]
dotnet run --project src/FlightCareer.Replay -- board-report --radius-coverage [--airports SBMT] [--boards 50] [--seed 7] [--level <n>] [--types <ids>] [--db <cópia do flightcareer.db>] [--out <pasta>]
```

## Piloto de teste

Executa voos gravados pelo pipeline real (`FlightMonitor` → `FlightService`, peças e panes) em processo único com relógio virtual, sobre uma cópia isolada do banco (sem alterar o original):

```bash
dotnet run --project src/FlightCareer.TestPilot -- replay <input.jsonl.gz> [--rec <csv>]... [--db <banco>] [--pilot <nome|id>] [--aircraft <prefixo>] [--mission <subId>] [--start auto|<segundos>] [--seed <n>] [--out <pasta>] [--keep-db]
```

- `--rec`: arquivos CSV do REC (se omitido, descobre `<prefixo>.csv` e `<prefixo>-<N>.csv` irmãos do `-input.jsonl.gz`).
- `--db`: banco de origem copiado via backup online (padrão: `src/FlightCareer.UI/bin/Debug/net10.0-windows/flightcareer.db`).
- `--pilot`: nome (sem diferenciar maiúsculas) ou Guid do piloto (opcional quando há apenas um piloto).
- `--aircraft`: prefixo da aeronave (opcional; por padrão casa `AircraftType.Model` com `Title` do início).
- `--mission`: `SubId` da missão desejada.
- `--start`: `auto` (2 s após o último reabastecimento no solo antes da decolagem, ou primeiro `tel` válido no solo) ou segundos a partir do início da gravação.
- `--seed`: semente determinística para `IRandomSource` (padrão `1`).
- `--out`: pasta base das execuções (padrão `<pasta do exe>/logs/test-pilot/<yyyyMMdd-HHmmss>/`).
- `--keep-db`: copia o banco de trabalho para a pasta da execução antes de limpar a pasta temporária.
- Saída na pasta da execução: `execucao.log`, `relatorio.csv` (UTF-8 com BOM, `;`) e `resumo.md` (falhas no topo).
- Códigos de saída: `0` = nenhuma verificação `FALHA`; `1` = alguma verificação `FALHA` ou erro de execução; `2` = erro de uso/argumentos/arquivo não encontrado.
