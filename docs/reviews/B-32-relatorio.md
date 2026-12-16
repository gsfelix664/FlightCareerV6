# B-32 — Efeito da pane no motor certo (motores 1 a 4)

**Branch:** fix/b32-motor-atingido · **Commit:** commit único desta entrega · **Data:** 2026-12-16

## Plano (antes de codar)
- Adicionar `EngineIndex` em `AircraftDefect` e na tabela `AircraftDefects` (`AppDbContext.EnsureSchemaUpdatedAsync` idempotente), além dos helpers por motor em `DefectCatalog` (`IsPerEngine`, `EffectiveEngine`, `EngineFailureEvent`, `ToggleEventFor`, `TitleFor`).
- Estender `ISimConnectService`, seus dublês de teste e `SimConnectService` com suporte aos motores 1..4 em fogo, óleo, magnetos, toggles (`TOGGLE_ENGINE2..4_FAILURE` via `ReportEngineFailed` e `_untrackedToggles`) e o gancho `CommandTap`.
- Refatorar `SimFailureActuator` e `ComponentFlightSession` para estado e atuação por motor (`1..4`), leitura dos motores 2..4 via `SensorFrame` e sorteio de motor para eventos externos com efeito em multimotores.
- Atualizar `PersistentFailureService` e `FlightMonitor` para registrar, reaplicar, vigiar, liberar e detectar por borda panes nos motores 1..4 preservando o monomotor intacto.
- Adicionar teste de migração em `ComponentPersistenceTests`, criar `MultiEngineFailureEffectTests`, validar build/testes, atualizar `docs/sistemas/` e `docs/CHANGELOG.md`, e commitar na branch `fix/b32-motor-atingido`.

## O que foi feito

### Arquivos quentes alterados (detalhe por arquivo)
- `src/FlightCareer.UI/Services/SimConnectService.cs`:
  - Adicionadas ao **fim** do enum `DEFINITIONS` as definições de escrita `EngineFireState2..4`, `OilLeakState2..4`, `WriteLeftMagneto2..4` e `WriteRightMagneto2..4`, registradas em `Connect()` (nenhum `AddToDef`, `AddFailureDef`, `SimTelemetry` ou `SimFailureState` alterado).
  - Atualizados `SetEngineFire(bool, int engineIndex = 1)`, `SetOilLeakedPercent(double, int engineIndex = 1)` e `WriteMagneto(bool, bool, int engineIndex = 1)` para despachar ao motor `1..4` via `DefectCatalog.EffectiveEngine`.
  - Adicionado `internal event Action<string>? CommandTap;` disparado no início de `SendEvent`, `SendEventEx`, `SetEngineFire`, `SetOilLeakedPercent` e `WriteMagneto`, mesmo sem conexão com o SimConnect.
  - Adicionado `ReportEngineFailed(int engine, bool failed)` e suporte a `TOGGLE_ENGINE2..4_FAILURE` em `ToggleFailureEvents`, `IsToggleFailureActive`, `SetFailure`, `ForceClearFailure` e `ClearSimFailures` (usando `_untrackedToggles` para proteger contra duplo toggle antes da chegada do próximo `SensorFrame`, e enviando no máximo um toggle por evento sem reenviar se `active == false`).
  - Limpeza de `_reportedEngineFailed` em `Disconnect`, `ResetDebugInjection` e `HandleAircraftReloaded` (compartilhado por `OnRecvEventFilename` e `InjectDebugReload`).
