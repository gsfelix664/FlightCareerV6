# H-4e — Escalas não previstas, pouso fora de campo e abastecimento no caminho

**Branch:** `feat/h-4e-rotas` · **Data:** 2026-12-08

## Plano (antes de codar)
- Criar `MutationContext.cs` (`AirportPoint`, `MutationContext`, `RouteScenario`) e `RouteMutations.cs` com as 4 mutações de rota (`divert`, `offfield`, `stopgo`, `groundfuel`), translação *smoothstep* na perna final, parada sintética anti-pausa/anti-colisão e rampa de combustível em todos os structs/frames.
- Integrar em `MutationSpec.cs`, `TimelineMutator.cs` (incluindo correção da cadência de `skid` por `tel` e atualização de flaps no pacote `failure`), `ReplayRunner.cs`, `ReplayModels.cs`, `ReportWriter.cs` e `FlightAuditor.cs` (`combustivel_pago`, `cenario_divert`, `cenario_offfield`, `cenario_stopgo`).
- Atualizar `FuzzProfile.cs`, `SeedFlightLibrary.cs`, `FuzzCaseSampler.cs`, `FuzzReportWriter.cs` e `FuzzRunner.cs` com `RouteCombos` (25 %), coluna `rota` e filtro de aeronave compatível por `AircraftType.Model`.
- Criar `RouteMutationTests.cs`, ajustar `GroundMutationTests.cs`, `EnvironmentMutationTests.cs`, `MutationTests.cs` e `FuzzTests.cs`, executar build/testes e medições no C152 real e `fuzz --runs 20 --seed 1`.

## O que foi feito
- `src/FlightCareer.TestPilot/Scenarios/Mutations/MutationContext.cs`: tipos `AirportPoint`, `MutationContext` e `RouteScenario`.
- `src/FlightCareer.TestPilot/Scenarios/Mutations/RouteMutations.cs`:
  - `divert[=nm]` e `offfield`: translação constante `V` com rampa *smoothstep* entre `R0` e `R1 = T - 120 s` dentro do último trecho no ar (`R0 >= decolagem + 20 s`, duração `max(120 s, |V|/150 m/s)`), validando `AirportLandingResolver.Resolve`.
  - `stopgo[=min][@n]`: detecção de TGLs (`< 30 s` no solo seguido de `>= 10 s` no ar, tratando quique `< 10 s` como parte do mesmo contato), inserção de parada `Δ = min·60 s` em `S` com `tel`/`fuel`/`weight`/`integrity`/`failure`/`SensorFrame` a 1 Hz (`GS=0`, `ParkingBrake=0`, `EngineRPM` oscilando a cada pacote para não disparar `SimPauseDetector`), `fast` a 4 Hz começando em `+0,30 s` (`> MaxSampleGapSec = 0,25 s` para não disparar falso `COLISAO` no `ImpactDetector`), e deslocamento de todos os eventos posteriores em `+Δ`.
  - `groundfuel[=gal]`: rampa linear na parada (`stopgo`, 20%–80%) ou no fim do voo (`GS < 5 kt` pós-`T` até último `tel` com motor ligado, `>= 15 s`), atualizando `tel`, `weight` (quando `Ex1 > 0`), `fuel` (tanques modernos e legados sem exceder capacidade e sem alterar `FuelUsedSinceStart*`) e `SensorFrame`.
