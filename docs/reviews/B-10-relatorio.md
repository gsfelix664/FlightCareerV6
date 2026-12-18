# B-10 — Salto de posição sem slew invalida o voo

**Branch:** `fix/b10-salto-posicao` · **Data:** 2026-12-08

## Plano (antes de codar)
- Criar `PositionJumpDetector` em `FlightCareer.Domain/Integrity/PositionJumpDetector.cs` com o contrato e regras de distância por velocidade (`MinSpeedKnots = 30`, `SpeedMargin = 2`, `FixedToleranceMeters = 1000`), ignorando pacotes de tela de carregamento (`0/0`, `0/±90`, `|lat| >= 89,9`, não finitos) e zerando a referência em `slewActive`.
- Criar os 9 testes unitários em `FlightCareer.Tests/Integrity/PositionJumpDetectorTests.cs`.
- Integrar `_positionJump` apenas nos pontos especificados de `FlightMonitor.cs` (campo, resets e chamada em `OnSimDataReceived` chamando `InvalidateFlight`).
- Remover o `Skip` de `Replay_ChaosTeleport_Invalidates` em `ChaosTests.cs`.
- Validar com `dotnet build src/FlightCareer.slnx`, `dotnet test src/FlightCareer.Tests` e `dotnet test src/FlightCareer.TestPilot.Tests`, e atualizar `BACKLOG.md`, `voo-integridade.md` e `CHANGELOG.md`.

## O que foi feito
- `src/FlightCareer.Domain/Integrity/PositionJumpDetector.cs`: criado detector puro de domínio (`PositionJumpVerdict` e `PositionJumpDetector`) com distância via `LocationUtils.CalculateDistanceMeters`, piso de `30 kt`, fator `2x`, tolerância fixa de `1.000 m`, escalonamento por `simulationRate` (mínimo 1) sem teto de `SimTimeStep`, reancoragem após cada pacote válido, reset da referência em `slewActive` e preservação da referência ao ignorar pacotes de tela de carregamento/não finitos.
- `src/FlightCareer.Tests/Integrity/PositionJumpDetectorTests.cs`: criados os 9 testes unitários cobrindo cruzeiro normal, salto de 50 NM em 1 s, `simRate = 4x`, gap de 30 s, slew durante movimento, pacotes de tela de carregamento `(0, 90)` e `(0, 0)`, reancoragem após detecção, jitter em velocidade zero e `Reset()`.
- `src/FlightCareer.UI/Services/FlightMonitor.cs`: adicionado `_positionJump`, chamado `_positionJump.Reset()` em `StartMonitoring` e `ActivateFlight`, e avaliado `_positionJump.Update(...)` em `OnSimDataReceived` após o cálculo de `simDt` chamando `InvalidateFlight` quando `jump.Detected`.
- `src/FlightCareer.TestPilot.Tests/ChaosTests.cs`: removido o `Skip` de `Replay_ChaosTeleport_Invalidates`.
- `docs/BACKLOG.md`, `docs/sistemas/voo-integridade.md` e `docs/CHANGELOG.md`: atualizado estado do B-10, documentado o detector e registrada entrada no histórico.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e 100 % verde em `FlightCareer.Tests` e `FlightCareer.TestPilot.Tests` (incluindo `Replay_ChaosTeleport_Invalidates` sem Skip e `Replay_ChaosCtd_RecoversWithoutCorruption`) — verificado após última edição de código.
- [x] `missions_golden.json` intacto — confirmado via `git status` (não modificado).
- [x] Resumo dos três comandos colado abaixo, sem rodar replays de voos reais nem simulações longas (`career-stab`).
- [x] Declaração explícita do que não foi testado no MSFS ao vivo.
- [x] `docs/CHANGELOG.md`, `docs/sistemas/voo-integridade.md` e `docs/BACKLOG.md` atualizados.
- [x] Commit único `fix(voo): salto de posição sem slew invalida o voo (B-10)` na branch `fix/b10-salto-posicao` sem push.

## Build e testes
```text
$ dotnet build src/FlightCareer.slnx -v q -nologo
    10 Warning(s)
    0 Error(s)
Time Elapsed 00:00:14.27
BUILD_EXIT=0

$ dotnet test src/FlightCareer.Tests --no-build
Passed!  - Failed:     0, Passed:  2003, Skipped:     0, Total:  2003, Duration: 41 s - FlightCareer.Tests.dll (net10.0)
TESTS_EXIT=0

$ dotnet test src/FlightCareer.TestPilot.Tests --no-build
Passed!  - Failed:     0, Passed:    29, Skipped:     0, Total:    29, Duration: 6 s - FlightCareer.TestPilot.Tests.dll (net10.0)
TESTPILOT_EXIT=0
```
- Novos testes em `FlightCareer.Tests`: `Update_CruiseAt120Kt_NeverDetects`, `Update_Jump50NmIn1s_Detects`, `Update_SimRate4x_NoDetection`, `Update_LongGap30s_NoDetection`, `Update_SlewDuringMove_NoDetection`, `Update_LoadingScreenPacket_Ignored`, `Update_AfterDetection_ReanchorsToNewPosition`, `Update_GroundJitter_SmallJumpAtZeroSpeed_NoDetection`, `Reset_ForgetsReference`.
- Teste reativado em `FlightCareer.TestPilot.Tests`: `Replay_ChaosTeleport_Invalidates`.

## Não testado
- Não testado no MSFS ao vivo: teleporte pelo mapa do simulador durante o voo, aceleração de tempo real no simulador (`SIMULATION RATE`) e retomada de voo após CTD ao vivo.

## Dúvidas e decisões para o revisor
- Filtro de tela de carregamento em `PositionJumpDetector.Update`: a § 4 da spec citava `|lat| < 1e-6 && |lon| < 1e-6` ou `|lat| >= 89.9`, enquanto a § 2 (`TouchdownWindows.cs:36`) e a § 5 (`Update_LoadingScreenPacket_Ignored` com `(0, 90)` e `(0, 0)`) também exigem ignorar `0/±90` (longitude ±90 com latitude 0). Adotou-se o mesmo critério de `TouchdownWindows.HasValidPosition` / `ReplayRunner.IsValidPosition` (`|lat| < 0,001 && (|lon| < 0,001 || ||lon| - 90| < 0,01)`) combinado com `|lat| >= 89,9` e `!double.IsFinite`.