- `src/FlightCareer.UI/Services/SimFailureActuator.cs`:
  - Adicionado `EngineIndex` em `FlightFailureRecord` e o struct `EngineReadings`.
  - Estado de fogo (`FireActive`, `DestroyedByFire`, `FireBurnSeconds`, `FireCoolingSeconds`), óleo (`OilLeakedPercent`, `OilLeakRatePerMin`, `LastTransmittedLeak`) e throttle de magneto por motor (`1..4`), além de `_active` indexado por `(FailureEffect, int Engine)`.
  - `IsEngineOnFire`, `OilLeakedPercent` e `IsActive(effect)` preservados (qualquer motor / maior valor) e adicionada sobrecarga `IsActive(effect, engineIndex)`.
  - Adicionado `UpdateSensorFrame(SensorFrame)` e `ReadingsFor(int engine, SimTelemetry data)`: motor 1 lê sempre de `SimTelemetry`; motores 2..4 leem do último `SensorFrame` (chaves `eng-combustion`, `dmg-eng-on-fire`, `eng-mixture-lever-position`, `turb-condition-lever-position`, `fuel-pump-switch`, `oil-leaked-percent`, `eng-left-magneto`, `eng-right-magneto`, `eng-starter-active` com sufixo `:n`, e fallback ao motor 1 se ausente).
  - `Apply(..., int engineIndex = 0)` atua no motor efetivo; `RecoverEngineFailure()` continua só no motor 1; `ProcessFire`, `ProcessOilLeak` e `Enforce` iteram motores `1..4` (dano contínuo mantido nas barras `engine`/`oil` passadas a `Process`); `Reset(clearSimState)` limpa somente os motores alterados pelo app.
  - Descrições operacionais de fogo extinto/motor destruído e falhas em motor >= 2 recebem ` (motor n)` se ainda não mencionarem o motor.
- `src/FlightCareer.UI/Services/ComponentFlightSession.cs`:
  - Adicionado `UpdateSensorFrame(SensorFrame)` repassando ao atuador.
  - Em `PickEventEngine`, removido o atalho que devolvia `1` quando `Effect != FailureEffect.None`; em monomotor continua devolvendo `0` sem consumir RNG.
  - `ProcessTick` (eventos externos) e `ApplyMode` repassam `engineIndex` para `_actuator.Apply` e gravam `EngineIndex` (e sufixo ` (motor n)` na descrição de desgaste quando `engineIndex >= 2`) em `FlightFailureRecord`.
- `src/FlightCareer.UI/Services/FlightMonitor.cs`:
  - Ligado `sensorFrames.OnFrame += _failures.UpdateSensorFrame;`.
  - Removida a constante `NativeDefectEngine = 1`; `OnDefectRecorded` usa `DefectCatalog.EffectiveEngine(defect.EngineIndex)` em `_parts.ClampGroup`.
  - `OnAircraftFailureTriggered` passa `failure.EngineIndex` para `ExpectEngineFailureFromAddon` e `_persistentFailures.Record`.

