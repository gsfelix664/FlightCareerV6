# B-19 — Regra única de combustível: só pelo Hangar

**Branch:** `fix/b19-combustivel-regra-unica` · **Data:** 2026-12-08

## Plano (antes de codar)
- Renomear `GroundRefuelDetector` para `FuelRiseDetector` (e `GroundRefuelDetectorTests` para `FuelRiseDetectorTests`) via `git mv`, generalizando `onGround` para `inSegment` e adicionando os 2 testes de segmento no ar e saída durante entrega.
- Alterar `FlightMonitor.cs` apenas nos pontos da spec: remover `ChargeStopoverFuel`/`FindNearestAirport`, usar `_groundFuelRise` e `_airFuelRise` + `_unpaidFuelGallons` (`UnpaidFuelGallons`, `HangarFuelGallons`, `RegisterUnpaidFuel`), cancelar monitoramento se combustível subir antes de ativar ou no solo com voo ativo, e invalidar/registrar fora do Hangar em voo, fechamento e cancelamento.
- Atualizar `ReplayModels.cs`, `ReplayRunner.cs`, `FlightAuditor.cs` (`CheckCombustivelHangar`) e `ReportWriter.cs` para descontar `UnpaidFuelGallons` do combustível esperado no Hangar, além de substituir os 2 testes de `RouteMutationTests.cs`.
- Atualizar `docs/sistemas/combustivel.md` (só `Onde está` / `Regras e integridade`) e `docs/CHANGELOG.md`, validar build + testes filtrados e commitar sem push.

## O que foi feito
- `src/FlightCareer.Domain/Fuel/FuelRiseDetector.cs` (renomeado de `GroundRefuelDetector.cs` via `git mv`): classe generalizada para qualquer segmento contínuo (`Update(double simGallons, bool inSegment, DateTime now)`), mantendo inalteradas as regras 1–7, `StabilityWindowSeconds`, `Complete`, `Reset` e propriedades.
- `src/FlightCareer.Tests/Fuel/FuelRiseDetectorTests.cs` (renomeado de `GroundRefuelDetectorTests.cs` via `git mv`): mantidos os 12 testes existentes e adicionados `Update_SegmentoNoAr_ConsumoDeCruzeiroEAbastecimento` e `Update_SaiDoSegmentoDuranteEntrega_ConcluiNaSaida`.
- `src/FlightCareer.UI/Services/FlightMonitor.cs`:
  - Substituído `_groundRefuel` por `_groundFuelRise`, `_airFuelRise`, `_unpaidFuelGallons` e `public double UnpaidFuelGallons`.
  - Removidos `ChargeStopoverFuel` e `FindNearestAirport`.
  - Criados `HangarFuelGallons(SimTelemetry)` e `RegisterUnpaidFuel(double, string)` (registra evento `COMBUSTIVEL_NAO_PAGO` e alerta `COMBUSTÍVEL NÃO PAGO`).
  - Antes da ativação do voo: subida de combustível além da tolerância emite alerta `COMBUSTÍVEL ALTERADO`, registra `INTEGRIDADE` e cancela o monitoramento (`CancelMonitoringAsync`) sem gravar no Hangar.
  - Durante o voo ativo (`OnSimDataReceived`): `_groundFuelRise` monitora `inSegment: data.IsOnGround` e `_airFuelRise` monitora `inSegment: !data.IsOnGround` usando `_clock.UtcNow`; subida em voo registra não pago e invalida; subida no solo registra não pago, invalida e, se ainda no solo, cancela o monitoramento (se já decolou, segue monitorando invalidado até o pouso).
  - Em `UpdateHangarStateAsync`, `CancelMonitoringAsync` e `FinalizeFlightAsync`: `Complete` dos dois detectores, registro/invalidação no fechamento e gravação de `FuelAmount` via `HangarFuelGallons` (mantendo `finalFuelGal: data.FuelTotalGallons` e `_initialFuel` inalterados).
- Piloto de teste:
  - `src/FlightCareer.TestPilot/Engine/ReplayModels.cs`: adicionada propriedade `UnpaidFuelGallons` em `ReplayResult`.
  - `src/FlightCareer.TestPilot/Engine/ReplayRunner.cs`: preenchido `result.UnpaidFuelGallons = pipeline.Monitor.UnpaidFuelGallons;`.
  - `src/FlightCareer.TestPilot/Audit/FlightAuditor.cs`: ajustado `CheckCombustivelHangar` para esperar `Math.Max(0.0, r.FinalOnboardFuelGallons - r.UnpaidFuelGallons)` com tolerância `Math.Max(1.0, esperado * 0.02)` e texto explicativo quando `UnpaidFuelGallons > 0`.
  - `src/FlightCareer.TestPilot/Audit/ReportWriter.cs`: incluída linha `- **Combustível não pago (fora do Hangar):** X gal` quando `UnpaidFuelGallons > 0`.
- `src/FlightCareer.TestPilot.Tests/RouteMutationTests.cs`: removidos `Replay_GroundFuel_IsCharged` e `Replay_GroundFuel_ChargedAsStopoverExpense`; adicionados `Replay_GroundFuel_AfterLanding_InvalidatesAndStaysOutOfHangar` e `Replay_StopGoGroundFuel_CancelsMonitoringAtStop`.
- `docs/sistemas/combustivel.md` e `docs/CHANGELOG.md`: atualizadas referências a `FuelRiseDetector`, seção `Regras e integridade` (sem mexer em `Decisões`) e entrada no fim do `CHANGELOG.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros; `FlightCareer.Tests` 100 %; `FlightCareer.TestPilot.Tests` 100 % (apenas o `Skip` pré-existente do B-13).
- [x] Busca em `src/` por `GroundRefuelDetector|ChargeStopoverFuel|\bFindNearestAirport\b`: 0 ocorrências (apenas `FlightPreparation.FindNearestAirportAsync` pré-existente e fora do escopo em `TestPilot`).
- [x] Snapshot `missions_golden.json` não alterado (`git status` limpo quanto ao arquivo).
- [x] `fuzz` e replays de gravações reais não executados.
- [x] Nenhuma ocorrência de `DateTime.(Now|UtcNow|Today)` ou `catch {}` silencioso nas linhas novas (conferido via `git diff`).
- [x] Declaração explícita de **não testado no MSFS** abaixo.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/combustivel.md` (só `Onde está` e `Regras e integridade`) atualizados.
- [x] Commit único `fix(combustivel): combustível posto com o monitoramento ligado fica fora do Hangar (B-19)` na branch `fix/b19-combustivel-regra-unica` (sem push).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 Error(s), 89 Warning(s) pré-existentes (exit 0).
- `dotnet test src/FlightCareer.Tests --no-build`: Passed: 2017, Failed: 0, Skipped: 0, Total: 2017, Duration: 46 s (inclui os 14 testes de `FuelRiseDetectorTests`).
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: Passed: 151, Failed: 0, Skipped: 1 (`InvariantTests.Replay_ChaosRefinish_DoesNotPayTwice`, pré-existente B-13), Total: 152, Duration: 25 s (inclui os 2 novos testes em `RouteMutationTests`).

## Não testado
- Não testado no MSFS (abastecimento ao vivo pelo menu do sim antes de ativar o voo, numa escala com motor ligado e em voo).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida pendente.