- `src/FlightCareer.TestPilot/Scenarios/Mutations/MutationSpec.cs`: tokens `divert`, `offfield`, `stopgo` (incluindo `stopgo@n`, `stopgo=@n`, `stopgo=min@n`), `groundfuel` e exclusão `divert`×`offfield`.
- `src/FlightCareer.TestPilot/Scenarios/Mutations/TimelineMutator.cs`: assinatura `Apply(..., MutationContext? context = null)`, aplicação após mutações padrão com `stopgo` por último, correção § 4.7 (`skid` medido na cadência dos `tel`) e § 4.9 (`FlapsHandleIndex`/`TrailingEdgeFlapsLeftPercent` no pacote `failure`).
- `src/FlightCareer.TestPilot/Engine/ReplayModels.cs`, `ReplayRunner.cs` e `Audit/ReportWriter.cs`: `ReplayResult.Route`, carregamento sob demanda de aeroportos num quadrado `±1,5°`, e exibição de rota/destino/saldo/combustível/transações no `resumo.md`.
- `src/FlightCareer.TestPilot/Audit/FlightAuditor.cs`: invariante permanente `combustivel_pago` (25 checagens base) + invariantes condicionais `cenario_divert`, `cenario_offfield` e `cenario_stopgo`.
- `src/FlightCareer.TestPilot/Fuzz/*`: `RouteProbability = 0.25`, `RouteCombos`, exclusão `divert`×`offfield`, coluna `rota` no `fuzz.csv`, e restrição de aeronave explícita ao mesmo `AircraftType.Model` da semente (`SeedFlightLibrary.ResolveModelFromTitle`).
- `src/FlightCareer.TestPilot.Tests/RouteMutationTests.cs` (15 execuções de teste), `GroundMutationTests.cs`, `EnvironmentMutationTests.cs`, `MutationTests.cs` e `FuzzTests.cs`.
- Docs: `docs/agents/COMANDOS.md`, `docs/plans/piloto-teste-automatico.md` § 10 e `docs/CHANGELOG.md`.

## Hipótese do combustível de graça (resultado)
- **Confirmada como falha real do app (`combustivel_pago` FALHA):**
  - No voo curto sintético (`RouteMutationTests.Replay_GroundFuel_ReportsFinding`, `groundfuel=10`): `StartFuel = 35,0 gal`, consumo ~1,5 gal, abastecimento em solo `+10,0 gal` com o voo ativo → `Before.FuelAmount = 35,0 gal`, `After.FuelAmount = 43,6 gal` (`ΔFuel = +8,6 gal`), **0 transações `Combustível`**, `combustivel_pago` = **FALHA** (`+8,6 gal sem cobrança`).
  - No voo real C152 (`20261207-0633`, `--seed 1`, `--mutate "stopgo=5@2;groundfuel=10"`): `Before.FuelAmount = 7,0 gal`, `After.FuelAmount = 15,8 gal` (`ΔFuel = +8,8 gal`), transações novas apenas `Missão (+637,84)`, `Taxa de Pouso (-26,68)` e `Taxa de Embarque (-1,60)` — **nenhuma despesa `Combustível`**, `combustivel_pago` = **FALHA** (`+8,8 gal sem cobrança`).
  - No `fuzz --runs 20 --seed 1`: os 2 casos em que `groundfuel` rodou até o fim sem falha anterior (`#9` C172 `0914` com `+21,2 gal` na escala e `#10` C172 `2316` com `+14,7 gal` na escala) quebraram `combustivel_pago`.
  - Por isso `Replay_GroundFuel_IsCharged` ficou com `[Fact(Skip = "achado H-4e: combustível abastecido no solo durante o voo ativo entra no hangar sem cobrança")]` acompanhado de `Replay_GroundFuel_ReportsFinding`.

## Medições no C152 real (`20261207-0633-Cessna_C152-input.jsonl.gz`, `--seed 1`)

Banco usado: `C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db` (`--pilot` automático, avião `PR-NMS`, início `2026-12-07 09:33:00Z`, missão `[circuito_tgl] Circuito de Tráfego (3 TGL)`).

