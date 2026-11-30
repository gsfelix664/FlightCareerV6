# PESO-SIM — Payload pelas estações do simulador e combustível total EX1

**Branch:** `fix/peso-sim` · **Commit:** (único da tarefa na branch) · **Data:** 2026-11-30

## Plano (antes de codar)
1. Criar `Domain/Fuel/SimWeightState.cs` (`PAYLOAD STATION WEIGHT:1..15`, `FUEL TOTAL QUANTITY EX1`, `FUEL TOTAL QUANTITY WEIGHT EX1`) e `Domain/Fuel/SimLoadMath.cs` (cálculo puro com fallback legado).
2. Expor `CurrentWeightState`, `HasWeightState` e `OnWeightStateReceived` em `ISimConnectService`, `SimConnectService` (definição separada `WeightStateRead` / `RequestWeightState` a 1 s, sem `PAYLOAD STATION COUNT`) e `FakeSimConnectForTurbine`.
3. Atualizar `BriefingViewModel` (telemetria EX1, payload em voo e no despacho) e os 8 pontos listados de `FlightMonitor` para usar `SimLoadMath`.
4. Criar `Tests/Fuel/SimLoadMathTests.cs` com os casos da spec e conferência de layout de `SimWeightState`.
5. Atualizar `AGENTS.md` › 6, `docs/sistemas/combustivel.md`, `docs/sistemas/simconnect.md` e `docs/CHANGELOG.md`.
6. Rodar build da solução e testes filtrados, revisar diffs, finalizar relatório e commitar em `fix/peso-sim`.

## O que foi feito
- `src/FlightCareer.Domain/Fuel/SimWeightState.cs`: novo struct sequencial (`Pack = 1`) com 17 campos `double` (`PayloadStation1`..`PayloadStation15`, `FuelTotalGallonsEx1`, `FuelTotalWeightEx1`) e helper `GetPayloadStations()`.
- `src/FlightCareer.Domain/Fuel/SimLoadMath.cs`: classe estática pura com `TotalFuelGallons`, `TotalFuelLbs`, `StationsPayloadLbs` (ignora valores `<= 0`, negativos e `NaN`) e `PayloadLbs` (usa estações quando `hasStations && stationsSum > 0`; senão `max(0, totalWeight - emptyWeight - fuelLbs)`).
- `src/FlightCareer.Application/Interfaces/ISimConnectService.cs` e `src/FlightCareer.Tests/Components/TurbineDegradationTests.cs`: adicionados `OnWeightStateReceived`, `CurrentWeightState` e `HasWeightState` na interface e no dublê `FakeSimConnectForTurbine`.
- `src/FlightCareer.UI/Services/SimConnectService.cs`: adicionados `RequestWeightState` (no fim de `DATA_REQUESTS`), `WeightStateRead` (no fim de `DEFINITIONS`), registro de `PAYLOAD STATION WEIGHT:1..15` (`Pounds`), `FUEL TOTAL QUANTITY EX1` (`Gallons`) e `FUEL TOTAL QUANTITY WEIGHT EX1` (`Pounds`) via `AddWeightDef`, pedido periódico de 1 s em `Connect()`, limpeza em `Disconnect()`, recepção em `SimConnect_OnRecvSimobjectData` e exposição de `CurrentWeightState` / `HasWeightState` (`false` quando `_debugMode` ou desconectado). `PAYLOAD STATION COUNT` não foi usado; `SimTelemetry.cs` e `AircraftData` não foram alterados.
- `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`:
  - Telemetria (`OnDataReceived`): `FuelQuantity` e `FuelWeightLbs` calculados via `SimLoadMath.TotalFuelGallons` e `SimLoadMath.TotalFuelLbs`; `UnusableFuelWeightLbs` preservado sem mudança.
  - `ValidatePreFlightConditions()`: payload em voo e payload do despacho calculados via `SimLoadMath.PayloadLbs(SimLoadMath.StationsPayloadLbs(...), HasWeightState, TotalWeight, EmptyWeight, fuelWeight)`. Textos do checklist e tolerâncias preservados.
  - `DebugViewModel.cs`: mantido sem alterações porque `SimConnectService.HasWeightState` retorna `false` em `_debugMode`, preservando o cálculo no modo Debug.