### Demais arquivos alterados ou criados
- `src/FlightCareer.Domain/Entities/AircraftDefect.cs`: adicionada propriedade `EngineIndex`.
- `src/FlightCareer.Domain/Services/DefectCatalog.cs`: adicionados `IsPerEngine`, `EffectiveEngine`, `EngineFailureEvent`, `ToggleEventFor` e `TitleFor`.
- `src/FlightCareer.Infrastructure/Persistence/AppDbContext.cs`: coluna `EngineIndex INTEGER NOT NULL DEFAULT 0` adicionada ao `CREATE TABLE` e ao `ALTER TABLE` idempotente de `AircraftDefects` em `EnsureSchemaUpdatedAsync`.
- `src/FlightCareer.Application/Interfaces/ISimConnectService.cs`, `src/FlightCareer.Tests/Components/TurbineDegradationTests.cs`, `src/FlightCareer.Tests/Services/SimInputRecorderTests.cs`: assinaturas de `SetEngineFire` e `SetOilLeakedPercent` com `int engineIndex = 1`.
- `src/FlightCareer.UI/Services/PersistentFailureService.cs`: chave composta código + motor para códigos por motor; `Record(..., int engineIndex = 0)` usando `TitleFor`; `ExpectEngineFailureFromAddon(int engineIndex = 1)` por motor; `ApplyAll`/`ReleaseResolved`/`Enforce`/`EnforceSecondaryEngines` usando o motor da pane e `SensorFrame` para motores 2..4; `OnSensorFrame` chamando `ReportEngineFailed` (inclusive no modo vigia) e `DetectNativeSecondaryEngines` por borda 0 → 1 para falha, fogo e dano ≥ 10 % nos motores 2..4 (zerando referências ao recarregar/perder quadro); motor 1 em `DetectNative` mantido intacto.
- `src/FlightCareer.Tests/Components/ComponentPersistenceTests.cs`: adicionado `BancoAntigo_DefeitoSemEngineIndex_MigraComZero`.
- `src/FlightCareer.TestPilot.Tests/MultiEngineFailureEffectTests.cs`: criados os 15 testes da spec via `CommandTap`.
- `docs/sistemas/panes-persistentes.md`, `docs/sistemas/desgaste-falhas.md`, `docs/CHANGELOG.md`: atualizados com as mudanças da B-32.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros (`0 Warning(s), 0 Error(s)`).
- [x] `dotnet test src/FlightCareer.Tests` 100 % (2181 aprovados, 0 falhas) e `dotnet test src/FlightCareer.TestPilot.Tests` 100 % (201 aprovados, 0 falhas).
- [x] `missions_golden.json` igual (não alterado; verificado via `git diff --stat`).
- [x] Relatório lista arquivo quente por arquivo quente o que mudou e declara não testado no MSFS.
- [x] `docs/sistemas/panes-persistentes.md`, `docs/sistemas/desgaste-falhas.md` e `docs/CHANGELOG.md` atualizados.
- [x] Commit único na branch `fix/b32-motor-atingido`: `fix(voo): efeito da pane no motor atingido (B-32)`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos.
- `dotnet test src/FlightCareer.Tests --no-build`: 2181 aprovados, 0 falhas (novo: `BancoAntigo_DefeitoSemEngineIndex_MigraComZero`).
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 201 aprovados, 0 falhas (novos: 15 testes em `MultiEngineFailureEffectTests`: `FalhaDoMotor2_EnviaToggleDoMotor2`, `FalhaDoMotor1_EnviaToggleDoMotor1`, `PecaSemMotor_UsaMotor1`, `FogoNoMotor2_ApagaComMisturaDoMotor2Cortada`, `OleoDoMotor2_NaoMexeNoMotor1`, `AlternadorDoMotor2`, `MagnetoDoMotor2`, `SetFailure_Motor2_DuasVezes_EnviaUmSo`, `ClearSimFailures_Motor2_EnviaUmToggleSo`, `ClearSimFailures_Motor2JaReparado_NaoEnvia`, `DuasFalhasDeMotor_AbremDuasPanes`, `MesmaFalhaNoMesmoMotor_AbreUma`, `DeteccaoNativa_Motor2_PorBorda`, `PaneDoMotor2_ReaplicadaAoRecarregar_ELiberadaNoReparo`, `AveComEfeito_VaiParaOMotorSorteado`).

## Não testado
- Não testado no MSFS (execução real com SimConnect conectado e aeronave multimotor no simulador para confirmar `TOGGLE_ENGINE2..4_FAILURE`, `MAGNETO2..4_*`, `ENG ON FIRE:2..4`, `GENERAL ENG OIL LEAKED PERCENT:2..4` e atraso real dos quadros do `SensorFrameReader`).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. Nota sobre escala de leitura: em `sensor_registry.json`, `turb-condition-lever-position` está registrado com unidade `enum` (`0` = cut-off, `1` = low idle, `2` = high idle), enquanto `SimTelemetry.ConditionLever` usa `Percent` (0–100); em `SimFailureActuator.ReadingsFor`, valores `0..2.5` do `SensorFrame` são convertidos proporcionalmente (`val * 50.0`) para manter compatibilidade com o limiar `< 5.0` de corte de combustível em turbinas.
