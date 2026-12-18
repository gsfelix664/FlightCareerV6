# H-4d — Mutações de luzes, flap, carb heat e clima no piloto de teste

**Branch:** feat/h-4d-ambiente · **Data:** 2026-12-08

## Plano (antes de codar)
- Criar `Scenarios/Mutations/WeatherPresets.cs` com constantes nomeadas de faixas e os 6 presets (`claro`, `vento`, `chuva`, `neve`, `gelo`, `nevoeiro`), usando valores do SDK (`AMBIENT PRECIP STATE` 2/4/8 e `SURFACE CONDITION` 0/1/2/3).
- Criar `Scenarios/Mutations/FlightPhases.cs` com detecção de primeira decolagem, pouso final, segmentos no ar/motor ligado, janelas de `toflaps`/`ldgflaps`, medianas gravadas de `af-trailing-edge-flaps-*-percent` e tempo em baixa potência no ar.
- Estender `MutationSpec.cs` e `TimelineMutator.cs` com as 6 mutações (`lights`, `toflaps`, `ldgflaps`, `carbheat`, `carbice`, `weather`), determinísticas via `IRandomSource`, rejeitando `lights+nolights` e `toflaps/ldgflaps+noflaps`, ignorando pacotes da tela de carregamento e aplicando ordem fixa (`Weather` → `CarbIce` → `CarbHeat` → flaps → `Lights`).
- Criar `src/FlightCareer.TestPilot.Tests/EnvironmentMutationTests.cs`, executar build/testes e rodar as 7 medições no voo real do C152 (`20261207-0633`, `--seed 1`).

## O que foi feito
- `src/FlightCareer.TestPilot/Scenarios/Mutations/WeatherPresets.cs`: enum `WeatherPresetKind`, `WeatherCloudMode`, record `WeatherPresetSpec` e constantes nomeadas das faixas de vento, rajadas, temperatura, visibilidade, nuvens, nevoeiro e gelo para os 6 presets.
- `src/FlightCareer.TestPilot/Scenarios/Mutations/FlightPhases.cs`: `TimeSegment`, `FlapRecordingStats` e helpers puros (`HasValidPosition`, `FindFirstValidTelUtc`, `FindFirstTakeoffUtc`, `FindFinalTouchdownUtc`, `FindAirborneSegments`, `FindEngineRunningSegments`, `FindTakeoffFlapsWindow`, `FindLandingFlapsWindow`, `AnalyzeFlaps`, `ComputeLowPowerAirborneSeconds`, `HasAnyCarbHeatAvailable`).
- `src/FlightCareer.TestPilot/Scenarios/Mutations/MutationSpec.cs`: adicionados `MutationKind.Lights`, `TakeoffFlaps`, `LandingFlaps`, `CarbHeat`, `CarbIce` e `Weather`; campo opcional `string? TextValue = null` em `MutationItem`; parsers/validadores (`PTBSN`/`0` normalizados para `lights`, inteiros `0..8` para `toflaps`/`ldgflaps`, enums para `carbheat`/`weather`, escalar `[-40, 40]` para `carbice`); rejeição de `@n` e das combinações `lights+nolights` e `toflaps/ldgflaps+noflaps`.
- `src/FlightCareer.TestPilot/Scenarios/Mutations/TimelineMutator.cs`:
  - `lights`: altera `tel.LightLanding`/`LightTaxi` e somente as chaves `light-*-on` presentes no `SensorFrame`.
  - `toflaps` / `ldgflaps`: limita `n` a `N` (com aviso no `ScenarioLog`), atualiza `tel.FlapsHandlePercent = n/N` e chaves presentes (`af-flaps-handle-index`, `af-flaps-handle-percent`, `af-trailing-edge-flaps-*-percent` com mediana gravada por índice ou fallback `n/N`).
  - `carbheat`: aplica `on`, `off`, `random` (1–4 blocos de 20–120 s com motor ligado) e `need` (no ar, `ThrottlePercent < CarbIcing.MaxThrottlePercent` e `CarbTemperature <= MaxCarbTemperature + 5`), atualizando `tel.EngAntiIce` e `inst-eng-anti-ice:*` / `inst-general-eng-anti-ice-position:*`; registra `"aviso: avião sem carb heat"` quando `CarbHeatAvailable <= 0.5`.
  - `carbice`: define `tel.CarbTemperature` e `eng-carb-temperature:*` apenas no ar com `ThrottlePercent < CarbIcing.MaxThrottlePercent`, aplicado após `weather` para vencer na baixa potência.
  - `weather`: altera vento, direção, rajadas (`vento`), precipitação (`2/4/8`), superfície no solo (`0/1/2/3`, `0` no ar), temperatura (deslocando `CarbTemperature` e `eng-carb-temperature:*` pelo mesmo `Δ`), visibilidade, blocos de nuvem (`AirborneBlocks`, `CruiseBlocks`, `FogTakeoffAndApproach`) e rampa de gelo (`gelo`, avançada uma única vez por timestamp entre `tel` e `SensorFrame`).
