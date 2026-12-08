# H-4c — Mutações de solo no piloto de teste (táxi, freio, curva, derrapagem)

**Branch:** feat/h-4c-mutacoes-solo · **Data:** 2026-12-08

## Plano (antes de codar)
- Criar `Scenarios/Mutations/GroundSegments.cs` para detectar trechos `Taxi` (`IsOnGround`, `GS <= 30 kt`, excluindo os 45 s antes de cada decolagem e posições inválidas da tela de carregamento) e `Rollouts` (toque de pouso completo com >= 30 s no solo até `GS < 5 kt`).
- Estender `MutationSpec.cs` (`MutationKind` + parse/validação de `taxispeed`, `steer`, `brakes`, `skid` sem `@n`) e `TimelineMutator.cs` (aplicação determinística em `tel`, `fast` e `SensorFrame`, ordenação `taxispeed` -> `steer` -> `brakes` -> `skid`, avisos no `ScenarioLog`).
- Cobrir com `GroundMutationTests.cs` (9 testes / 15 casos) e executar as 3 medições no voo real do C152 (`20261207-0633`).

## O que foi feito
- `src/FlightCareer.TestPilot/Scenarios/Mutations/GroundSegments.cs`: novos `GroundSegment`, `GroundSegmentSet` e `GroundSegments.Find(FlightTimeline)`. Filtra posições inválidas (`0/0` e `0/±90`), detecta decolagens (solo válido → ar por ≥ 10 s), extrai `Taxi` (`IsOnGround && GS <= 30 kt`, fora dos 45 s pré-decolagem) e `Rollouts` (pouso completo com ≥ 30 s no solo até `GS < 5 kt`).
- `src/FlightCareer.TestPilot/Scenarios/Mutations/MutationSpec.cs`: adicionados `MutationKind.TaxiSpeed`, `Steer`, `Brakes` e `Skid` com `ParseBoundedScalar` validando faixas (`taxispeed` `(0, 5]`, `steer` `(0, 3]`, `brakes` `[0, 1]`, `skid` `(0, 30]`) e rejeitando `@n`.
- `src/FlightCareer.TestPilot/Scenarios/Mutations/TimelineMutator.cs`:
  - `taxispeed`: sorteia em `[0,5; 3,0]` (2 casas) quando omitido; multiplica GS por `k` limitado a `38 kt` em `tel.GroundSpeed`, `fast.GroundSpeed` e chaves de GS presentes no `SensorFrame` (`ground-velocity`, `gps-ground-speed`, `ctx-ground-velocity`). Registra aviso único se sobrepor a `tdspeed`.
  - `steer`: sorteia em `[0,5; 2,0]` (2 casas); multiplica `gear-steer-angle-pct` por `k` limitado a `[-100, 100]`; registra `"aviso: steer sem gear-steer-angle-pct no REC"` uma vez se a chave não aparecer no táxi.
  - `brakes`: sorteia força em `[0; 1]` (2 casas) se omitida e sempre sorteia 0–3 pulsos de 2–5 s em sub-trechos de táxi com `GS > 5 kt`; grava `f * 32767` em `tel.BrakeLeftPosition/BrakeRightPosition` e em `brake-left-position`/`brake-right-position` (criando as chaves se faltarem, sem mexer em `brake-parking-position`).
  - `skid`: sorteia segundos em `[1; 8]` (1 casa); localiza janela no último `Rollout` a partir do toque enquanto `GS > 12 kt` até somar `s` segundos (avisando se faltar trecho); aplica `gear-is-skidding = 1` e eleva freios a pelo menos `0,5 * 32767`.
  - Ordem fixa no mesmo pacote (`taxispeed` -> `steer` -> `brakes` -> `skid`), avisos `"aviso: <token> sem trecho de solo"` quando aplicável, e leitura encadeada via `CurrentValues()` em `MutateFrame`.
