# Spec ESCALAS-PROG — progresso de escalas e pontos de reporte entre voos

> Branch `fix/escalas-progresso`, saindo da base `feat/component-health-system`. Um commit: `fix(missions): progresso de escalas e pontos de reporte guardado entre voos (ESCALAS-PROG)`.
> **Arquivos quentes:** `FlightMonitor.cs` e `AppDbContext.cs`. Leia cada um inteiro antes de editar e mexa só no que esta spec diz.

## 1. Objetivo e decisão do usuário (2026-11-30)
Uma missão com escalas (`multi_stop`, `vfr_triangle`, `round_trip`) pode ser voada em partes, inclusive em dias diferentes: cada parada com motor cortado continua encerrando um voo (registrado no diário, com XP e horas), e **o voo seguinte retoma** as escalas e os pontos de reporte já cumpridos. O pagamento sai só no pouso final, como hoje.

## 2. O bug (log `flight_20261129_234824_SBSJ_SBSJ_PR-CHO.csv`, triângulo SBSJ → SBST → SDWL → SBSJ)
1. Pouso em SBST, motor cortado e freio: `FlightMonitor` (~linha 1527) encerra o voo em 5 s (`VOO_CONCLUIDO`), sem olhar escalas pendentes. **Isso fica** (é o que permite voar em partes).
2. `FlightService` (~linha 337, ramo "não cumprida"): a missão continua aceita, só `OriginICAO` vira SBST e `DistanceNM` é recalculada. O progresso (`MultiStopTracker._currentStopIndex` e `OverflyTracker.VisitedWaypoints`) só existia na memória e se perde.
3. No voo seguinte, `FlightMonitor` (~linhas 722-762) faz `Reset`/`Configure` do zero: escala esperada volta a ser SBST ("0/2") e o ponto de reporte volta a ser pedido. No pouso final em SBSJ, `MissionCompletion.Evaluate` reprovaria ("Escala … não visitada") e a missão voltaria ao mercado **sem pagamento**.

## 3. Fatos (não redescobrir)
- `Mission` (`Domain/Entities/Mission.cs`) tem `ContractData` (JSON por gerador) e `OverflyWaypoints` (string). Sem migrations: coluna nova vai também em `AppDbContext.EnsureSchemaUpdatedAsync` (~linha 124, lista de `ALTER TABLE Missions ADD COLUMN …`).
- `MultiStopTracker` (`Domain/Missions/MultiStopTracker.cs`): `CompletedStopsCount` = `_currentStopIndex`; `Configure(data, onGround)` chama `Reset`. Reabastecimento: `_minFuelSinceTakeoff` com margem `max(1 gal, 2 %)` (~linha 179), só quando `RequireNoRefuel` (triângulo usa `false`).
- `OverflyTracker` (`Domain/Missions/OverflyTracker.cs`): `ConfigureWaypoints`, `Reset`, `VisitedWaypoints` (`IReadOnlySet<string>`), `IsPointVisited`. Configurado em `FlightMonitor` ~linha 841.
- `FlightService` recebe `MissionTrackerResults trackers` (tem `VisitedWaypoints` e `MultiStop`).

## 4. O que fazer
### 4.1 Domain (novo, com testes)
1. `Domain/Missions/MissionProgress.cs`: `sealed record MissionProgress(int CompletedStops, IReadOnlyList<string> VisitedWaypoints, double? LastSegmentFuelGal)` e `static class MissionProgressCodec` com `string Serialize(MissionProgress)` e `MissionProgress? Deserialize(string?)` (JSON; texto vazio ou inválido → `null`, com `Debug.WriteLine` no inválido).
2. `MultiStopTracker.RestoreProgress(int completedStops, double? lastSegmentFuelGal)`: chamado **depois** de `Configure`. Põe `_currentStopIndex = min(completedStops, TotalStopsCount)` e `_waitingAirborne = false`. Se `RequireNoRefuel` e `lastSegmentFuelGal` tiver valor, guarda-o; na primeira leitura de combustível do voo (decolagem ou solo), se `combustível > last + max(1, 2 % de last)`, marca `_refuelViolation` com `"Reabasteceu entre escalas (entre voos)."`.
3. `OverflyTracker.RestoreVisited(IEnumerable<string> idents)`: marca como visitados só os idents que existem nos alvos configurados (ignora o resto). Chamado **depois** de `ConfigureWaypoints`.

