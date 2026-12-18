# H-4f — Cadeia de duas pernas com abastecimento pago pelo caminhão do sim

**Branch:** feat/h4f-cadeia-pernas · **Commit:** commit único desta entrega · **Data:** 2026-12-09

## Plano (antes de codar)
- Corrigir 1 linha em `FlightMonitor.ProcessFuelTruckDelivery` para passar `_clock.Now` a `FuelPriceService.GetCurrentPrice`.
- Adicionar `--legs 1|2` e `--refuel truck|none` em `ReplayModels`, `Program` e `ReplayRunner` (`TryResolveChainWindows` e `RunChainAsync`), rodando as duas pernas no mesmo `FlightPipeline` com solicitação sintetizada do caminhão (`REQUEST_FUEL_KEY`) antes da subida de combustível entre pernas.
- Adaptar `FlightPreparation` para cadeia (escolher missão ponto a ponto não-instrução e não-multipernas até o destino D, redirecionando na cópia se ausente, e restaurar peça impeditiva quebrada `< 50 %` na cópia para não re-quebrar na perna 1).
- Implementar `FlightAuditor.AuditChain` (`p1.*`, `p2.*` e `cadeia_*`), seções `Cadeia` / `Perna 1` / `Perna 2` no `ReportWriter`, sorteio de 15 % de cadeias no `fuzz` (`FuzzCase.Pernas`) e 9 testes em `ChainTests.cs`.

