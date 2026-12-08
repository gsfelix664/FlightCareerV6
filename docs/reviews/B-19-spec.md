# Spec B-19 — Regra única de combustível: só entra pelo Hangar, com o monitoramento desligado

> Arquivo quente: `FlightMonitor.cs`. Mexa **só** nos pontos da § 3; nada de refatorar vizinhos. O revisor lê o diff linha a linha.
> Esta tarefa **substitui a cobrança do B-18** (merge `61424c7`): o combustível posto com o voo ativo deixa de ser cobrado e passa a **ficar fora do Hangar** e a **invalidar o voo**.

## 1. Objetivo
Combustível que sobe no simulador com o monitoramento ligado nunca entra no Hangar: antes de ativar o voo, cancela o monitoramento; no solo com o voo ativo, invalida e cancela; em voo, invalida e segue monitorando até o pouso. Em todos os casos o Hangar grava o combustível a bordo **menos** o que não foi pago.

## 2. Fatos já levantados (não redescobrir)
- Decisão do usuário (2026-12-08, substitui a do B-18): "sempre abastecer pelo Hangar e depois ajustar no simulador, com o monitoramento desligado". O caminhão fora do voo (`ProcessFuelTruckDelivery`, `_fuelTruck`, `REQUEST_FUEL_KEY`) **continua como está**.
- `UI/Services/FlightMonitor.cs` (linhas da base atual):
  - l. 58: campo `_groundRefuel` (tipo `GroundRefuelDetector`, B-18). l. 1005: criado em `StartMonitoring` com `fuelTolerance` (l. ~791).
  - l. 638–693: `ChargeStopoverFuel` e l. 695–707: `FindNearestAirport` (B-18): **apagar os dois** (ficam sem uso).
  - l. 1124–1127: `CancelMonitoringAsync` conclui a entrega e chama `ChargeStopoverFuel`. l. 1140: grava `dbAircraft.FuelAmount = Math.Round(TotalFuelGallons(lastData.Value), 1);`.
  - l. 1475–1483: antes de ativar o voo, combustível a mais chama `InvalidateFlight(...)` e o voo segue invalidado (o piloto voa à toa e o extra entra de graça no Hangar no fim).
  - l. 1620–1627: `_fuelIntegrity` invalida em `UnlimitedFuelActive`/`InFlightRefueling` (manter).
  - l. 1630–1635: bloco do B-18 que alimenta `_groundRefuel` e cobra.
  - l. 1823: padrão de cancelamento automático dentro de `OnSimDataReceived`: `_ = CancelMonitoringAsync(data);`.
  - l. 2102 (`UpdateHangarStateAsync`, a cada 60 s): `dbAircraft.FuelAmount = Math.Round(TotalFuelGallons(data), 1);`.
  - l. 2187–2190: `FinalizeFlightAsync` conclui a entrega e cobra. l. 2247: `double finalFuel = Math.Round(TotalFuelGallons(data), 1);` (vai para `ProcessFlightFinishAsync`, que grava `aircraft.FuelAmount = finalFuel`). **Não mexa** em `finalFuelGal: data.FuelTotalGallons` (l. 2410).
  - `InvalidateFlight(string reason)` (l. ~2446) é idempotente e já emite o alerta "VOO INVALIDADO".
  - `StartMonitoring` já exige avião no solo ("FORA DO SOLO"): não dá para reiniciar no ar. Não mexer.
  - `_initialFuel` volta a não ser alterado: com o Hangar = a bordo − não pago, o "inicial − final" do `FlightService` mede o consumo sozinho.
- `Domain/Fuel/GroundRefuelDetector.cs` (B-18) e `Tests/Fuel/GroundRefuelDetectorTests.cs`: lógica certa, mas presa ao solo. Vai ser **renomeada e generalizada** (§ 4.1) para servir ao solo e ao ar.
- Piloto de teste: `TestPilot/Engine/ReplayRunner.cs` (l. ~263 `OnMonitoringCancelled` → `result.Cancelled`; `FinalOnboardFuelGallons` calculado perto do fim de `RunAsync`), `TestPilot/Engine/ReplayModels.cs` (l. 73 `FinalOnboardFuelGallons`), `TestPilot/Audit/FlightAuditor.cs` (`CheckCombustivelHangar` l. ~772, `CheckCombustivelPago` l. ~790), `TestPilot/Audit/ReportWriter.cs` (l. 174 linha do combustível final). Com cenário (mutação), falha de checagem `Esperado` vira `Aviso`; `Invariante` não.
- `RouteMutationTests.cs`: `BuildTglAndFinalTimeline(out DateTime stopUtc, out _)` já existe (usado na l. ~330 com `stopgo=4@1;groundfuel=8`). `groundfuel=10` sem `stopgo` abastece numa rampa depois do pouso até o corte do motor; o voo fecha 5 s depois do corte, antes da janela de 10 s, então a entrega é concluída no `FinalizeFlightAsync`.
- Regras: `IClock` (`_clock.UtcNow`/`_clock.Now`), nunca `DateTime.Now/UtcNow/Today` em código novo; sem `catch {}` silencioso.
- Sistema: `docs/sistemas/combustivel.md`.

