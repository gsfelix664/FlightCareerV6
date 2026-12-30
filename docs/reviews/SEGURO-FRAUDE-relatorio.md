# SEGURO-FRAUDE — Seguro sem lucro na perda total e prêmio por histórico de acidentes

**Branch:** `fix/seguro-fraude` · **Commit:** (neste commit) · **Data:** 2026-12-30

## Plano (antes de codar)
- Adicionar `PurchasePricePaid` e `LossHullValue` em `PilotAircraft`, `IsTotalLoss` em `Flight`, e configurar `HasDefaultValue` + `ValueGeneratedNever()` e os 5 comandos SQL idempotentes de migração em `AppDbContext`.
- Criar `InsuredHull` e `AccidentHistory` em `Domain/Economy/` e adicionar `accidentWindowFlightHours` (100), `accidentSurchargePerLoss` (0.5) e `accidentSurchargeMax` (3.0) em `insurance_plans.json` / `InsuranceRules` + `InsurancePolicy.AccidentMultiplier` / `MonthlyPremium(..., recentLosses = 0)`.
- Integrar captura de casco pré-voo em `FlightMonitor` (apenas as inserções previstas) e `FlightService` (incluindo `Flight` com `IsTotalLoss = true` no ramo `isCrash` sem somar horas e remoção de anúncios ativos).
- Atualizar `MarketSimulationService` (gravar `PurchasePricePaid`, recusar anúncio de destruída, pré-carregar em lote e remover órfãos/destruídos/duplicados no tick sem creditar saldo), `MarketViewModel` (ocultar e bloquear venda de destruídas), `PilotAircraftWrapper`, `HangarViewModel` e `HangarView.xaml`.
- Criar `InsuranceFraudTests.cs` cobrindo toda a seção 5 da spec, atualizar `docs/sistemas/economia-dificuldade.md` e `docs/CHANGELOG.md`, verificar build e testes e commitar sem push.

