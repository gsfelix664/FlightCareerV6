# H-2a — Piloto de teste sem interface: motor de voo e comando `replay`

**Branch:** feat/h-2a-piloto-teste · **Commit:** (commit único desta entrega) · **Data:** 2026-12-06

## Plano (antes de codar)
- Atualizar `SimInputLogReader.cs` (`Utc` em `SimInputEntry` e `StartUtc` em `SimInputLog`), `SensorFrameReader.cs` (`InjectDebugFrame` `internal`) e `FlightCareer.UI.csproj` (`InternalsVisibleTo` para `FlightCareer.TestPilot` e `FlightCareer.TestPilot.Tests`).
- Criar `FlightTimeline` (`src/FlightCareer.Infrastructure/Replay/FlightTimeline.cs`) unificando `-input.jsonl.gz` e CSVs do REC por UTC, com `FindAutoStartUtc`, `LastTelAtOrBefore` e `FinalGroundTel`.
- Criar o console `FlightCareer.TestPilot` (`SingleThreadPump`, `DatabaseCopy`, `WorkDbContextFactory`, `FlightPipeline`, `FlightPreparation`, `InputDispatcher`, `ReplayRunner`, `ReplayModels`, `Program`) e incluí-lo em `src/FlightCareer.slnx`.
- Escrever os testes unitários (`FlightTimelineTests.cs` e `Read_SetsUtcOfEachEntryAndStartUtc` em `SimInputRecorderTests.cs`), validar build/testes, rodar o Voo 1 sobre cópia sem tocar no banco do usuário, atualizar docs e commitar.

## O que foi feito
- [src/FlightCareer.Infrastructure/Services/SimInputLogReader.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.Infrastructure/Services/SimInputLogReader.cs): adicionadas propriedades `Utc` em `SimInputEntry` e `StartUtc` em `SimInputLog`, normalizando o campo `t` para `DateTimeKind.Utc`.
- [src/FlightCareer.UI/Services/SensorFrameReader.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.UI/Services/SensorFrameReader.cs) e [src/FlightCareer.UI/FlightCareer.UI.csproj](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.UI/FlightCareer.UI.csproj): adicionado `internal void InjectDebugFrame(SensorFrame)` (só age em `DebugMode`) e `InternalsVisibleTo` para `FlightCareer.TestPilot` e `FlightCareer.TestPilot.Tests`.
- [src/FlightCareer.Infrastructure/Replay/FlightTimeline.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.Infrastructure/Replay/FlightTimeline.cs): linha do tempo ordenada por UTC (`Input` antes de `Frame` em empate, estável), filtro de posição inválida (`lat≈0, lon≈0|±90`), `FindAutoStartUtc()`, `LastTelAtOrBefore()` e `FinalGroundTel()`.
- [src/FlightCareer.TestPilot/FlightCareer.TestPilot.csproj](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/FlightCareer.TestPilot.csproj) e [src/FlightCareer.slnx](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.slnx): novo projeto `net10.0-windows` (`UseWPF=true`, `PlatformTarget=x64`) copiando `Data/**` e `CSV/**` e recebendo `Microsoft.FlightSimulator.SimConnect.dll` e `SimConnect.dll` da referência ao UI.
- Motor em `src/FlightCareer.TestPilot/Engine/`:
  - [SingleThreadPump.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/SingleThreadPump.cs): `SynchronizationContext` de uma única thread para serializar continuações fire-and-forget do `FlightMonitor`.
  - [DatabaseCopy.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/DatabaseCopy.cs) e [WorkDbContextFactory.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/WorkDbContextFactory.cs): backup online `Mode=ReadOnly` para `%TEMP%/FlightCareer-TestPilot/.../flightcareer.db`, `EnsureSchemaUpdatedAsync()`, suporte a `--keep-db` e limpeza no `finally`.
  - [FlightPipeline.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/FlightPipeline.cs): monta `VirtualClock`, `SimConnectService { DebugMode = true }`, `SensorFrameReader`, `FlightService`, catálogos padrão e `FlightMonitor` com `SystemRandomSource(seed)`.
  - [FlightPreparation.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/FlightPreparation.cs): resolve piloto, aeronave, origem/destino esperado (≤ 3 NM), combustível inicial no hangar, destrava interdições/panes/peças só na cópia e seleciona/aceita missão (gerando quadro em contexto isolado quando necessário, pois `MissionGenerator` chama `ChangeTracker.Clear()`).
  - [InputDispatcher.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/InputDispatcher.cs), [ReplayModels.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/ReplayModels.cs), [ReplayRunner.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/ReplayRunner.cs) e [Program.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Program.cs): CLI `replay`, descoberta automática de RECs irmãos, avanço rápido até `startUtc`, entrega de eventos com `VirtualClock` e `Task.Yield()`, repetição final de 6 s virtuais e gravação de `execucao.log`.