### 4.2 Banco
- `Mission.ProgressData` (`string?`, nova propriedade) e, em `EnsureSchemaUpdatedAsync`, `"ALTER TABLE Missions ADD COLUMN ProgressData TEXT NULL;"` (idempotente como as outras).

### 4.3 `FlightService` (ramo "não cumprida", ~linha 337)
- Quando **não** volta ao mercado e o voo **não** foi invalidado: grave `mission.ProgressData` (e `dbMission.ProgressData`) com `MissionProgressCodec.Serialize(new MissionProgress(trackers.MultiStop?.CompletedStopsCount ?? 0, VisitedWaypoints da missão, combustível no fim do voo))`.
  - `VisitedWaypoints` da missão: só os idents de `trackers.VisitedWaypoints` que pertencem a esta missão (`OverflyWaypointCodec` já decodifica `mission.OverflyWaypoints`: use o mesmo parser do `FlightMonitor` ~linha 800-835 ou o que existir no Domain).
  - Combustível no fim: o `FlightService` já recebe o combustível final? Se não recebe, acrescente um parâmetro opcional `double? finalFuelGal = null` e passe-o do `FlightMonitor` (`data.FuelTotalGallons` no `FinalizeFlightAsync`).
  - **Progresso nunca diminui:** se já havia `ProgressData`, mantenha o maior `CompletedStops` e a união dos pontos visitados.
- Voo invalidado: não mexe no `ProgressData`.
- Missão que volta ao mercado: `ProgressData = null`. Missão concluída: já é removida (nada a fazer).

### 4.4 `FlightMonitor` (quente; ~linhas 755-765 e ~841)
- Depois de `_multiStopTracker.Configure(multi, …)`: se `MissionProgressCodec.Deserialize(m.ProgressData)` não for nulo, `_multiStopTracker.RestoreProgress(p.CompletedStops, p.LastSegmentFuelGal)`.
- Depois de `_overflyTracker.ConfigureWaypoints(wpList)`: para cada missão com progresso, `_overflyTracker.RestoreVisited(p.VisitedWaypoints)`.
- Não mude a regra de encerramento (~linha 1527) nem mais nada.

## 5. Testes (xUnit)
- `MissionProgressCodecTests`: `RoundTrip`, `TextoVazioOuInvalido_Null`.
- `MultiStopTrackerTests`: `RestoreProgress_ContinuaDaSegundaEscala` (triângulo de 2 escalas, restaura 1, para na 2ª → `AllStopsCompleted`); `RestoreProgress_NaoPassaDoTotal`; `RestoreProgress_ReabasteceuEntreVoos_ComRequireNoRefuel_Viola`; `RestoreProgress_ReabasteceuEntreVoos_SemRequireNoRefuel_NaoViola`.
- `OverflyTrackerTests`: `RestoreVisited_SoMarcaAlvosExistentes`.
- `MissionCompletion`: `TrianguloEmDuasPartes_CompletaNoPousoFinal` (configura, restaura 1 escala e o ponto, cumpre a 2ª e pousa no destino → `IsCompleted`).
- Replay: se houver teste de replay de missão com escala, ele continua igual.

## 6. Fora do escopo
Regra de encerramento do voo; `DistanceNM` recalculada como reta até o destino final (pendência: devia somar as escalas que faltam; anotar no relatório); UI (o cartão de objetivo e o "Escala n/total" já leem os trackers); `missions_golden.json` (deve ficar **igual**).

## 7. Critérios de aceite
1. Build 0 erros; testes 100 %, com os da § 5.
2. `missions_golden.json` igual.
3. Relatório `docs/reviews/ESCALAS-PROG-relatorio.md` com a checklist de `ORQUESTRACAO.md`; "não testado no MSFS" explícito (voo real em partes).
4. `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` (missões com escalas) atualizados.