## 3. Arquivos
- **Renomear** `src/FlightCareer.Domain/Fuel/GroundRefuelDetector.cs` → `FuelRiseDetector.cs` (classe `FuelRiseDetector`, § 4.1) e `src/FlightCareer.Tests/Fuel/GroundRefuelDetectorTests.cs` → `FuelRiseDetectorTests.cs` (classe `FuelRiseDetectorTests`). Use `git mv`.
- **Mexer** `src/FlightCareer.UI/Services/FlightMonitor.cs` (§ 4.2), só nos pontos listados.
- **Mexer** `TestPilot/Engine/ReplayModels.cs`, `TestPilot/Engine/ReplayRunner.cs`, `TestPilot/Audit/FlightAuditor.cs` (só `CheckCombustivelHangar`), `TestPilot/Audit/ReportWriter.cs` (§ 4.3).
- **Mexer** `src/FlightCareer.TestPilot.Tests/RouteMutationTests.cs` (§ 5.2).
- **Docs:** `docs/CHANGELOG.md` (entrada no fim) e `docs/sistemas/combustivel.md`: **só** a seção "Regras e integridade" (troque o bullet do B-18 pelo da regra nova e ajuste o bullet "Integridade" se precisar). Não mexa na seção "Decisões" (o revisor escreve).
- **Fora do escopo:** `ProcessFuelTruckDelivery`/`_fuelTruck`, `FuelIntegrityMonitor`, `FuelTruckDelivery`, `FlightService`, `MainViewModel`, `BriefingViewModel`, `SimConnectService`, `SimTelemetry`, caminho de perda total/crash, `FuzzTests.cs`, `docs/BACKLOG.md`, `docs/agents/HANDOFF.md`, planos.

## 4. Contrato

### 4.1 `FlightCareer.Domain.Fuel.FuelRiseDetector` (era `GroundRefuelDetector`)
- Mesma lógica e mesmas regras 1–7 do B-18, com o parâmetro `bool onGround` renomeado para `bool inSegment`: `Update(double simGallons, bool inSegment, DateTime now)`. `inSegment == false` faz o que `!onGround` fazia (conclui a entrega em andamento e limpa a base).
- XML doc em português: "detecta combustível colocado no simulador dentro de um segmento contínuo (no solo ou no ar). Base = menor nível do segmento seguindo só o consumo gradual; cobra o valor atual − base depois de 10 s estável, ao sair do segmento ou em `Complete`".
- `Complete`, `Reset`, `Tolerance`, `HasBaseline`, `BaseGallons`, `InProgress`, `StabilityWindowSeconds`: sem mudança.

