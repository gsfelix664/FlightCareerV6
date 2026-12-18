# H-2b — Piloto de teste: auditoria por voo, relatório e teste de integração

**Branch:** feat/h-2b-auditoria · **Commit:** (commit único desta entrega) · **Data:** 2026-12-06

## Plano (antes de codar)
- Criar `CareerSnapshot`, `FlightAuditor` (20 verificações de invariantes da carreira) e `ReportWriter` (`relatorio.csv` UTF-8 BOM + `resumo.md` com falhas no topo) em `src/FlightCareer.TestPilot/Audit/`.
- Criar `MissionTrackFit` e atualizar `FlightPreparation` para validar missões contra a trajetória gravada (`OverflyTracker` e `TouchAndGoCounter`) com até 8 tentativas de regeneração determinística do quadro.
- Atualizar `ReplayModels`, `ReplayRunner` (fotos `Before`/`After`, delta de `app-errors.log`, combustível final a bordo) e `Program` (auditoria, relatório e código de saída 0/1/2).
- Criar `ShortFlightScenario` em `src/FlightCareer.TestPilot/Scenarios/` gerando voo sintético de ~10 min a 1 Hz (`tel`, `fuel`, `weight`, `integrity` e `SensorFrame`).
- Criar o projeto `src/FlightCareer.TestPilot.Tests` (incluído em `src/FlightCareer.slnx`) com `TestCareerDatabase` e `ShortFlightIntegrationTests`, rodar build/testes/Voo 1, atualizar docs e commitar.

## O que foi feito
- [src/FlightCareer.TestPilot/Audit/CareerSnapshot.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Audit/CareerSnapshot.cs): snapshot `AsNoTracking` de piloto, aeronave, peças, missão e conjuntos de Ids de transações/voos (consultando objetos completos só para os Ids novos).
- [src/FlightCareer.TestPilot/Audit/FlightAuditor.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Audit/FlightAuditor.cs): implementa as 20 verificações (`inicio`, `fim`, `resultado`, `invalidacao`, `saldo`, `voo_gravado`, `receita`, `duracao`, `missao_fechada`, `xp`, `horas_aviao`, `pousos`, `pecas_saude`, `pecas_horas`, `pecas_contagem`, `local`, `combustivel_hangar`, `blackbox`, `erros_app`, `alertas_erro`), parando nas duas primeiras se `!Started`.
- [src/FlightCareer.TestPilot/Audit/ReportWriter.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Audit/ReportWriter.cs): grava `relatorio.csv` (UTF-8 com BOM, `;`) e `resumo.md` em português com falhas no topo.
- [src/FlightCareer.TestPilot/Engine/MissionTrackFit.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/MissionTrackFit.cs) e [src/FlightCareer.TestPilot/Engine/FlightPreparation.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/FlightPreparation.cs): valida sobrevoos (`OverflyTracker`) e toques (`TouchAndGoCounter`), prioriza missões compatíveis com a trajetória e tenta regenerar o quadro em até 8 tentativas determinísticas quando nenhuma candidata com destino esperado cabe.
- [src/FlightCareer.TestPilot/Engine/ReplayModels.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/ReplayModels.cs), [src/FlightCareer.TestPilot/Engine/ReplayRunner.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Engine/ReplayRunner.cs) e [src/FlightCareer.TestPilot/Program.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Program.cs): captura `Before`/`After`, `AppErrorsBytesBefore`/`AppErrorsNewText` (até 4 KB), `FinalOnboardFuelGallons`, grava relatório ao fim do `replay` e retorna exit code `0` (sem FALHA), `1` (com FALHA/erro) ou `2` (uso).
- [src/FlightCareer.TestPilot/Scenarios/ShortFlightScenario.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot/Scenarios/ShortFlightScenario.cs): gerador de voo curto sintético a 1 Hz (`tel`, `fuel`, `weight`, `integrity` + `SensorFrame` com 7 sensores).
- [src/FlightCareer.TestPilot.Tests/FlightCareer.TestPilot.Tests.csproj](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot.Tests/FlightCareer.TestPilot.Tests.csproj), [TestCareerDatabase.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot.Tests/TestCareerDatabase.cs), [ShortFlightIntegrationTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.TestPilot.Tests/ShortFlightIntegrationTests.cs) e [src/FlightCareer.slnx](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.slnx): suíte de integração ponta a ponta com relógio virtual, teste de determinismo por semente e teste de falha de saldo.
- [AGENTS.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/AGENTS.md), [docs/agents/COMANDOS.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/docs/agents/COMANDOS.md) e [docs/CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/docs/CHANGELOG.md): documentados o novo projeto de testes, os arquivos de saída, códigos de retorno e a entrega H-2b.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros (`BUILD_EXIT=0`).
- [x] `dotnet test src/FlightCareer.Tests --no-build`: `1969/1969` aprovados (`TESTS_EXIT=0`).
- [x] `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: `3/3` aprovados (`TP_TESTS_EXIT=0`):
  - `ShortFlight_RunsEndToEnd_PaidAndAudited`
  - `ShortFlight_SameSeed_SameOutcome`
  - `Auditor_FlagsBalanceMismatch`
- [x] Voo 1 reproduzido com sucesso (`VOO1_EXIT=0`, `Outcome.Revenue = 664,66 > 0`, missão `[circuito_tgl] Circuito de Tráfego (1 TGL)` compatível com `2/1 TGL` na trajetória):
  - Pasta da execução: `src/FlightCareer.TestPilot/bin/Debug/net10.0-windows/logs/test-pilot/20261206-114925` (`relatorio.csv` e `resumo.md` gravados).
  - Contagem da auditoria: `20 OK · 0 AVISO · 0 FALHA`.
  - Seção de falhas colada de `resumo.md`:
```markdown
**Contagem:** 20 OK · 0 AVISO · 0 FALHA

## Falhas
Nenhuma falha.
```
- [x] Banco do usuário intacto antes e depois do Voo 1 (`C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db` e `-wal`):
```text
=== ANTES ===
flightcareer.db     25579520 06/12/2026 09:30:09
flightcareer.db-wal  6736232 06/12/2026 10:35:11

=== DEPOIS ===
flightcareer.db     25579520 06/12/2026 09:30:09
flightcareer.db-wal  6736232 06/12/2026 10:35:11
```
  (Obs.: `flightcareer.db-shm` mantém 32.768 bytes e tem `LastWriteTime` atualizado pelo SQLite ao abrir conexão de leitura para backup online.)
- [x] `UI`, `Application`, `Domain`, `Infrastructure` e `FlightCareer.Tests` não alterados; `missions_golden.json` não alterado.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)` (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: `Passed! - Failed: 0, Passed: 1969, Skipped: 0, Total: 1969, Duration: 48 s` (`TESTS_EXIT=0`).
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: `Passed! - Failed: 0, Passed: 3, Skipped: 0, Total: 3, Duration: 5 s` (`TP_TESTS_EXIT=0`).

## Não testado
- Não testado no MSFS.

## Dúvidas e decisões para o revisor
- `MissionTrackFit` marca contratos especiais (`ContractData` preenchido com gerador `survey`, `skydive`, `multi_stop`, `vfr_triangle`, `round_trip`, `stol_training`, `check_flight`, `ferry_permit`, `patrol`, `line_inspection`, `traffic_orbit`, `sar_pattern`) como não verificados pela trajetória, evitando que `navegacao_vfr` (`SDAM → SDAM` com escalas) vença `circuito_tgl` sem validar as escalas.
- Nenhuma dúvida bloqueante.
