# Spec PESO-SIM — Payload pelas estações do simulador e combustível total com EX1

> Branch `fix/peso-sim`, saindo da base `feat/component-health-system`. Uma tarefa, um commit.
> **Arquivos quentes:** `SimConnectService.cs` e `FlightMonitor.cs` (leia cada um **inteiro** antes de editar), `BriefingViewModel.cs`. Mexa só no que esta spec diz. **`SimTelemetry.cs` não muda** (os campos novos vão numa definição separada).

## 1. Objetivo
Acabar com a diferença falsa de payload e combustível no briefing: ler o payload direto das estações de carga do simulador e o combustível total (com o não utilizável) pela SimVar `EX1`, que tem o mesmo significado nos tanques legados e modernos.

## 2. Fatos já levantados (não redescobrir)
- **Caso do usuário (2026-11-30, DHC-6-300 Twin Otter Skis, MSFS 2024):** no EFB do simulador, assentos 510 lbs (3 × 170, piloto incluído) + carga 38 = 548 lbs, combustível 152 gal (76 + 76), massa total 9.225 lbs. O briefing mostra "sim 531 (−17 lbs)" no payload (amarelo, bloqueia) e "sim 154,9 gal" no combustível. A diferença de ~2,3–2,5 gal (~17 lbs de Jet-A) é o combustível não utilizável contado a mais.
- **Medido no simulador (sonda de SimVars, 2026-11-30 07:56, Twin Otter Skis no solo, carga do EFB aplicada com "Carregar a aeronave"):** `TOTAL WEIGHT` 9.680,98; `EMPTY WEIGHT` 7.765; `FUEL TOTAL QUANTITY` 228,00 gal = `FUEL TOTAL QUANTITY EX1` 228,00; `FUEL TOTAL QUANTITY WEIGHT` 1.367,98 lbs = `… WEIGHT EX1`; `UNUSABLE FUEL TOTAL QUANTITY` 2,9; `FUEL WEIGHT PER GALLON` 6; `NEW FUEL SYSTEM` 1; `PAYLOAD STATION COUNT` 11; `PAYLOAD STATION WEIGHT:1..3` 170 cada, `:10` 20, `:11` 18 (soma 548), `:0` e `:12..15` 0 (aceitos, sem erro). Conta: 9.680,98 − 7.765 − 1.367,98 = **548,0** (exato). O app desconta ainda 2,9 × 6 = 17,4 lbs → 531 (−17). Ou seja: **mesmo com `NEW FUEL SYSTEM` = 1, `FUEL TOTAL QUANTITY` já inclui o não utilizável** (igual ao EX1); somar `UNUSABLE` é sempre contagem dupla neste avião.
- **Causa:** o app soma sempre `FUEL TOTAL QUANTITY + UNUSABLE FUEL TOTAL QUANTITY`. Segundo o SDK, `FUEL TOTAL QUANTITY` **inclui** o não utilizável nos tanques legados e **não inclui** no sistema modular; por isso o SDK do MSFS 2024 criou `FUEL TOTAL QUANTITY EX1` (Gallons) e `FUEL TOTAL QUANTITY WEIGHT EX1` (Pounds), que **sempre incluem o não utilizável**, em qualquer sistema. O payload do briefing é `TOTAL WEIGHT − EMPTY WEIGHT − combustível (+ não utilizável)` e herda o erro.
- **Estações de carga:** `PAYLOAD STATION WEIGHT:n` (Pounds, índice começa em 1, até 15 estações; `max_number_of_stations` no `flight_model.cfg`). São os assentos e porões que o EFB do MSFS 2024 preenche. Há relatos de `PAYLOAD STATION COUNT` dar `UNRECOGNIZED_ID`: **não use** `PAYLOAD STATION COUNT`.
- **Armadilha (`AGENTS.md` › 6):** nome de SimVar não reconhecido encurta o pacote e desloca o struct. Por isso os campos novos ficam numa **definição própria**, e não no `SimTelemetry`.
- Padrão a seguir: `Domain/Fuel/SimFuelState.cs` + `DEFINITIONS.FuelStateRead` / `DATA_REQUESTS.RequestFuelState` em `SimConnectService.cs` (~linhas 17-28, 449-455, 557, 601) e o evento `OnFuelStateReceived` / `CurrentFuelState` (~142-148).
- Onde o combustível total é montado hoje (todos `FuelTotalGallons + UnusableFuelGallons`):
  - `BriefingViewModel.cs:276-279` (telemetria: `UnusableFuelWeightLbs`, `FuelQuantity`, `FuelWeightLbs`), `:846` (`fuelWeightPerGal`), `:860` (payload em voo), `:921-922` (payload do despacho).
  - `FlightMonitor.cs:533`, `:680` (caminhão de combustível), `:697` (`simOnBoard` na partida), `:964`, `:1268`, `:1768` (gravação no Hangar), `:1843` (`_initialFuel`), `:1934` (`finalFuel`).
