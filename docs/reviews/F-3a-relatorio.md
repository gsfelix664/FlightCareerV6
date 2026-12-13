# F-3a — SimVarProbe: modo `circuits` (mapa elétrico por aeronave)

**Branch:** `feat/f3a-mapa-circuitos` · **Data:** 2026-12-13

## Plano (antes de codar)
- Criar lógica pura em `src/FlightCareer.Domain/Sensors/Probe/Circuits/`: catálogo de tipos `2..70` (`CircuitTypeCatalog`), snapshots e modelos (`CircuitMapModels`), analisador de ensaios (`CircuitMapAnalyzer`), construtor de mapa (`ElectricalMapBuilder`), escritores CSV/JSON (`CircuitMapReportWriter`) e avaliador de segurança (`CircuitSafetyEvaluator`).
- Implementar `src/FlightCareer.SimVarProbe/CircuitMapSession.cs` com conexão SimConnect dedicada, uma definição por SimVar, leituras `ONCE` frescas por rodada, escrita por `SetDataOnSimObject`, submodos `--read-only`, `--pull <n>` e varredura completa, além de restauração garantida no `finally`/Ctrl+C.
- Desviar o subcomando `circuits` e atualizar `--help` em `src/FlightCareer.SimVarProbe/Program.cs` sem tocar em `ProbeSession.cs` nem no app principal.
- Adicionar testes unitários em `src/FlightCareer.Tests/Sensors/Probe/CircuitMapTests.cs`, atualizar `tools/simvar_probe/README.md`, `docs/agents/COMANDOS.md` e `docs/CHANGELOG.md`.

## O que foi feito
- `src/FlightCareer.Domain/Sensors/Probe/Circuits/CircuitTypeCatalog.cs`: catálogo dos 69 tipos elétricos (`2..70`) do SDK 2024 com `MapKey` em camelCase, `EvidenceSimVars` conferidas contra `simvar_probe_list.csv` (incluindo `LIGHT PEDESTRAL ON` e `BREAKER AVNBUS1/2` sem índice), resolução de slots `:k` e geração de slots candidatos `0..4`.
- `src/FlightCareer.Domain/Sensors/Probe/Circuits/CircuitMapModels.cs`: modelos `CircuitSnapshot`, `CircuitTrial`, `CircuitTypeMatch`, `CircuitTrialResult`, `AmbiguousCircuit` e `CircuitMapBuildResult`.
- `src/FlightCareer.Domain/Sensors/Probe/Circuits/CircuitMapAnalyzer.cs`: analisa Before/During/After para `Breaker` (`CIRCUIT BREAKER PULLED:n` 0→1→0) e `Connection` (`CIRCUIT CONNECTION ON:n` 1→0→1), classifica evidências na direção correta, isola mudanças não restauradas em `Noise`, ignora ausentes e deduplica tipos (com `:k` subsumindo `:0`).
- `src/FlightCareer.Domain/Sensors/Probe/Circuits/ElectricalMapBuilder.cs`: agrega ensaios aceitos por circuito, separa circuitos com múltiplos tipos em `Ambiguous`, ordena múltiplos circuitos do mesmo tipo (`com`, `com2`, ...) por índice local (e global como desempate) e lista tipos declarados sem mapa em `Unmapped`.
- `src/FlightCareer.Domain/Sensors/Probe/Circuits/CircuitMapReportWriter.cs`: gera `circuits-report.csv` (cultura invariante + escape CSV) e `electrical-map.json` no formato da spec.
- `src/FlightCareer.Domain/Sensors/Probe/Circuits/CircuitSafetyEvaluator.cs`: valida `SIM ON GROUND = 1`, `GROUND VELOCITY < 1 kt`, `BRAKE PARKING POSITION = 1` e `GENERAL ENG COMBUSTION:1..4 = 0`.
- `src/FlightCareer.SimVarProbe/CircuitMapSession.cs` e `Program.cs`: subcomando `circuits` com `--max-circuit`, `--settle-ms`, `--out`, `--read-only`, `--pull`, `--yes`, leitura `ONCE` fresca sem cache, validação única de slots de evidência, atalho para circuitos inexistentes e restauração obrigatória no `finally`/Ctrl+C (código 3 se falhar).
- `src/FlightCareer.Tests/Sensors/Probe/CircuitMapTests.cs`: 18 testes unitários cobrindo catálogo, analisador, construtor, JSON, CSV em `pt-BR` e avaliador de segurança.
- `tools/simvar_probe/README.md`, `docs/agents/COMANDOS.md` e `docs/CHANGELOG.md`: documentação do modo `circuits` e registro da entrega.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros após a última edição.
- [x] `dotnet test src/FlightCareer.Tests` 100 % aprovado após a última edição (`2101/2101`, incluindo `18/18` em `CircuitMapTests`).
- [x] `missions_golden.json` inalterado (`git diff --stat` sem alterações fora do escopo; `ProbeSession.cs` e UI intocados).
- [x] `dotnet run --project src/FlightCareer.SimVarProbe -- --help` e `circuits --help` exibem o modo novo.
- [x] `dotnet run --project src/FlightCareer.SimVarProbe -- circuits --read-only` sem MSFS devolve código `1` e mensagem clara:
  ```text
  =================================================
     FlightCareer SimVarProbe — Mapa de Circuitos  
  =================================================
  Modo: Somente leitura (--read-only)
  Conectando ao Microsoft Flight Simulator...
  Não foi possível conectar ao Microsoft Flight Simulator: Unexpected HRESULT has been returned from a call to a COM component. (HRESULT 0x80004005)
  Verifique se o simulador está aberto e com uma aeronave carregada.
  READONLY_EXIT=1
  ```
- [x] `docs/CHANGELOG.md` atualizado com `## 2026-12-13 - Mapa de circuitos no SimVarProbe (F-3a) (Gemini)`.

## Build e testes
- `dotnet build src/FlightCareer.slnx`: 0 erros (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --filter "FullyQualifiedName~CircuitMapTests"`: 18 aprovados, 0 falhas (`CIRCUIT_TEST_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: 2101 aprovados, 0 falhas, 0 ignorados (`TEST_EXIT=0`).

## Não testado
- **Não testado no MSFS**: conexão SimConnect real, leitura de `ELECTRICAL CIRCUIT EXISTS:2..70`, comportamento real de `SetDataOnSimObject` em `CIRCUIT BREAKER PULLED:n` e `CIRCUIT CONNECTION ON:n`, submodo `--pull <n>`, restauração após Ctrl+C com o simulador aberto e validação da geração real de `circuits-report.csv` e `electrical-map.json` numa aeronave.

## Dúvidas e decisões para o revisor
- **Decisão (`CIRCUIT NAVCOM1..4 ON` / `BREAKER NAVCOM1..4`)**: não incluídas como `EvidenceSimVars` em `NAV` (34) nem em `COM` (35), pois nos tipos `2..70` do SDK não há tipo `NAVCOM` dedicado e associá-las a ambos tornaria `NAV`/`COM` ambíguos (ou associá-las a um só classificaria rádios combinados errado). Os tipos 34 e 35 usam `CIRCUIT NAV ON` e `CIRCUIT COM ON`. Caso o C152/C172 use `NAVCOM` sem disparar `CIRCUIT NAV ON`/`CIRCUIT COM ON`, pode-se criar um mapeamento explícito ou decidir para qual tipo atribuir após o primeiro teste no MSFS.