- `src/FlightCareer.TestPilot.Tests/GroundMutationTests.cs`: todos os 9 testes especificados (15 execuções com `[Theory]`) + `[assembly: CollectionBehavior(DisableTestParallelization = true)]` para evitar corrida no arquivo de blackbox entre classes.
- Documentação atualizada: `docs/agents/COMANDOS.md`, `docs/plans/piloto-teste-automatico.md` (§ 10) e `docs/CHANGELOG.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx -v q -nologo` com 0 erros; `dotnet test src/FlightCareer.Tests` 100 % (2003/2003); `dotnet test src/FlightCareer.TestPilot.Tests` 100 % (44/44).
- [x] `missions_golden.json` inalterado (`git diff --stat -- src/FlightCareer.Tests/Fixtures/missions_golden.json` vazio).
- [x] Medição com o voo real do C152 (`%LOCALAPPDATA%\FlightCareer\sensor-logs\20261207-0633-Cessna_C152-input.jsonl.gz`) sobre cópia de `C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db` (`--seed 1 --keep-db`) concluída e detalhada abaixo.
- [x] Relatório em `docs/reviews/H-4c-relatorio.md` declarando explicitamente não testado no MSFS.
- [x] `docs/CHANGELOG.md`, `docs/plans/piloto-teste-automatico.md` § 10 e `docs/agents/COMANDOS.md` atualizados.

## Medição no voo real do C152 (`20261207-0633`, `--seed 1 --keep-db`)

Consulta usada no `flightcareer.db` preservado em cada execução (modo somente leitura):
```sql
SELECT PartId, EngineIndex, ROUND(Health, 4) AS Health, CyclesSinceReplacement, IsBroken
FROM AircraftParts
WHERE PilotAircraftId = (SELECT Id FROM PilotAircrafts WHERE Prefix = 'PR-NMS')
  AND PartId IN ('tires.main', 'tires.nose', 'brakes.pads_discs', 'gear.nosewheel_steering', 'gear.trunnions_side_stays')
ORDER BY PartId;
```

Estado inicial no banco de origem (`PR-NMS` antes do voo):
- `brakes.pads_discs`: `93.6` (`Cycles=10`) · `gear.nosewheel_steering`: `99.72` (`56`) · `gear.trunnions_side_stays`: `97.366` (`156`) · `tires.main`: `86.0` (`6`) · `tires.nose`: `89.5` (`10`)

### (a) Sem mutação
- `Auditoria      : 20 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)`
- Saúde final (`PR-NMS`):
  - `brakes.pads_discs`: `89.8833` (ciclos 14, `IsBroken=0`)
  - `gear.nosewheel_steering`: `99.5333` (ciclos 60, `IsBroken=0`)
  - `gear.trunnions_side_stays`: `94.86` (ciclos 160, `IsBroken=0`)
  - `tires.main`: `75.1167` (ciclos 10, `IsBroken=0`)
  - `tires.nose`: `81.3333` (ciclos 14, `IsBroken=0`)
- Blackbox / `execucao.log`: nenhuma ocorrência de `taxi_high_speed_turn`, `brake_high_energy_antiskid` (`HIGH_ENERGY_BRAKING_INSPECTION`) ou `ground_tire_skid` (apenas inspeções de pouso cruzado/duro `CROSSWIND_LANDING_LOAD_INSPECTION` e `HARD_LANDING_INSPECTION`).

### (b) `--mutate "taxispeed=2.5;steer=1.8"`
- `Auditoria      : 20 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)`
- Saúde final (`PR-NMS`):
  - `brakes.pads_discs`: `88.8333` (−1,0500 pp vs. base)
  - `gear.nosewheel_steering`: `96.9833` (−2,5500 pp vs. base)
  - `gear.trunnions_side_stays`: `92.96` (−1,9000 pp vs. base)
  - `tires.main`: `74.3667` (−0,7500 pp vs. base)
  - `tires.nose`: `77.0333` (−4,3000 pp vs. base)
- `execucao.log`:
  - `[CENÁRIO] mutate: taxispeed=2.5`
  - `[CENÁRIO] mutate: steer=1.8`
- Blackbox:
  - `L10: # [EVENTO 17.0s] INSPECAO_PECA: NOSEWHEEL_STEERING_INSPECTION - gear.nosewheel_steering -`
  - `L37: # [EVENTO 86.0s] INSPECAO_PECA: NOSEWHEEL_STEERING_INSPECTION - gear.nosewheel_steering -`
  - `L426: # [EVENTO 1036.0s] INSPECAO_PECA: HIGH_ENERGY_BRAKING_INSPECTION - brakes.pads_discs - Inspeção de freios, rodas e pneus após frenagem de alta energia`