### 4.2 `FlightMonitor`
a) Campos (no lugar do `_groundRefuel`):
```csharp
private FuelRiseDetector? _groundFuelRise;   // segmento no solo com o voo ativo
private FuelRiseDetector? _airFuelRise;      // segmento no ar
private double _unpaidFuelGallons;           // posto no sim com o monitoramento ligado: nunca entra no Hangar
/// <summary>Galões colocados no simulador com o monitoramento ligado (fora do Hangar). Lido pelo piloto de teste.</summary>
public double UnpaidFuelGallons => _unpaidFuelGallons;
```
b) `StartMonitoring` (l. 1005): criar os dois detectores com `fuelTolerance` e zerar `_unpaidFuelGallons = 0.0;`.
c) Apagar `ChargeStopoverFuel` e `FindNearestAirport`.
d) Novos helpers (perto de `TotalFuelGallons`):
```csharp
/// <summary>Combustível que o Hangar pode registrar: a bordo menos o que foi posto sem pagar (nunca negativo).</summary>
private double HangarFuelGallons(SimTelemetry data) =>
    Math.Max(0.0, Math.Round(TotalFuelGallons(data) - _unpaidFuelGallons, 1));

private void RegisterUnpaidFuel(double gallons, string where)
```
`RegisterUnpaidFuel`: se `gallons <= 0` retorna; `_unpaidFuelGallons += Math.Round(gallons, 2)`; `_telemetryLogger.LogEvent("COMBUSTIVEL_NAO_PAGO", $"{gallons:F1} gal colocados {where} com o monitoramento ligado (total {_unpaidFuelGallons:F1} gal fora do Hangar)")`; `OnAlert?.Invoke("COMBUSTÍVEL NÃO PAGO", $"{gallons:F1} gal colocados {where} não entram no Hangar. Abasteça pelo Hangar e ajuste o simulador com o monitoramento desligado.", true)`.
e) **Antes de ativar** (l. 1475–1483): troque o `InvalidateFlight(...)` por:
```csharp
OnAlert?.Invoke("COMBUSTÍVEL ALTERADO",
    $"Combustível colocado no simulador depois de iniciar o monitoramento ({onBoard:F1} gal a bordo, {_aircraft.FuelAmount:F1} gal pagos). Monitoramento cancelado: acerte o combustível no Hangar e inicie o voo de novo.", true);
_telemetryLogger.LogEvent("INTEGRIDADE", $"Monitoramento cancelado: combustível alterado antes de ativar o voo ({onBoard:F1} gal a bordo, {_aircraft.FuelAmount:F1} gal pagos)");
_ = CancelMonitoringAsync(data);
return;
```
   O `if` continua igual (`_aircraft != null && !_flightInvalidated`, mesma tolerância). O Hangar não muda (o cancelamento antes de ativar não grava combustível).
f) **Voo ativo** (troca o bloco l. 1630–1635):
```csharp
// Combustível só entra pelo Hangar com o monitoramento desligado (decisão do usuário 2026-12-08)
var fuelNow = _clock.UtcNow;
double? groundRise = _groundFuelRise?.Update(data.FuelTotalGallons, inSegment: data.IsOnGround, fuelNow);
double? airRise = _airFuelRise?.Update(data.FuelTotalGallons, inSegment: !data.IsOnGround, fuelNow);
if (airRise is double airGallons)
{
    RegisterUnpaidFuel(airGallons, "em voo");
    InvalidateFlight($"combustível colocado em voo ({airGallons:F1} gal não pagos)");
}
if (groundRise is double groundGallons)
{
    RegisterUnpaidFuel(groundGallons, "no solo");
    InvalidateFlight($"combustível colocado no solo com o voo ativo ({groundGallons:F1} gal não pagos)");
    if (data.IsOnGround)
    {
        // Ainda no solo: volta para "Iniciar voo"; o piloto acerta o combustível no Hangar e recomeça
        _ = CancelMonitoringAsync(data);
        return;
    }
    // Entrega concluída na decolagem: já no ar, segue monitorando até o pouso (invalidado)
}
```
g) `CancelMonitoringAsync` (l. 1124–1127): troque a cobrança por `if (_groundFuelRise?.Complete(lastData.Value.FuelTotalGallons) is double cancelGallons) RegisterUnpaidFuel(cancelGallons, "no solo");` e, se `_airFuelRise?.Complete(...)` também devolver, `RegisterUnpaidFuel(x, "em voo")`. Na l. 1140: `dbAircraft.FuelAmount = HangarFuelGallons(lastData.Value);`.
h) `FinalizeFlightAsync` (l. 2187–2190): troque a cobrança por: para cada detector (`_groundFuelRise` → "no solo", `_airFuelRise` → "em voo"), se `Complete(data.FuelTotalGallons)` devolver galões: `RegisterUnpaidFuel(...)` e `InvalidateFlight($"combustível colocado {where} com o voo ativo ({gal:F1} gal não pagos)")`. Na l. 2247: `double finalFuel = HangarFuelGallons(data);`.
i) `UpdateHangarStateAsync` (l. 2102): `dbAircraft.FuelAmount = HangarFuelGallons(data);`.
j) Nada mais muda: `_initialFuel` não é somado em lugar nenhum; `OnFuelTruckCharged` só no caminhão.

