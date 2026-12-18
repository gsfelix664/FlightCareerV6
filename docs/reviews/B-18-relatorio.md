# B-18 — Cobrar combustível posto no solo durante o voo ativo

**Branch:** `fix/b18-combustivel-escala` · **Data:** 2026-12-08

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Fuel/GroundRefuelDetector.cs` (lógica pura, janela de estabilidade de 10 s, consumo gradual abaixando a base, proteção contra quedas bruscas e picos isolados, conclusão na decolagem e via `Complete`).
- Integrar em `src/FlightCareer.UI/Services/FlightMonitor.cs` apenas nos 6 pontos da spec (`_groundRefuel`, `StartMonitoring`, `OnSimDataReceived`, `ChargeStopoverFuel` + `FindNearestAirport` síncrono, `FinalizeFlightAsync` e `CancelMonitoringAsync`), usando `_clock.UtcNow` / `_clock.Now` e sem gravar `FuelAmount` nem disparar `OnFuelTruckCharged` no fechamento/cancelamento.
- Criar os 12 testes unitários em `src/FlightCareer.Tests/Fuel/GroundRefuelDetectorTests.cs`, reativar `Replay_GroundFuel_IsCharged` e converter `Replay_GroundFuel_ReportsFinding` em `Replay_GroundFuel_ChargedAsStopoverExpense` em `src/FlightCareer.TestPilot.Tests/RouteMutationTests.cs`.
- Atualizar `docs/sistemas/combustivel.md` e `docs/CHANGELOG.md`, validar build + as duas suítes de teste e registrar o commit único na branch.

## O que foi feito
- `src/FlightCareer.Domain/Fuel/GroundRefuelDetector.cs`: nova classe pública `sealed` com `StabilityWindowSeconds = 10.0`, `Tolerance = Math.Max(0.1, toleranceGallons)`, `Update(simGallons, onGround, now)`, `Complete(simGallons)` e `Reset()`.
- `src/FlightCareer.UI/Services/FlightMonitor.cs`:
  - Campo `_groundRefuel` inicializado em `StartMonitoring` com `fuelTolerance`.
  - Chamada a `_groundRefuel.Update(data.FuelTotalGallons, data.IsOnGround, _clock.UtcNow)` em `OnSimDataReceived` logo após `_fuelIntegrity`, cobrando com `notifyUi: true`.
  - Novo método síncrono `ChargeStopoverFuel` e helper síncrono `FindNearestAirport` (caixa ±0,5°, fallback para `_originIcao`, tier padrão 3, preço via `FlightCareer.Application.Services.FuelPriceService.GetCurrentPrice(fuelType, tier, _clock.Now.Date)`, multiplicador `DifficultyEconomy.For(pilot.Difficulty).CostMultiplier`, atualização de `_initialFuel` e `_pilot.Balance`, despesa `"Combustível"` com `"escala"` na descrição, log/alerta e `AppErrorLog.Write` no `catch`).
  - Conclusão forçada via `_groundRefuel?.Complete(...)` com `notifyUi: false` em `FinalizeFlightAsync` e no início do bloco ativo de `CancelMonitoringAsync`.
- `src/FlightCareer.Tests/Fuel/GroundRefuelDetectorTests.cs`: 12 testes unitários cobrindo subida instantânea, consumo gradual, queda brusca, pico isolado, subida abaixo da tolerância, caminhão gradual, decolagem durante entrega, subida em voo, duas entregas na mesma escala, `Complete` (com e sem entrega) e valores não finitos/negativos.
- `src/FlightCareer.TestPilot.Tests/RouteMutationTests.cs`: removido o `Skip` de `Replay_GroundFuel_IsCharged` e renomeado `Replay_GroundFuel_ReportsFinding` para `Replay_GroundFuel_ChargedAsStopoverExpense` validando despesa única de `"Combustível"` contendo `"escala"` e auditoria (`saldo`, `combustivel_pago`, `combustivel_hangar` = `Ok`, sem invariantes em `Falha`).
- `docs/sistemas/combustivel.md` e `docs/CHANGELOG.md`: estado do sistema e registro da tarefa atualizados.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros; `FlightCareer.Tests` 100 %; `FlightCareer.TestPilot.Tests` 100 % (nenhum teste em `Skip` por causa da B-18).
- [x] Snapshot `missions_golden.json` mantido intacto.
- [x] `fuzz` não executado; resumo das duas suítes registrado abaixo.
- [x] Nenhuma ocorrência de `DateTime.(Now|UtcNow|Today)` nas linhas novas de `FlightMonitor.cs` e em `GroundRefuelDetector.cs` (verificado com `Select-String`).
- [x] Não testado no MSFS declarado explicitamente abaixo.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/combustivel.md` atualizados conforme spec.
- [x] Commit único `fix(combustivel): cobra combustível posto no solo durante o voo (B-18)` na branch `fix/b18-combustivel-escala` (sem push).

## Build e testes
- `dotnet build src/FlightCareer.slnx`: 0 Error(s), 12 Warning(s) (exit 0).
- `dotnet test src/FlightCareer.Tests --no-build`: Passed: 2015, Failed: 0, Skipped: 0, Total: 2015, Duration: 46 s (inclui os 12 novos testes em `GroundRefuelDetectorTests`).
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: Passed: 151, Failed: 0, Skipped: 1 (`InvariantTests.Replay_ChaosRefinish_DoesNotPayTwice`, pré-existente fora da B-18), Total: 152, Duration: 24 s. `Replay_GroundFuel_IsCharged` e `Replay_GroundFuel_ChargedAsStopoverExpense` executados e aprovados.

## Não testado
- Não testado no MSFS (abastecimento ao vivo pelo menu do sim ou caminhão numa escala com motor ligado durante o voo ativo).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida pendente.