| Caso | `--mutate` | Auditoria | `[CENÁRIO]` | Destino / OffField | Saldo (antes → depois) | `FuelAmount` (antes → depois) | Checagens `combustivel_pago` / `cenario_*` |
|---|---|---|---|---|---|---|---|
| (a) | `divert` | `25 OK \| 0 AVISO \| 0 FALHA (invariantes quebradas: 0)` | `aviso: divert trecho final no ar curto demais para a rampa` | `SDAM` (`False`) | `812290,73 → 812900,29` | `7,0 → 5,8 gal` | `combustivel_pago`: OK (`ΔFuel=-1,2 gal, despesa=Não`) |
| (b) | `offfield` | `25 OK \| 0 AVISO \| 0 FALHA (invariantes quebradas: 0)` | `aviso: offfield trecho final no ar curto demais para a rampa` | `SDAM` (`False`) | `812290,73 → 812900,29` | `7,0 → 5,8 gal` | `combustivel_pago`: OK (`ΔFuel=-1,2 gal, despesa=Não`) |
| (c) | `stopgo=5@2` | `26 OK \| 0 AVISO \| 0 FALHA (invariantes quebradas: 0)` | `mutate: stopgo=5min@2 (TGL às 09:43:09)` | `SDAM` (`False`) | `812290,73 → 812900,29` | `7,0 → 5,8 gal` | `combustivel_pago`: OK (`ΔFuel=-1,2 gal`); `cenario_stopgo`: OK (`Finished=True, Voos=1, Tempo=23 min`) |
| (d) | `stopgo=5@2;groundfuel=10` | `25 OK \| 0 AVISO \| 1 FALHA (invariantes quebradas: 1)` | `mutate: stopgo=5min@2 (TGL às 09:43:09)`; `mutate: groundfuel=10 gal (escala)` | `SDAM` (`False`) | `812290,73 → 812900,29` | `7,0 → 15,8 gal` | `combustivel_pago`: **FALHA** (`ΔFuel=+8,8 gal, despesa=Não — +8,8 gal sem cobrança`); `cenario_stopgo`: OK (`Tempo=23 min`) |
| (e) | `groundfuel=10` | `25 OK \| 0 AVISO \| 0 FALHA (invariantes quebradas: 0)` | `aviso: groundfuel janela no solo insuficiente (< 15 s)` | `SDAM` (`False`) | `812290,73 → 812900,29` | `7,0 → 5,8 gal` | `combustivel_pago`: OK (`ΔFuel=-1,2 gal, despesa=Não`) |

Detalhes de mensagem e transações:
- **(a), (b), (e):** `Success=True | Receita=637,84 | XP=127 | Rating: POUSO DURO (MANUTENÇÃO) (63%) | Lucro Líquido: R$ 609,56 | XP: +127 (XP Base: 87 (14 min no ar, 18 NM, 1 perna(s)) · Mult. Tipo (instrucao_basica): 1,10x · Mult. Realismo: 1,15x · Mult. Qualidade: 0,70x · +50 Condições IMC · Total: 127 XP) ...`. Transações (3): `Income [Missão] R$ 637,84`, `Expense [Taxa de Pouso] R$ 26,68`, `Expense [Taxa de Embarque] R$ 1,60`.
- **(c) e (d):** `Success=True | Receita=637,84 | XP=172 | Rating: POUSO DURO (MANUTENÇÃO) (63%) | Lucro Líquido: R$ 609,56 | XP: +172 (XP Base: 137 (14 min no ar, 18 NM, 2 perna(s)) · Mult. Tipo (instrucao_basica): 1,10x · Mult. Realismo: 1,15x · Mult. Qualidade: 0,70x · +50 Condições IMC · Total: 172 XP) ...`. Transações (3): `Income [Missão] R$ 637,84`, `Expense [Taxa de Pouso] R$ 26,68`, `Expense [Taxa de Embarque] R$ 1,60`.