## O que foi feito
- `src/FlightCareer.Domain/Entities/PilotAircraft.cs`: adicionadas `PurchasePricePaid` (`double`) e `LossHullValue` (`double?`).
- `src/FlightCareer.Domain/Entities/Flight.cs`: adicionada `IsTotalLoss` (`bool`).
- `src/FlightCareer.Infrastructure/Persistence/AppDbContext.cs`: configurados `HasDefaultValue` + `ValueGeneratedNever()` em `PurchasePricePaid` e `IsTotalLoss` (para o EF Core sempre enviar `0`/`false` no `INSERT` em bancos legados migrados) e adicionados os 5 comandos exatos de `migrationStatements` da spec.
- `src/FlightCareer.Domain/Economy/InsuredHull.cs`: criado helper puro com `IsDestroyed`, `CurrentValue` (mercado limitado a `PurchasePricePaid` quando > 0; sem `AircraftType` devolve `PurchasePricePaid`) e `Value` (`LossHullValue` > destruído usa menor entre pago e tabela > `CurrentValue`).
- `src/FlightCareer.Domain/Economy/AccidentHistory.cs`: criado helper puro com `RecentLosses` (agrupa por `Date` decrescente para independência de ordem e exclui o próprio voo da soma) e `FormatSurchargeText` (singular/plural corretos).
- `src/FlightCareer.Infrastructure/Data/insurance_plans.json` e `src/FlightCareer.Domain/Economy/InsurancePlans.cs`: adicionados `accidentWindowFlightHours` (100), `accidentSurchargePerLoss` (0,5) e `accidentSurchargeMax` (3,0), com fallback no `CreateFallback` e em campos ausentes/inválidos no JSON; adicionados `AccidentMultiplier` e parâmetro opcional `int recentLosses = 0` em `MonthlyPremium` (RETA + casco × multiplicador, arredondado a 2 casas).
- `src/FlightCareer.UI/Services/FlightMonitor.cs` (arquivo quente, 4 linhas adicionadas): campo `_hullValueAtStart`, captura após `_aircraft = aircraft` em `StartMonitoring`, leitura local antes de `StopMonitoring()` e `dbAircraft.LossHullValue ??= lossHullValue` em `HandleTotalLossAsync`.
- `src/FlightCareer.Application/Services/FlightService.cs`: `ProcessTotalLossAsync` marca `IsTotalLoss = true` e remove anúncios ativos; `ProcessFlightFinishAsync` captura `InsuredHull.CurrentValue` antes de qualquer alteração e, no ramo `isCrash`, congela `LossHullValue ??=`, grava `Flight` (`Revenue = 0`, `XP = 0`, `IsTotalLoss = true`, sem somar horas) e remove anúncios ativos.
- `src/FlightCareer.Infrastructure/Services/MarketSimulationService.cs`: `BuyMarketListingAsync` grava `PurchasePricePaid = listing.AskingPrice`; `ListPlayerAircraftAsync` recusa aeronave destruída com a mensagem da spec; `ProcessSimulationTicksAsync` pré-carrega `PilotAircrafts` e `Pilots` em dicionários antes do laço horário, remove anúncios órfãos/destruídos com `PlayerAircraftId` (preservando anúncios legados sem `PlayerAircraftId` usados por testes de reavaliação NPC) e, na venda, ignora e remove anúncio órfão, destruído ou com `EntityState.Deleted` sem creditar saldo nem criar transação.
- `src/FlightCareer.UI/ViewModels/PilotAircraftWrapper.cs`: `HullValue => InsuredHull.Value(Aircraft)`, parâmetro opcional `int recentLosses = 0` no fim do construtor passado às 3 chamadas de `MonthlyPremium`, `AccidentSurchargeText` e `HasAccidentSurcharge`.
- `src/FlightCareer.UI/Views/HangarView.xaml`: adicionada uma linha abaixo de "Valor segurado" com `AccidentSurchargeText`, `FontCaption` (sem `FontSize` literal) e visível só quando `HasAccidentSurcharge` for verdadeiro.
- `src/FlightCareer.UI/ViewModels/HangarViewModel.cs`: `LoadFleetAsync` lê voos com `AsNoTracking` uma vez para calcular `recentLosses`; `BuyInsurance` recalcula do banco antes de cobrar e inclui o agravo na confirmação quando houver; `ClaimInsurance` e `ScrapAircraft` removem `MarketListings` ativos no mesmo `SaveChanges`.
- `src/FlightCareer.UI/ViewModels/MarketViewModel.cs`: `LoadPlayerAircraftsForSaleAsync` omite aeronaves destruídas e `SellAircraft` bloqueia venda com aviso e recarrega a lista.
- `src/FlightCareer.Tests/Economy/InsuranceFraudTests.cs`: 19 testes cobrindo toda a seção 5 da spec.
- `docs/sistemas/economia-dificuldade.md` e `docs/CHANGELOG.md`: atualizados conforme critérios de aceite.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros — verificado (`0 Error(s)`, `91 Warning(s)` pré-existentes).
- [x] `dotnet test src/FlightCareer.Tests` 100 % — verificado (`2505 passed, 0 failed`).
- [x] `dotnet test src/FlightCareer.TestPilot.Tests` 100 % — verificado (`214 passed, 0 failed`).
- [x] `missions_golden.json` igual — confirmado via `git status`/`git diff --stat` (não foi modificado).
- [x] Não rodado `career-stab` nem simulações longas — respeitado.
- [x] Relatório declara "não testado no MSFS" e "não visto no app aberto" — seção "Não testado".
- [x] `docs/CHANGELOG.md` e `docs/sistemas/economia-dificuldade.md` atualizados — verificado.
- [x] Um único commit na branch `fix/seguro-fraude` com a mensagem exigida, sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 91 avisos (pré-existentes).
- `dotnet test src/FlightCareer.Tests --no-build`: 2505 aprovados, 0 falhas, 0 ignorados.
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: 214 aprovados, 0 falhas, 0 ignorados.
- Novos testes em `src/FlightCareer.Tests/Economy/InsuranceFraudTests.cs`:
  - `CurrentValue_UsadoBarato_LimitaAoPrecoPago`
  - `CurrentValue_DesgastadoDepoisDaCompra_UsaMercado`
  - `CurrentValue_SemCompra_UsaMercado`
  - `Value_ComLossHullValue_UsaCongelado`
  - `Value_DestruidoSemRegistro_MenorEntrePagoETabela`
  - `Sinistro_NuncaPagaMaisQueACompra` (20.000 iterações com semente fixa, vários modelos/grupos reais de `market_stock.json`, planos `standard` e `total`, dificuldade Fácil 0,80× — todos com resultado líquido < 0)
  - `RecentLosses_SemVoos_RetornaZero`
  - `RecentLosses_AcidenteCom99Ponto9HorasDepois_Conta`
  - `RecentLosses_AcidenteCom100HorasDepois_NaoConta`
  - `RecentLosses_ProprioVooDoAcidenteNaoEntraNaSoma`
  - `RecentLosses_OrdemDaListaNaoImporta`
  - `MonthlyPremium_ComAcidentes`
  - `BancoAntigo_MigraColunasEBackfillSemSobrescreverNovoVooZeroZero`
  - `ProcessTotalLossAsync_MarcaVooERemoveAnuncioAtivo`
  - `ProcessFlightFinishAsync_CrashNoPouso_GravaVooCongelaCascoERemoveAnuncio`
  - `TickMercado_AnuncioOrfao_RemoveSemCreditarSaldoNemTransacao`
  - `TickMercado_DoisAnunciosMesmoAviao_NaoPagaDuasVezes`
  - `ListPlayerAircraftAsync_AeronaveDestruida_Recusada`
  - `BuyMarketListingAsync_GravaPurchasePricePaid`

## Não testado
- Não testado no MSFS (captura de `_hullValueAtStart` no início do voo real e congelamento em `HandleTotalLossAsync` durante acidente do simulador).
- Não visto no app aberto (layout da nova linha de agravo em `HangarView.xaml`, confirmação de `BuyInsurance` com agravo e avisos em `MarketViewModel`).
- Migração SQL não foi executada contra cópia do `flightcareer.db` real do usuário (validada em banco SQLite temporário no teste `BancoAntigo_MigraColunasEBackfillSemSobrescreverNovoVooZeroZero`).

## Dúvidas e decisões para o revisor
- Em `MarketSimulationService.ProcessSimulationTicksAsync`, anúncios legados com `IsPlayerOwned == true` e `PlayerAircraftId == null` são preservados na limpeza inicial (para não quebrar testes existentes de reavaliação NPC em `MarketSimulationTickTests` e `AircraftValuationTests`), mas são removidos sem pagamento caso o sorteio de venda os atinja.