- `src/FlightCareer.TestPilot.Tests/EnvironmentMutationTests.cs`: todos os 11 métodos de teste (`MutationSpec_ParseEnvironmentTokens`, `MutationSpec_ParseEnvironmentTokens_Invalid_Throws`, `Lights_SetsEachLight`, `TakeoffFlaps_OnlyInTakeoffWindow`, `LandingFlaps_OnlyInApproachAndRollout`, `CarbHeat_Modes`, `CarbIce_OnlyLowPowerAirborne`, `Weather_Presets_InRange`, `Weather_Gelo_IceRampsInCloud`, `EnvironmentMutations_SameSeed_SameTimeline`, `Replay_EnvironmentMutations_FinishesWithoutBrokenInvariants`).
- Documentação atualizada: `docs/agents/COMANDOS.md`, `docs/plans/piloto-teste-automatico.md` (§ 10) e `docs/CHANGELOG.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx -v q -nologo` com 0 erros; `dotnet test src/FlightCareer.Tests --no-build` 2003/2003; `dotnet test src/FlightCareer.TestPilot.Tests --no-build` 94/94 (+1 `Skip` pré-existente de `Replay_ChaosRefinish_DoesNotPayTwice` — nota: total 95 com 1 Skip).
- [x] `missions_golden.json` inalterado (`git diff --stat -- src/FlightCareer.Tests/Fixtures/missions_golden.json` vazio).
- [x] Medição nos 7 replays do voo real do C152 (`%LOCALAPPDATA%\FlightCareer\sensor-logs\20261207-0633-Cessna_C152-input.jsonl.gz`, banco `C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db`, `--seed 1`) detalhada abaixo.
- [x] Relatório em `docs/reviews/H-4d-relatorio.md` declarando explicitamente não testado no MSFS.
- [x] `docs/CHANGELOG.md`, `docs/plans/piloto-teste-automatico.md` § 10 e `docs/agents/COMANDOS.md` atualizados.

## Medição no voo real do C152 (`20261207-0633`, `--seed 1`)

### (a) Sem mutação
- `Auditoria      : 24 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)` (`resumo.md`: `24 OK · 0 AVISO · 0 FALHA`)
- `XP: 127` (`XP Base: 87 (14 min no ar, 18 NM, 1 perna(s)) · Mult. Tipo (instrucao_basica): 1,10x · Mult. Realismo: 1,15x · Mult. Qualidade: 0,70x · +50 Condições IMC · Total: 127 XP`)
- Alertas de gelo/parada/Vfe em `execucao.log`: nenhum (apenas `SISTEMA INICIALIZADO` e `[FIM]`).

### (b) `--mutate "carbice=-5;carbheat=off"`
- `Auditoria      : 24 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)` (`resumo.md`: `24 OK · 0 AVISO · 0 FALHA`; `[CENÁRIO] mutate: carbice=-5 (273 s em baixa potência)` / `mutate: carbheat=off`)
- `XP: 127` (`... Mult. Qualidade: 0,70x · +50 Condições IMC · Total: 127 XP`)
- Alertas em `execucao.log`: 4 alertas de formação de gelo no carburador (`09:39:09Z`, `09:42:29Z`, `09:46:37Z`, `09:50:36Z`: `[ALERTA] GELO NO CARBURADOR: Temperatura do carburador em -5,0°C com baixa potência em ar úmido. Acione o CARB HEAT.`), sem parada de motor.
- **Investigação (por que houve alerta sem parada de motor):** nos dados gravados do C152, os trechos contínuos no ar com `ThrottlePercent < 45` foram interrompidos por cada toque/arremetida dos TGLs e duraram `23 s` (`09:38:13–09:38:36`), `63 s` (`09:38:46–09:39:49`), `69 s` (`09:41:59–09:43:08`), `76 s` (`09:46:07–09:47:23`) e `37 s` (`09:50:07–09:50:44`). Todos superaram `WarningSeconds = 30.0` (disparando os 4 alertas após `>= 30 s`), mas nenhum atingiu `StopSeconds = 90.0` (e no solo/arremetida o gelo derrete a `2× dt`), por isso o motor não apagou. Observação sobre `IsPrecipitating`: o valor gravado `2` ("nenhuma") faz `SimTelemetry.IsPrecipitating` retornar `true`, mas neste voo `AmbientTemperature ≈ 19 °C` já estava dentro da faixa `[-5, 25] °C`, então `humid` seria `true` de qualquer maneira.