- O Hangar guarda o combustível **total, com o não utilizável** (decisão de 2026-11-21, `docs/sistemas/combustivel.md`). Isso não muda: o `EX1` é exatamente essa grandeza.
- Sistema: `docs/sistemas/combustivel.md` e `docs/sistemas/simconnect.md` (o executor lê).

## 3. Arquivos
- Mexer:
  - `Domain/Fuel/SimWeightState.cs` (novo, struct da definição nova).
  - `Domain/Fuel/SimLoadMath.cs` (novo, lógica pura) + `Tests/Fuel/SimLoadMathTests.cs` (novo).
  - `UI/Services/SimConnectService.cs` (definição, registro, pedido, recepção e `CurrentWeightState`).
  - `Application/Interfaces/ISimConnectService.cs` (se o `CurrentFuelState` estiver lá, ponha o `CurrentWeightState` ao lado) e os dublês de teste que implementam a interface.
  - `UI/ViewModels/BriefingViewModel.cs` (só os pontos da § 2).
  - `UI/Services/FlightMonitor.cs` (só as linhas da § 2).
  - `UI/ViewModels/DebugViewModel.cs` (se ele simula telemetria, preencha os campos novos coerentes).
- **Fora do escopo:** `SimTelemetry.cs` e a ordem do `AddToDef` principal (não remova `UNUSABLE FUEL TOTAL QUANTITY` nem `FUEL TOTAL QUANTITY`); tolerâncias (combustível `max(1 gal, 2 %)`, payload `max(15 lbs, 2 %)`); `PreFlightGate`; `FuelTank.ToSimWriteValue` / `SetFuelTanks`; escrita de payload ou combustível no simulador; preço e compra de combustível; o abastecimento no Hangar.

## 4. Contrato
1. `SimWeightState` (`[StructLayout(Sequential, Pack = 1)]`, todos `double`), **nesta ordem**, com o mesmo `AddToDataDefinition` na mesma ordem numa `DEFINITIONS.WeightStateRead` nova (pedido `RequestWeightState`, mesmo período do `RequestFuelState`):
   - `PayloadStation1` … `PayloadStation15` ← `PAYLOAD STATION WEIGHT:1..15`, "Pounds".
   - `FuelTotalGallonsEx1` ← `FUEL TOTAL QUANTITY EX1`, "Gallons".
   - `FuelTotalWeightEx1` ← `FUEL TOTAL QUANTITY WEIGHT EX1`, "Pounds".
   - Coloque os enums novos **no fim** de `DEFINITIONS` e `DATA_REQUESTS` (não renumere os outros).
   - `SimConnectService` expõe `SimWeightState CurrentWeightState` e `bool HasWeightState` (true depois do 1º pacote da conexão atual; volta a false ao desconectar).
2. `SimLoadMath` (estático, Domain):
   - `double TotalFuelGallons(double ex1, double total, double unusable)`: `ex1 > 0` → `ex1`; senão `total + unusable` (comportamento de hoje, para quando a SimVar não existir ou vier 0 com tanques vazios — com tanque vazio os dois dão ~o mesmo).
   - `double TotalFuelLbs(double ex1Lbs, double totalLbs, double unusableGal, double lbsPerGal)`: `ex1Lbs > 0` → `ex1Lbs`; senão `totalLbs + unusableGal × lbsPerGal`.
   - `double StationsPayloadLbs(IReadOnlyList<double> stations)`: soma das estações `> 0` (ignora negativos e NaN).
   - `double PayloadLbs(double stationsSum, bool hasStations, double totalWeight, double emptyWeight, double fuelLbs)`: com `hasStations && stationsSum > 0` → `stationsSum`; senão `max(0, totalWeight − emptyWeight − fuelLbs)`.