## O que foi feito
- [FlightMonitor.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/Services/FlightMonitor.cs#L610): trocado `FuelPriceService.GetCurrentPrice(fuelType, airportTier)` por `FuelPriceService.GetCurrentPrice(fuelType, airportTier, _clock.Now)` (única linha alterada no arquivo).
- [ReplayModels.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.TestPilot/Engine/ReplayModels.cs): adicionados `Legs`, `Refuel`, `ChainInfo`, `LegIndex`, `NextLeg` e `Chain`.
- [FlightPreparation.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.TestPilot/Engine/FlightPreparation.cs): adicionado filtro de missão ponto a ponto elegível para cadeia (`!MultiLegContract.IsMultiLeg` e não `Instrucao`), redirecionamento na cópia para `expectedDestIcao` (limpando `ProgressData`, `OverflyWaypoints` e `RequiredTouchAndGoes` da rota antiga) e restauração para `100 %` de peças impeditivas quebradas com saúde `< 50 %` apenas em `--legs 2` (evitando re-quebra na perna 1 no banco real).
- [ReplayRunner.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.TestPilot/Engine/ReplayRunner.cs): implementados `ValidateOptions`, `NormalizeRefuel`, `TryResolveChainWindows` e `RunChainAsync` (mesmo `FlightPipeline` nas duas pernas, detecção da primeira subida > 0,5 gal após o fim da perna 1 até `start2`, injeção de `REQUEST_FUEL_KEY` antes do degrau, recarregamento de piloto/aeronave/missão em `start2` e captura de `Before₂` logo após `StartMonitoring`).
- [FlightAuditor.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.TestPilot/Audit/FlightAuditor.cs): implementado `AuditChain` com prefixos `p1.` / `p2.` e as 6 invariantes `cadeia_perna1`, `cadeia_contrato`, `cadeia_horas`, `cadeia_combustivel`, `cadeia_saldo` e `cadeia_local`.
- [ReportWriter.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.TestPilot/Audit/ReportWriter.cs) e [Program.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.TestPilot/Program.cs): opções `--legs` e `--refuel`, validação de argumentos (código 2) e resumo em cadeia no `resumo.md` e no console.
- `src/FlightCareer.TestPilot/Fuzz/` (`FuzzCase.cs`, `FuzzProfile.cs`, `SeedFlightLibrary.cs`, `FuzzCaseSampler.cs`, `FuzzRunner.cs`, `FuzzReportWriter.cs`): `Pernas` (`pernas` no `caso.json` e coluna `pernas` no `fuzz.csv`), `ChainProbability = 0.15` entre sementes encadeáveis (sem mutações/caos/estado), resolução de `ChainExpect` pelo blackbox da perna 2 e `--legs 2` no `BuildReproCommand`.
- [ChainTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.TestPilot.Tests/ChainTests.cs): 9 testes novos cobrindo pagamento único, cobrança gal × preço × multiplicador, soma de horas, bloqueio com `--refuel none`, ausência de subida, determinismo por semente, rejeição de `--mutate`/`--chaos`/`--cut off`, round-trip de `caso.json` e uso do relógio virtual no preço do caminhão.
- Docs: [COMANDOS.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/agents/COMANDOS.md), [CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/CHANGELOG.md) e [piloto-teste-automatico.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/plans/piloto-teste-automatico.md).

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros; `FlightCareer.Tests` (2037/2037) e `FlightCareer.TestPilot.Tests` (169/169) 100 % aprovados; `--legs 1` preservado.
- [x] `missions_golden.json` inalterado (conferido em `git status`).
- [x] Medição 1 (`20261208-0542-Cessna_C152-input.jsonl.gz --legs 2 --seed 1 --db C:\PROJETOS\FLIGHTCAREERV6\src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db`) — `0 FALHA` (`EXIT=0`):
  - Rota: `SDAM → SSPZ → SIZG | --refuel truck`
  - Missão: `[translado_manutencao] Translado para Manutenção / Revisão (SBJD) (SDAM → SIZG)` (`missão redirecionada na cópia para SIZG (cadeia)`)
  - Linha `[CADEIA]`: `09:03:00Z [CADEIA] caminhão solicitado (combustível 0,38 gal, subida gravada +10,08 gal)`
  - Combustível: `10,06 gal × R$ 9,91 = R$ 79,76 (Combustível (caminhão do sim) 10,1 gal)` (multiplicador Medium 0,80x)
  - Perna 1 (`SDAM→SSPZ`): `Success=True Dest=SSPZ Receita=0,00 XP=290` · `Bloco p1: 26 OK | 0 AVISO | 0 FALHA`
  - Perna 2 (`SSPZ→SIZG`): `Success=True Dest=SIZG Receita=381,51 XP=217` · `Bloco p2: 26 OK | 0 AVISO | 0 FALHA`
  - `Bloco cadeia: 6 OK | 0 AVISO | 0 FALHA` · `Auditoria total: 58 OK | 0 AVISO | 0 FALHA`
- [x] Medição 2 (`--legs 2 --refuel none --seed 1`) — perna 2 bloqueada com `COMBUSTÍVEL DIVERGENTE` (`A bordo no simulador: 12,0 gal. Abastecido no Hangar: 1,9 gal.`), `Bloco p1: 26 OK | 0 AVISO | 0 FALHA`, `Bloco p2: 0 OK | 0 AVISO | 2 FALHA` (`p2.inicio`, `p2.fim`), `Bloco cadeia: 6 OK | 0 AVISO | 0 FALHA` (`cadeia_combustivel` OK, 0 despesa).
- [x] Medição 3 (`--legs 2 --start 1240 --seed 1`) — `SSPZ → SIZG → SIVE | --refuel truck`, subida gravada `0,00 gal`, sem despesa de combustível, `Bloco p1: 26 OK | 0 AVISO | 0 FALHA`, `Bloco p2: 26 OK | 0 AVISO | 0 FALHA`, `Bloco cadeia: 6 OK | 0 AVISO | 0 FALHA`, `Auditoria total: 58 OK | 0 AVISO | 0 FALHA` (`EXIT=0`).
- [x] Medição 4 (`fuzz --runs 20 --seed 1 --db ...`) — `20/20` iterações em `47,70 s`, `WorkingSet64 = 1260.0 MB`, **0 exceções** (`2` falhas pré-existentes em casos de 1 perna: `cenario_ctd_reinicio` e `acidente`); nas 4 sementes padrão havia 1 semente encadeável (`20261208-0542-Cessna_C152`, sorteada nas iterações 4, 8 e 19), com `0` casos `pernas=2` sorteados nesses 3 sorteios (15 % de probabilidade).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 5 avisos (pré-existentes).
- `dotnet test src/FlightCareer.Tests --no-build`: 2037 aprovados, 0 falhas, 0 ignorados.
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 169 aprovados, 0 falhas, 0 ignorados (novos em `ChainTests`: `Chain_TruckRefuel_PaysContractOnceAtEnd`, `Chain_TruckRefuel_ChargesGallonsTimesPrice`, `Chain_HoursAreSummed`, `Chain_RefuelNone_BlocksSecondLeg`, `Chain_NoRiseBetweenLegs_NoFuelExpense`, `Chain_SameSeed_SameResult`, `Chain_RejectsMutateAndChaos`, `Fuzz_ChainCase_RoundTripsPernas`, `FuelTruck_PriceUsesVirtualClock`).

## Não testado
- Não testado no MSFS: só o piloto de teste e 1 linha do preço do caminhão em `FlightMonitor.ProcessFuelTruckDelivery` mudaram; o caminhão real no simulador continua por conferir no MSFS.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida aberta. Nota de implementação: em `--legs 2`, quando `FlightPreparation` destrava peça impeditiva quebrada com saúde `< 50 %` (caso do `PR-NMS` com `engine.valves` a `0,0 %` no banco da UI), restaura na cópia para `100,0 %` apenas na cadeia para não re-quebrar na perna 1; ao redirecionar uma missão na cópia para o destino D da cadeia, também limpa `OverflyWaypoints` e `RequiredTouchAndGoes` da rota anterior.