### (c) `--mutate "carbice=-5;carbheat=need"`
- `Auditoria      : 24 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)` (`resumo.md`: `24 OK · 0 AVISO · 0 FALHA`; `[CENÁRIO] mutate: carbice=-5 (273 s em baixa potência)` / `mutate: carbheat=need`)
- `XP: 127` (`... Mult. Qualidade: 0,70x · +50 Condições IMC · Total: 127 XP`)
- Alertas de gelo/parada/Vfe em `execucao.log`: nenhum alerta de gelo no carburador nem parada de motor (`carbheat=need` manteve o carb heat ligado durante todos os trechos de risco).

### (d) `--mutate "weather=claro"`
- `Auditoria      : 24 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)` (`resumo.md`: `24 OK · 0 AVISO · 0 FALHA`; `[CENÁRIO] mutate: weather=claro (vento 1.5 kt/39°, vis 38680 m, nuvem 0 %)`)
- `XP: 77` (`XP Base: 87 (14 min no ar, 18 NM, 1 perna(s)) · Mult. Tipo (instrucao_basica): 1,10x · Mult. Realismo: 1,15x · Mult. Qualidade: 0,70x · Total: 77 XP`) — sem bônus `+50 Condições IMC` (ao contrário do voo base `(a)`, onde `AMBIENT IN CLOUD = 1` gravado dava o bônus).
- Alertas de gelo/parada/Vfe em `execucao.log`: nenhum.

### (e) `--mutate "weather=chuva"`
- `Auditoria      : 24 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)` (`resumo.md`: `24 OK · 0 AVISO · 0 FALHA`; `[CENÁRIO] mutate: weather=chuva (vento 11 kt/39°, vis 4802 m, nuvem 53 %)`)
- `XP: 127` (`... Mult. Qualidade: 0,70x · +50 Condições IMC · Total: 127 XP`) — com bônus `+50 Condições IMC`.
- Alertas de gelo/parada/Vfe em `execucao.log`: nenhum.

### (f) `--mutate "toflaps=3"`
- `Auditoria      : 24 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)` (`resumo.md`: `24 OK · 0 AVISO · 0 FALHA`; `[CENÁRIO] mutate: toflaps=3`)
- `XP: 127` (`... Mult. Qualidade: 0,70x · +50 Condições IMC · Total: 127 XP`)
- Alertas de gelo/parada/Vfe em `execucao.log`: nenhum evento de flap acima da Vfe.
- **Investigação (por que não disparou `flap_overspeed_vfe`):** na gravação do C152, a primeira decolagem ocorreu em `09:35:54Z` e o flap foi recolhido em `09:36:11Z` (17 s depois); nesse intervalo a `Airspeed` máxima gravada foi `63,78 kt`, abaixo de `vfe:3 = 85.0 kt` em `src/FlightCareer.Infrastructure/Data/aircraft/cessna-c152.json`.

### (g) `--mutate "lights=0"`
- `Auditoria      : 24 OK | 0 AVISO | 0 FALHA (invariantes quebradas: 0)` (`resumo.md`: `24 OK · 0 AVISO · 0 FALHA`; `[CENÁRIO] mutate: lights=0`)
- `XP: 116` (`XP Base: 87 (14 min no ar, 18 NM, 1 perna(s)) · Mult. Tipo (instrucao_basica): 1,10x · Mult. Realismo: 1,15x · - Luzes / Vel. > 250 kt (2x): -0,10 · Mult. Qualidade: 0,60x · +50 Condições IMC · Total: 116 XP`) — penalidade de luzes aplicada (`-0,10` no multiplicador de qualidade, reduzindo XP de 127 para 116).
- Alertas de gelo/parada/Vfe em `execucao.log`: nenhum.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos em `FlightCareer.TestPilot` / `FlightCareer.TestPilot.Tests`.
- `dotnet test src/FlightCareer.Tests --no-build`: 2003 aprovados, 0 falhas, 0 ignorados.
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 94 aprovados, 0 falhas, 1 ignorado (pré-existente; novos: 37 casos em `EnvironmentMutationTests`).

## Não testado
- **Não testado no MSFS ao vivo** (execução apenas em `FlightCareer.TestPilot` com relógio virtual sobre log gravado e cenários sintéticos).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante.
- Nota sobre a medição `(b)` (`carbice=-5;carbheat=off`): o C152 realizou TGLs com trechos de baixa potência no ar de no máximo `76 s` contínuos (< `StopSeconds = 90 s`), gerando os 4 alertas de formação de gelo sem atingir parada de motor.
- Nota sobre a medição `(f)` (`toflaps=3`): a subida até o recolhimento atingiu no máximo `63,78 kt` (< `vfe:3 = 85 kt` do C152), portanto não houve excedência de Vfe na janela gravada.