- `src/FlightCareer.UI/Services/FlightMonitor.cs`: adicionado helper privado `TotalFuelGallons(...)` (linhas 538-545) e substituídas as 8 ocorrências listadas na spec:
  - Linha 533 (antes 533): `ProcessFuelTruckDelivery(aircraftId.Value, TotalFuelGallons(_fuelTruck.MaxGallons, data.UnusableFuelGallons));`
  - Linha 689 (antes 680): `if (ProcessFuelTruckDelivery(aircraft.Id, TotalFuelGallons(_fuelTruck.MaxGallons, _simConnect.CurrentData.UnusableFuelGallons)) is double newFuel)`
  - Linha 706 (antes 697): `double simOnBoard = Math.Round(TotalFuelGallons(startData), 1);`
  - Linha 973 (antes 964): `dbAircraft.FuelAmount = Math.Round(TotalFuelGallons(lastData.Value), 1);`
  - Linha 1277 (antes 1268): `double onBoard = Math.Round(TotalFuelGallons(data), 1);`
  - Linha 1777 (antes 1768): `dbAircraft.FuelAmount = Math.Round(TotalFuelGallons(data), 1);`
  - Linha 1852 (antes 1843): `_initialFuel = TotalFuelGallons(data);`
  - Linha 1943 (antes 1934): `double finalFuel = Math.Round(TotalFuelGallons(data), 1);`
- `src/FlightCareer.Tests/Fuel/SimLoadMathTests.cs`: 10 testes unitários cobrindo `TotalFuelGallons`, `TotalFuelLbs`, `StationsPayloadLbs`, `PayloadLbs` e tamanho/campos de `SimWeightState`.
- Documentação: `AGENTS.md` › 6 (linha de Combustível), `docs/sistemas/combustivel.md`, `docs/sistemas/simconnect.md` e `docs/CHANGELOG.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100 % com os testes da § 5 — verificado (`0 Error(s)`, `1624/1624` aprovados, incluindo os 10 testes de `SimLoadMathTests`).
- [x] `missions_golden.json` igual — verificado em `git status --short` (não modificado).
- [x] `git diff` de `SimTelemetry.cs` vazio; `FlightMonitor.cs` só nas 8 linhas da § 2 (+ helper); `SimConnectService.cs` só acréscimos — verificado via `git diff`.
- [x] Relatório lista o que não foi testado no MSFS e pede o teste ao usuário (Twin Otter e C152/C172) — seção abaixo.
- [x] `docs/CHANGELOG.md`, `docs/sistemas/combustivel.md`, `docs/sistemas/simconnect.md` e `AGENTS.md` › 6 atualizados conforme spec — verificado via `git diff`.
- [ ] Um único commit na branch `fix/peso-sim` sem push — será concluído imediatamente após gravar este relatório.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)`, `85 Warning(s)` (nenhum aviso novo nos arquivos da tarefa).
- `dotnet test src/FlightCareer.Tests --no-build`: `Passed! - Failed: 0, Passed: 1624, Skipped: 0, Total: 1624` (inclui 10 novos testes em `SimLoadMathTests`, todos aprovados em run dedicado `-v n`).

## Não testado
- Toda leitura em tempo real das SimVars novas no MSFS 2024 (`PAYLOAD STATION WEIGHT:1..15`, `FUEL TOTAL QUANTITY EX1`, `FUEL TOTAL QUANTITY WEIGHT EX1` na definição `WeightStateRead`), recepção no `SimConnectService` sem `NAME_UNRECOGNIZED` e exibição ao vivo no `BriefingViewModel` e `FlightMonitor`.
- **Teste pedido ao usuário no MSFS:**
  1. Com o **DHC-6-300 Twin Otter** no pátio, aplicar payload e combustível pelo EFB do simulador ("Carregar a aeronave") e conferir no briefing: item **"Payload e PAX"** verde com valor igual ao EFB, e combustível igual ao EFB (sem os −17 lbs nem +2,3/+2,9 gal falsos).
  2. Repetir o mesmo teste num avião de tanque moderno (**C152** ou **C172**) para conferir que combustível e payload continuam batendo e nada piorou.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante.
- Decisão registrada: em `SimConnectService`, `HasWeightState` retorna `!_debugMode && _hasWeightState`, garantindo que o modo Debug (`DebugViewModel`) siga usando o cálculo de reserva sem precisar injetar estações artificiais nem alterar o `DebugViewModel`.