- Observação: `taxispeed=2.5` também elevou a velocidade nos trechos de táxi/fim de rolagem (`GS <= 30 kt`), levando `brake_high_energy_antiskid` acima de `100%` (faixa Alerta, em vez da faixa Cautela `>= 60%` do voo base).

### (c) `--mutate "brakes=1;skid=6"`
- `Auditoria      : 20 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)`
- Saúde final (`PR-NMS`):
  - `brakes.pads_discs`: `88.8333` (−1,0500 pp vs. base)
  - `gear.nosewheel_steering`: `99.5333` (igual à base)
  - `gear.trunnions_side_stays`: `94.86` (igual à base)
  - `tires.main`: `73.5667` (−1,5500 pp vs. base: −0,75 pp de `brake_high_energy_antiskid` + −0,80 pp de `ground_tire_skid` faixa 3 s)
  - `tires.nose`: `80.8333` (−0,5000 pp vs. base: `ground_tire_skid` faixa 3 s)
- `execucao.log`:
  - `[CENÁRIO] mutate: brakes=1 (rolagem 1, pulsos 0)`
  - `[CENÁRIO] mutate: skid=6s`
- Blackbox:
  - `L424: # [EVENTO 1036.0s] INSPECAO_PECA: HIGH_ENERGY_BRAKING_INSPECTION - brakes.pads_discs - Inspeção de freios, rodas e pneus após frenagem de alta energia`
- Investigação sobre `ground_tire_skid` no blackbox: a regra `ground_tire_skid` (`kind: "Event"`) **disparou**, aplicando o dano exato da faixa **"Moderada (3 s de derrapagem)"** (`-0.80%` em `tires.main` e `-0.50%` em `tires.nose`). Ela não apareceu no blackbox porque: (1) a faixa de 3 s em `wear_rules.json` tem `"inspection": null` (regras `Event` só emitem `INSPECAO_PECA` quando há `inspection`), e (2) não atingiu a faixa **"Severa (6 s de derrapagem)"** (`TIRE_FLAT_SPOT_INSPECTION`) porque `ResolveSkidSegments` somou `dt` entre `SensorFrame` (~0,406 s, incluindo a transição inicial do toque), encerrando `SkidSegment` antes do 6º tick de 1 Hz de `tel` que alimenta `PartFlightTracker` no `FlightMonitor` (5 ticks `tel` de `09:50:45.6Z` a `09:50:50.6Z`, totalizando < 6,0 s no `PartEventDeriver`).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros.
- `dotnet test src/FlightCareer.Tests --no-build`: 2003 aprovados, 0 falhas, 0 ignorados.
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 44 aprovados, 0 falhas, 0 ignorados (novos: 15 casos em `GroundMutationTests`).

## Não testado
- **Não testado no MSFS ao vivo** (execução apenas em `FlightCareer.TestPilot` com relógio virtual sobre log gravado e voo curto sintético).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante.
- Decisão: adicionado `[assembly: CollectionBehavior(DisableTestParallelization = true)]` em `GroundMutationTests.cs` (sem alterar `MutationTests.cs` nem `ChaosTests.cs`). Ao introduzir a terceira classe de teste, `MutationTests` e `ChaosTests` passaram a colidir em paralelo no mesmo arquivo de blackbox (`flight_20261206_090050_TSTA_TSTB_PT-TST.csv`) em `AppDomain.CurrentDomain.BaseDirectory/logs/flights/`, causando `IOException`.
- Observação sobre `skid=6`: como `FlightMonitor` processa `PartFlightTracker` no ritmo de `tel` (1 Hz no log real) enquanto `ResolveSkidSegments` soma `dt` dos `SensorFrame` (~2,5 Hz), `skid=6` acumulou entre 5 e 6 s no `PartEventDeriver` (faixa 3 s). Fica registrado caso o revisor queira avaliar ajuste futuro na margem de `ResolveSkidSegments` (sem alterar nada fora da spec atual).