### 4.3 Piloto de teste
- `ReplayModels.ReplayResult`: `public double UnpaidFuelGallons { get; set; }`.
- `ReplayRunner`: junto de `result.FinalOnboardFuelGallons = ...`, `result.UnpaidFuelGallons = pipeline.Monitor.UnpaidFuelGallons;`.
- `FlightAuditor.CheckCombustivelHangar`: esperado = `Math.Max(0, r.FinalOnboardFuelGallons − r.UnpaidFuelGallons)`; tolerância `Math.Max(1.0, esperado * 0.02)`; texto esperado com o desconto quando `UnpaidFuelGallons > 0` (ex.: `"5,8 gal (a bordo 13,8 − não pago 8,0) (±1,0)"`). `CheckCombustivelPago` **não muda**.
- `ReportWriter` (perto da l. 174): quando `UnpaidFuelGallons > 0`, linha `- **Combustível não pago (fora do Hangar):** X gal`.

## 5. Testes

### 5.1 `FlightCareer.Tests/Fuel/FuelRiseDetectorTests.cs`
- Os 12 testes do B-18 continuam (só o nome da classe e do parâmetro mudam; mesmos valores).
- Novo `Update_SegmentoNoAr_ConsumoDeCruzeiroEAbastecimento`: tolerância 0,5; `inSegment = true`; 30,0 → 29,8 → 29,6 → 29,4 (1 s cada) → 39,4 → 39,4 por 10 s → devolve 10,0 (±0,01).
- Novo `Update_SaiDoSegmentoDuranteEntrega_ConcluiNaSaida`: 20,0 → 25,0 (`inSegment` true) → `inSegment` false com 24,9 antes de 10 s → 4,9; `HasBaseline` falso.

### 5.2 `FlightCareer.TestPilot.Tests/RouteMutationTests.cs`
Apague `Replay_GroundFuel_IsCharged` e `Replay_GroundFuel_ChargedAsStopoverExpense` e crie:
- `Replay_GroundFuel_AfterLanding_InvalidatesAndStaysOutOfHangar` (`ShortFlightScenario`, `groundfuel=10`, semente 1): `result.Finished` e **não** `Cancelled`; `UnpaidFuelGallons` entre 9,0 e 10,05; `After.FuelAmount ≤ Before.FuelAmount + 1,0`; nenhuma despesa nova com `Category == "Combustível"`; algum alerta contém "VOO INVALIDADO" e algum contém "COMBUSTÍVEL NÃO PAGO"; checagens `saldo`, `combustivel_pago` e `combustivel_hangar` = `Ok`; nenhuma `Invariante` em `Falha`.
- `Replay_StopGoGroundFuel_CancelsMonitoringAtStop` (`BuildTglAndFinalTimeline(out _, out _)`, `stopgo=4@1;groundfuel=8`, semente 2): `result.Cancelled` e **não** `Finished`; `UnpaidFuelGallons` entre 7,0 e 8,05; `After.FuelAmount ≤ Before.FuelAmount + 1,0`; nenhuma despesa "Combustível"; algum alerta contém "VOO INVALIDADO"; `saldo`, `combustivel_pago`, `combustivel_hangar` = `Ok`; nenhuma `Invariante` em `Falha`.
- Se o desfecho de um destes dois for outro (ex.: o primeiro cancelar em vez de finalizar), **não** afrouxe as asserções: pare com BLOQUEADO e cole no relatório a linha do tempo (corte do motor, último aumento, fechamento).

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 %; `dotnet test src/FlightCareer.TestPilot.Tests` 100 % (só o Skip pré-existente do B-13).
2. `grep -rn "GroundRefuelDetector\|ChargeStopoverFuel\|FindNearestAirport" src` sem resultados.
3. Snapshot `missions_golden.json`: **deve ficar igual**.
4. Não rodar `fuzz` nem replays de gravações reais (o revisor roda).
5. Nenhum `DateTime.(Now|UtcNow|Today)` nas linhas novas.
6. Relatório declara: **não testado no MSFS** (menu do sim antes de ativar, numa escala com motor ligado e em voo).
7. `docs/CHANGELOG.md`: `## 2026-12-08 - Regra única de combustível: só pelo Hangar (B-19) (Gemini)`; `docs/sistemas/combustivel.md` (só "Regras e integridade").
8. Um commit: `fix(combustivel): combustível posto com o monitoramento ligado fica fora do Hangar (B-19)`.
