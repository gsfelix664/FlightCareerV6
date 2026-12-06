# B-7 — Toque pela telemetria de 1 Hz (sem leitura rápida)

**Branch:** fix/b7-toque-1hz · **Commit:** (commit único desta entrega) · **Data:** 2026-12-06

## Plano (antes de codar)
- Criar `SlowTouchdownEstimator` em `src/FlightCareer.Domain/Components/SlowTouchdownEstimator.cs` (lógica pura: `HasContact`, `ContactFpm`, `Reset`, `Update`, `RateOr`).
- Criar `src/FlightCareer.Tests/Components/SlowTouchdownEstimatorTests.cs` com os 7 testes unitários da spec.
- Atualizar `src/FlightCareer.UI/Services/FlightMonitor.cs` conforme § 4.2: instanciar `_slowTouchdown`, resetar junto de `_touchdown.Reset()`, atualizar em todo quadro antes da detecção de toque, substituir `VelocityBodyY` por `_slowTouchdown.RateOr(data.VerticalSpeed)` na detecção e na finalização, exigir `slowContact` no quique, incrementar `_flightTouchdowns` e gravar evento `TOQUE_1HZ` no blackbox.
- Executar build da solução, `FlightCareer.Tests`, `FlightCareer.TestPilot.Tests` e replay do voo 1 (`20261206-0914-C172SP_G1000_Passengers-input.jsonl.gz`), atualizando `docs/sistemas/voo-integridade.md`, `docs/BACKLOG.md` e `docs/CHANGELOG.md`.

## O que foi feito
- [src/FlightCareer.Domain/Components/SlowTouchdownEstimator.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-b7/src/FlightCareer.Domain/Components/SlowTouchdownEstimator.cs): classe `sealed` pura que registra `Math.Max(0.0, -verticalSpeedFpm)` somente na transição ar→solo (`_wasOnGround == false && onGround`), ignorando o 1º quadro após `Reset` e mantendo `ContactFpm` constante enquanto permanecer no solo.
- [src/FlightCareer.Tests/Components/SlowTouchdownEstimatorTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-b7/src/FlightCareer.Tests/Components/SlowTouchdownEstimatorTests.cs): 7 testes cobrindo primeiro quadro, captura no 1º quadro no solo, solo contínuo, quique (ar→solo→ar→solo), contato subindo (`VS > 0`), `RateOr` sem/com contato e `Reset`.
- [src/FlightCareer.UI/Services/FlightMonitor.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-b7/src/FlightCareer.UI/Services/FlightMonitor.cs): adicionado `_slowTouchdown`, resets em `StartMonitoring` e `ActivateFlight`, atualização por quadro antes da detecção, substituição de `VelocityBodyY` por `_slowTouchdown.RateOr(data.VerticalSpeed)` no pouso e na finalização, condição `slowContact` no quique, incremento de `_flightTouchdowns` e registro de `TOQUE_1HZ` no blackbox.
- [docs/sistemas/voo-integridade.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-b7/docs/sistemas/voo-integridade.md), [docs/BACKLOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-b7/docs/BACKLOG.md) e [docs/CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-b7/docs/CHANGELOG.md): documentada a regra do `SlowTouchdownEstimator`, movido `B-7` para "Feito — conferir no voo" e adicionada entrada ao final do changelog.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros (`0 Error(s)`, `BUILD_EXIT=0`).
- [x] `dotnet test src/FlightCareer.Tests` 100 % (`1976/1976`, `TESTS_EXIT=0`).
- [x] `dotnet test src/FlightCareer.TestPilot.Tests` 100 % (`3/3`, `TP_TESTS_EXIT=0`).
- [x] Snapshot `missions_golden.json` intacto (não alterado no `git status`).
- [x] Replay do voo 1 executado (usando `--db C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db` pois o worktree não possui cópia local de `flightcareer.db`; o banco original permaneceu intacto): exatamente 3 status `POUSO (...)` com 128, 256 e 160 FPM, nenhum `POUSO BOUNCE`, nenhuma inspeção `HARD_LANDING_INSPECTION` e auditoria `20 OK`. Linhas observadas:

```text
  12:51:57Z  POUSO (128 FPM)
  12:52:14Z  VOANDO
  12:55:03Z  POUSO (256 FPM)
  12:55:26Z  VOANDO
  12:58:01Z  POUSO (160 FPM)
  12:58:18Z  TÁXI / PÁTIO
```
```text
Auditoria      : 20 OK | 0 AVISO | 0 FALHA
```
  (No blackbox `flight_20261206_092203_SDAM_SDAM_PR-DJJ.csv`: 3 eventos `TOQUE_1HZ` de 128, 256 e 160 fpm; `Touchdown FPM: 256 fpm`; sem `HARD_LANDING`.)
- [x] Docs atualizados (`voo-integridade.md`, `BACKLOG.md`, `CHANGELOG.md`).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)`, `87 Warning(s)` pré-existentes (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: `Passed! - Failed: 0, Passed: 1976, Skipped: 0, Total: 1976, Duration: 51 s` (novos: `PrimeiroQuadro_NaoContaContato`, `ArParaSolo_GuardaVsDoPrimeiroQuadroNoSolo`, `SoloContinuo_NaoGeraNovoContato`, `Quique_GeraSegundoContato`, `ContatoSubindo_DaZero`, `RateOr_SemContato_UsaDescidaAtual`, `Reset_EsqueceContato`).
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: `Passed! - Failed: 0, Passed: 3, Skipped: 0, Total: 3, Duration: 5 s`.
- `dotnet run --no-build --project src/FlightCareer.TestPilot -- replay "$env:LOCALAPPDATA\FlightCareer\sensor-logs\20261206-0914-C172SP_G1000_Passengers-input.jsonl.gz" --db "C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db"`: `Success=True | Receita=664,66 | XP=203 | Rating: BOM (87%)`, `Auditoria : 20 OK | 0 AVISO | 0 FALHA`, `REPLAY_EXIT=0`.

## Não testado
- Não testado no MSFS ao vivo (só replay do voo 1 e testes automatizados).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante.
