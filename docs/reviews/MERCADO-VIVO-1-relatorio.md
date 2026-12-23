# MERCADO-VIVO-1 — Estoque por modelo, entradas aos poucos e anúncios coerentes

**Branch:** `feat/mercado-vivo-1` · **Data:** 2026-12-23

## Plano (antes de codar)
- Criar `src/FlightCareer.Infrastructure/Data/market_stock.json` com a calibração da § 4.1 (9 grupos, 46 modelos do `aircrafts.csv`).
- Criar `src/FlightCareer.Domain/Economy/MarketStockRules.cs` (seguindo `AircraftValuationRules`) e `src/FlightCareer.Domain/Economy/MarketStockModel.cs` (fórmulas puras das §§ 4.2 a 4.4).
- Adicionar `RulesVersion` em `MarketState.cs` e uma linha `ALTER TABLE MarketStates ADD COLUMN RulesVersion INTEGER NOT NULL DEFAULT 0;` em `AppDbContext.cs`.
- Atualizar `MarketSimulationService.cs` (`EnsureMarketInitializedAsync`, `ProcessSimulationTicksAsync` e `CreateProceduralListing`) preservando venda do piloto, localização e matrícula.
- Criar `MarketStockModelTests.cs` e `MarketStockSimulationTests.cs`, ajustar somente os 5 testes previstos em `MarketSimulationTickTests.cs`, atualizar CHANGELOG/sistema/HANDOFF e commitar na branch sem push.

## O que foi feito
- `src/FlightCareer.Infrastructure/Data/market_stock.json`: calibração dos parâmetros gerais (`rulesVersion = 1`, `minCorrection = 0.25`, `maxCorrection = 2.0`, `dealFactors`, `cheapRatio/fairRatio`, `minMarkup/maxMarkup`, `minPriceRatio = 0.82`, `staleFactor = 3.0`, `categoryFallback`) e dos 9 grupos com os 46 nomes exatos do `aircrafts.csv`.
- `src/FlightCareer.Domain/Economy/MarketStockRules.cs`: carga do JSON (`Default`, `LoadDefault`, `Load`, `LoadFromJson`, `CreateFallback`), validação com fallback e `Debug.WriteLine` (sem `catch {}` mudo) e `ResolveGroup(model, categoryBadge)`.
- `src/FlightCareer.Domain/Economy/MarketStockModel.cs`: lógica pura de `StockCorrection`, `ArrivalProbabilityPerHour`, `SaleProbabilityPerHour`, `ApplyPriceDrop` (piso `minPriceRatio`, sem subir quem já está abaixo), `StaleRemovalHours`, `SampleInitialStockCount`, `SampleInitialBackdateHours`, `SampleMarkupRatio`, `SamplePriceDropPercent` e `GenerateCoherentCondition`.
- `src/FlightCareer.Domain/Entities/MarketState.cs`: adicionada propriedade `public int RulesVersion { get; set; }`.
- `src/FlightCareer.Infrastructure/Persistence/AppDbContext.cs`: adicionada exatamente uma linha (`ALTER TABLE MarketStates ADD COLUMN RulesVersion INTEGER NOT NULL DEFAULT 0;`) após `CREATE TABLE IF NOT EXISTS MarketStates`.
- `src/FlightCareer.Infrastructure/Services/MarketSimulationService.cs`:
  - `EnsureMarketInitializedAsync`: inicializa ou refaz estoque NPC uma vez quando `MarketState.RulesVersion != _stockRules.RulesVersion`, preservando anúncios do piloto, vendidos e `LastTickUtc` quando já preenchido.
  - `ProcessSimulationTicksAsync`: mantém venda do piloto inalterada (8 / 2,5 / 0,3 % × `GetCategoryMultiplier` e 92 % líquido); NPC usa `SaleProbabilityPerHour`, queda com piso `minPriceRatio`, remoção por `StaleRemovalHours` e entradas graduais por modelo (no máximo 1/hora, `ListedAtUtc = tickUtc`, sem recuo). Removidas as constantes 90/95/110.
  - `CreateProceduralListing`: usa `MarketStockModel.GenerateCoherentCondition`, `SampleMarkupRatio`, `LocationICAO = null` e mantém `GeneratePrefix`, combustível, textos de histórico e `ProductionRange`.