3. `BriefingViewModel`:
   - Telemetria (`:276-279`): `FuelQuantity = round(TotalFuelGallons(ex1, data.FuelTotalGallons, data.UnusableFuelGallons), 1)`; `FuelWeightLbs = round(TotalFuelLbs(...), 1)`; `UnusableFuelWeightLbs` continua (outros usos), sem mudar a conta.
   - Payload do despacho (`:921-922`) e em voo (`:860`): `PayloadLbs(StationsPayloadLbs(...), HasWeightState, TotalWeight, EmptyWeight, FuelWeightLbs)`.
   - Não mude o texto do item da checagem nem as tolerâncias.
4. `FlightMonitor`: troque cada `FuelTotalGallons + UnusableFuelGallons` da § 2 por `SimLoadMath.TotalFuelGallons(weight.FuelTotalGallonsEx1, data.FuelTotalGallons, data.UnusableFuelGallons)` com `weight = _simConnect.CurrentWeightState` (e `ex1 = 0` quando `!HasWeightState`). Nada mais muda nesse arquivo. Liste no relatório cada linha trocada.
5. Debug sem simulador (`DebugViewModel`): `HasWeightState` false ou estações coerentes com o payload simulado; o modo Debug tem de continuar passando na checagem como hoje.

## 5. Testes (nome → cenário → resultado)
- `SimLoadMathTests`:
  - `TotalFuelGallons_ComEx1_UsaEx1`: (152,6; 152,6; 2,3) → 152,6 (legado: não soma de novo).
  - `TotalFuelGallons_SemEx1_SomaNaoUtilizavel`: (0; 150,3; 2,3) → 152,6.
  - `TotalFuelLbs_ComEx1_UsaEx1` e `TotalFuelLbs_SemEx1_Soma`.
  - `StationsPayloadLbs_SomaIgnoraNegativoENaN`: [170, 170, 170, 0, 20, 18, −5, NaN] → 548.
  - `PayloadLbs_ComEstacoes_UsaEstacoes`: (548, true, 9225, 7659, 1018) → 548.
  - `PayloadLbs_SemEstacoes_UsaPesoTotal`: (0, false, 9225, 7659, 1018) → 548.
  - `PayloadLbs_EstacoesZeradas_UsaPesoTotal`: (0, true, …) → conta pelo peso total.
  - `PayloadLbs_NuncaNegativo`.

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 %, com os testes da § 5.
2. `missions_golden.json` **igual**.
3. `git diff` de `SimTelemetry.cs` vazio; em `FlightMonitor.cs`, só as linhas da § 2 (+ leitura do `CurrentWeightState`); em `SimConnectService.cs`, só acréscimos (enum, definição, pedido, recepção, propriedade).
4. O relatório diz o que **não foi testado no MSFS** (tudo o que lê as SimVars novas) e pede ao usuário o teste: Twin Otter no pátio, payload e combustível pelo EFB, briefing com "Payload e PAX" verde e combustível igual ao EFB; e o mesmo num avião de tanque moderno (C152 ou C172) para conferir que nada piorou.
5. `docs/CHANGELOG.md` (`## AAAA-MM-DD - Payload pelas estações e combustível EX1 (PESO-SIM) (Gemini)`); `docs/sistemas/combustivel.md` (o total vem do `FUEL TOTAL QUANTITY EX1`, com o caminho antigo de reserva) e `docs/sistemas/simconnect.md` (definição `WeightStateRead`; não usar `PAYLOAD STATION COUNT`). No `AGENTS.md` › 6, troque a linha "Combustível: a escrita…" acrescentando "; o total lido vem de `FUEL TOTAL QUANTITY EX1`" (só isso).
6. Um commit: `fix(simconnect): payload pelas estações e combustível total EX1 (PESO-SIM)`. `git add` só dos arquivos da tarefa.