- [src/FlightCareer.Tests/Replay/FlightTimelineTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.Tests/Replay/FlightTimelineTests.cs) e [src/FlightCareer.Tests/Services/SimInputRecorderTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.Tests/Services/SimInputRecorderTests.cs): 6 testes novos (5 de timeline + 1 de `SimInputLogReader`).
- [docs/agents/COMANDOS.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/docs/agents/COMANDOS.md) e [docs/CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/docs/CHANGELOG.md): documentado comando `replay` e registrada a entrega.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros (saída filtrada sem erros, `BUILD_EXIT=0`) e `dotnet test src/FlightCareer.Tests` 100 % (`1969/1969`).
- [x] Voo 1 executado sem cliques (`REPLAY_EXIT=0`):
```text
=== Piloto de Teste (replay) ===
Início usado   : 2026-12-06 12:18:19Z
Avião          : PR-DJJ (SDAM → esperado SDAM) | comb. inicial 32,8 gal
Missão         : [instrucao_local] Treinamento em Voo: Setor E (INSTRUÇÃO 2) e Toques em SDAM
Ajustes (2):
  - Combustível do hangar: 28,8 → 32,8 gal
  - Missão aceita na cópia: [instrucao_local] Treinamento em Voo: Setor E (INSTRUÇÃO 2) e Toques em SDAM (SDAM → SDAM)
Alertas (1, últimos 10):
  [ALERTA] SISTEMA INICIALIZADO: O monitoramento começará automaticamente 10 segundos após você ligar os motores e soltar o freio de estacionamento.
Status (22):
  12:18:19Z  PREPARAÇÃO
  12:21:53Z  INICIANDO (10s)
  12:22:03Z  VOO ATIVO
  12:28:11Z  VOANDO
  12:51:57Z  POUSO (474 FPM)
  12:52:02Z  POUSO BOUNCE (526 FPM)
  12:52:03Z  POUSO BOUNCE (580 FPM)
  12:52:04Z  POUSO BOUNCE (668 FPM)
  12:52:14Z  VOANDO
  12:55:03Z  POUSO (424 FPM)
  12:55:05Z  POUSO BOUNCE (470 FPM)
  12:55:13Z  POUSO BOUNCE (486 FPM)
  12:55:14Z  POUSO BOUNCE (617 FPM)
  12:55:15Z  POUSO BOUNCE (691 FPM)
  12:55:16Z  POUSO BOUNCE (801 FPM)
  12:55:26Z  VOANDO
  12:58:01Z  POUSO (313 FPM)
  12:58:02Z  POUSO BOUNCE (378 FPM)
  12:58:03Z  POUSO BOUNCE (381 FPM)
  12:58:18Z  TÁXI / PÁTIO
  12:58:40Z  FINALIZANDO (5s)
  12:58:46Z  MONITORAMENTO PARADO
Resultado      : Success=True | Receita=0,00 | XP=169 | Rating: POUSO DURO (MANUTENÇÃO) (32%) | Lucro Líquido: -R$ 30,20 | XP: +169 (XP Base: 135 (29 min no ar, 52 NM, 1 perna(s)) · Mult. Tipo (instrucao_basica): 1,10x · Mult. Realismo: 1,15x · Mult. Qualidade: 0,70x · +50 Condições IMC · Total: 169 XP) | Contrato(s) não concluído(s): Treinamento em Voo: Setor E (INSTRUÇÃO 2) e Toques em SDAM: Sobrevoo incompleto: ponto(s) não visitado(s): Área SBR459 INSTRUÇÃO 2 (voe na faixa 4.300 a 5.800 ft MSL).
Inspeções pendentes no Hangar: Inspeção visual detalhada de montantes, amortecedores e pneus após toque firme
Duração virtual: 00:36:43 (36,7 min)
Tempo real     : 6,11 s (14927 eventos)
Blackbox       : C:\PROJETOS\FLIGHTCAREERV6-gemini-h\src\FlightCareer.TestPilot\bin\Debug\net10.0-windows\logs\flights\flight_20261206_092203_SDAM_SDAM_PR-DJJ.csv
Pasta execução : C:\PROJETOS\FLIGHTCAREERV6-gemini-h\src\FlightCareer.TestPilot\bin\Debug\net10.0-windows\logs\test-pilot\20261206-110028
```
- [x] Banco do usuário intacto antes e depois do Voo 1 (`C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db` e `-wal`):
```text
=== ANTES ===
Name                  Length LastWriteTime
----                  ------ -------------
flightcareer.db     25579520 06/12/2026 09:30:09
flightcareer.db-wal  6736232 06/12/2026 10:35:11

=== DEPOIS ===
Name                  Length LastWriteTime
----                  ------ -------------
flightcareer.db     25579520 06/12/2026 09:30:09
flightcareer.db-wal  6736232 06/12/2026 10:35:11
```
- [x] `missions_golden.json` não alterado (`git diff --stat` sem ele).
- [x] `docs/CHANGELOG.md`, `docs/agents/COMANDOS.md` e relatório atualizados; commit único na branch `feat/h-2a-piloto-teste`, sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: `Passed! - Failed: 0, Passed: 1969, Skipped: 0, Total: 1969, Duration: 46 s` (`TEST_EXIT=0`).
  - Novos em `FlightCareer.Tests.Replay.FlightTimelineTests`:
    - `Build_OrdersByUtc_InputBeforeFrameOnTie`
    - `FindAutoStart_AfterLastGroundRefuelBeforeLiftoff`
    - `FindAutoStart_NoRefuel_FirstValidGroundTel`
    - `FindAutoStart_NoValidGroundTel_Throws`
    - `FinalGroundTel_IsLastLandingPosition`
  - Novo em `FlightCareer.Tests.Services.SimInputRecorderTests`:
    - `Read_SetsUtcOfEachEntryAndStartUtc`

## Não testado
- Não testado no MSFS (reprodução de voo gravado).

## Dúvidas e decisões para o revisor
- **Achados no Voo 1 (sem alterar `FlightMonitor`):**
  1. Como o `-input.jsonl.gz` de 2026-12-06 09:14 ainda não continha pacotes `fast` (`SimFastFlightState`), o `FlightMonitor` usou o fallback pela telemetria de 1 Hz e registrou `POUSO DURO (MANUTENÇÃO)` (474–801 FPM, com bounces) em vez dos valores originais do voo real (137/220/103 FPM).
  2. A preparação escolheu a missão disponível em SDAM com maior recompensa (`[instrucao_local] Treinamento em Voo: Setor E (INSTRUÇÃO 2)`), enquanto o voo gravado ocorreu no Setor N; por isso `Outcome.Success = True`, porém `Receita = 0,00` com `Sobrevoo incompleto: Área SBR459 INSTRUÇÃO 2`.
- Nenhuma dúvida bloqueante sobre a spec H-2a.