- `src/FlightCareer.Tests/Economy/MarketStockModelTests.cs`: 7 testes puros (catálogo 46 modelos, fallback igual ao JSON, limites de correção, fallback de categoria, avião novo com 20 h, 10.000 sorteios de coerência e JSON inválido).
- `src/FlightCareer.Tests/Economy/MarketStockSimulationTests.cs`: 9 testes com SQLite e `VirtualClock` (`NoventaDias_EstoquePorGrupoPertoDoAlvo`, `Entradas_SaoGraduais`, `QuedaDePreco_NaoPassaDoPiso`, `CompraERevendaImediata_NaoDaLucro`, `VersaoNova_RefazEstoqueUmaVez`, `VersaoNova_AnunciosGanhamAeroportoEMatricula`, `VersaoNova_NaoAvancaLastTick`, `AviaoDoPiloto_ChanceDeVendaNaoMudou`, `BancoAntigo_GanhaRulesVersion`).
- `src/FlightCareer.Tests/Economy/MarketSimulationTickTests.cs`: ajustados somente os 5 testes previstos na § 5.3 (`UltimoTick_SobreviveAoReinicio`, `AppFechado30Dias_SimulaSo72h`, `EntradasGraduais_72h_NaoSaltaPara95`, `Encalhados_RemovidosPorStaleFactorDoGrupo`, `AnuncioGerado_AnoDentroDaFaixa`).
- Documentação: `docs/CHANGELOG.md`, `docs/sistemas/economia-dificuldade.md` e linha `B-36` de `docs/agents/HANDOFF.md`.

## Simulação de 90 dias (`NoventaDias_EstoquePorGrupoPertoDoAlvo`)
Execução com `MarketSimulationService` real e SQLite `:memory:` (10 sementes, 90 dias avançando 24 h por vez, 30 dias descartados e 60 medidos): **15,28 s**.

| Grupo | Modelos | Alvo | Média | Desvio |
|---|---:|---:|---:|---:|
| treino | 7 | 35,0 | 36,22 | +3,5% |
| desempenho | 9 | 24,3 | 24,34 | +0,2% |
| bimotor | 3 | 9,0 | 9,07 | +0,8% |
| turboelice | 8 | 14,0 | 13,94 | -0,5% |
| executivo | 3 | 6,0 | 5,68 | -5,4% |
| regional | 2 | 3,0 | 2,90 | -3,5% |
| corredor_unico | 4 | 4,0 | 3,87 | -3,2% |
| fuselagem_larga | 6 | 3,0 | 2,63 | -12,3% |
| raro | 4 | 0,4 | 0,42 | +6,2% |

- Total médio: **99,07** (faixa exigida: 90 a 106)
- Jatos (`executivo` + `corredor_unico` + `fuselagem_larga`): **12,3%** (faixa exigida: 9 a 17%)
- Menor disponibilidade em `treino`: **99,83%** (mínimo exigido: 98%)

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros; `FlightCareer.Tests` e `FlightCareer.TestPilot.Tests` 100 % — verificado abaixo.
- [x] `missions_golden.json` inalterado — verificado com `git diff`.
- [x] `NoventaDias_EstoquePorGrupoPertoDoAlvo` com 10 sementes dentro de todos os limites e < 60 s — 15,28 s, tabela acima.
- [x] Sem `new Random()`, `DateTime.Now`/`UtcNow` ou número de calibração solto no `MarketSimulationService`.
- [x] Tela não conferida no app; MSFS não participa desta tarefa.
- [x] `docs/CHANGELOG.md`, `docs/sistemas/economia-dificuldade.md` e linha `B-36` de `docs/agents/HANDOFF.md` atualizados.
- [x] Spec e plano não alterados; um commit na branch `feat/mercado-vivo-1`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: código 0, 0 erros (nenhum aviso novo nos arquivos criados/editados).
- `dotnet test src/FlightCareer.Tests --no-build`: **2379 aprovados, 0 falhas, 0 ignorados** (1 m 12 s). Novos: 7 em `MarketStockModelTests` e 9 em `MarketStockSimulationTests` (incluindo teoria com 2 casos).
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: **214 aprovados, 0 falhas, 0 ignorados** (56 s).

## Não testado
- A tela do Mercado não foi conferida no app WPF aberto (layout, lista após recriação do estoque e tempo de carregamento com banco real).
- MSFS não participa desta tarefa.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. Os valores de `market_stock.json` seguem exatamente a § 4.1 da spec e seguem como estimativas ajustáveis (especialmente o impacto no preço médio do C152/C172 no início da carreira, conforme nota da § 7 da spec).