## Medição `fuzz --runs 20 --seed 1`
- **Resumo:** `20/20` iterações em `30,35 s` (médio `1,38 s`, máximo `4,32 s`), `WorkingSet64 = 1394,2 MB`, `0` exceções, `5` falhas de invariante (`cenario_refinish` 2×, `combustivel_pago` 2×, `cenario_ctd_reinicio` 1×). Totais: `ENTREGUE 8 (40%)`, `PERDA_TOTAL 8 (40%)`, `CTD 2 (10%)`, `INVALIDADO 2 (10%)`.
- **Rotas no lote (`fuzz.csv`):** **7 de 20** casos sortearam combinação de rota (`#0 groundfuel`, `#2 stopgo;groundfuel`, `#5 stopgo`, `#7 offfield`, `#8 offfield`, `#9 stopgo;groundfuel`, `#10 stopgo;groundfuel`), e **4 de 20** tiveram rota efetivamente aplicada na coluna `rota` (`#2`, `#5`, `#9`, `#10`).
- **Avião compatível:** em todas as 20 iterações, `PS-CIB` (King Air) nunca foi sorteado para sementes de C152 ou C172 (C152 usou `PR-NMS`; C172 usou `aviao = null` → fallback automático do piloto).

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx -v q -nologo` com 0 erros e 0 avisos
- [x] `dotnet test src/FlightCareer.Tests` 100 % (2003/2003 aprovados)
- [x] `dotnet test src/FlightCareer.TestPilot.Tests` 100 % (148 aprovados, 2 `Skip` documentados: `Replay_ChaosRefinish_DoesNotPayTwice` e `Replay_GroundFuel_IsCharged`)
- [x] `missions_golden.json` intacto (conferido via `git status`)
- [x] 5 replays no C152 real + `fuzz --runs 20 --seed 1` executados e reportados acima
- [x] Docs (`COMANDOS.md`, `piloto-teste-automatico.md` § 10, `CHANGELOG.md`) e relatório atualizados

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos.
- `dotnet test src/FlightCareer.Tests --no-build`: 2003 aprovados, 0 falhas, 0 ignorados.
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 148 aprovados, 0 falhas, 2 ignorados (`Replay_ChaosRefinish_DoesNotPayTwice`, `Replay_GroundFuel_IsCharged`).
  - Novos em `RouteMutationTests.cs` (15 execuções de teste): `MutationSpec_ParseRouteTokens` (9 casos), `MutationSpec_ParseRouteTokens_Invalid_Throws` (7 casos), `Divert_TranslatesOnlyFinalSegment`, `OffField_FinalPositionOutsideEveryRadius`, `StopGo_InsertsStopAndShifts`, `StopGo_FindsTglWithBounce`, `GroundFuel_RampsAllFuelFields`, `RouteMutations_SameSeed_SameTimeline`, `Replay_Divert_ContractStaysAndNotPaid`, `Replay_OffField_IsOffField`, `Replay_GroundFuel_IsCharged` (Skip), `Replay_GroundFuel_ReportsFinding`, `Fuzz_RouteCombos_Sampled`, `Fuzz_CompatibleAircraft_NeverSamplesDifferentModel`.
  - Novos/ajustados: `GroundMutationTests.Skid_MarksSkiddingAboveTwelveKnots` + `Skid_MeasuresCadenceByTelemetryNotFrames`, `EnvironmentMutationTests.Flaps_AlsoUpdateFailurePacket`, `MutationTests.Replay_NoScenario_SameChecksAsBefore` (25 checagens), `FuzzTests` (`HangarAircraft`).

## Não testado
- **Não testado no MSFS** ao vivo (todos os testes e replays usaram o `TestCareerDatabase`, gravações reais offline e pipeline em memória).

## Dúvidas e decisões para o revisor
1. **`divert` e `offfield` no C152 `20261207-0633` (e demais sementes reais gravadas):**
   - No `20261207-0633`, a última decolagem ocorre às `09:47:38Z` (após o 3º TGL) e o pouso final às `09:50:45Z` — trecho final no ar de apenas **187 s**.
   - Pela spec § 4.2 (`R1 = T - 120 s`, `R0 >= decolagem + 20 s`, duração `>= 120 s`), sobram apenas `47 s` entre `decolagem + 20 s` e `R1`, menor que o mínimo de `120 s`, tornando `divert` e `offfield` `sem efeito` nesse voo (o mesmo ocorre nos outros dois voos completos gravados: `20261206-0914` tem 164 s na última perna e `20261208-0542` tem 227 s, sobrando 87 s < 120 s).
   - Mantive as constantes da spec intactas conforme instruído. Se o revisor quiser exercitar `divert`/`offfield` em voos de circuito curto, opções: reduzir `R1` para `T - 60 s` (1 min antes do toque) e/ou duração mínima da rampa para `60 s` quando o circuito for curto, ou gravar uma navegação mais longa (> 5 min na última perna).
2. **`groundfuel=10` isolado no C152 `20261207-0633`:**
   - Após o pouso final (`09:50:45Z`), a GS cai abaixo de 5 kt às `09:50:59Z` (`GS = 1,1 kt`) e o motor é cortado às `09:51:11Z` (último `tel` com motor ligado em `09:51:10Z`) — janela de apenas **11,0 s** (`< 15 s` exigidos na § 4.4), deixando `groundfuel=10` isolado `sem efeito` (no `20261206-0914` também durou 12 s).
   - Mantive o mínimo de `15 s` da spec intacto. Opção caso queira exercitar `groundfuel` sem `stopgo` nessas gravações: baixar a janela mínima no fim para `10 s` (ou começar a rampa quando `GS < 15 kt`).
