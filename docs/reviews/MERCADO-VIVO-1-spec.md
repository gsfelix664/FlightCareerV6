# Spec MERCADO-VIVO-1 — Estoque por modelo, entradas aos poucos e anúncios coerentes

Plano, decisões e etapas seguintes: `docs/plans/mercado-vivo.md`.

**Base:** merge `3b7fb06` (MERCADO-MUNDO e UI-MERCADO já incluídos). Spec revista em 2026-12-23 contra esse código.

## 1. Objetivo

Trocar o sorteio igual entre modelos por um estoque médio próprio de cada modelo, com entradas hora a hora e anúncios em que horas, idade e estado combinam.

## 2. Fatos já levantados (não redescobrir)

Tudo em `src/FlightCareer.Infrastructure/Services/MarketSimulationService.cs`, salvo indicação (procure pelo nome do método):

- `EnsureMarketInitializedAsync`: sem anúncio ativo, cria 90 a 110 com modelo sorteado por igual.
- `ProcessSimulationTicksAsync`: roda só ao carregar a tela do Mercado (`MarketViewModel`), em horas reais inteiras, no máximo 72. Cada hora tem venda, queda de preço e reposição (menos de 95 → sorteia alvo de 95 a 110 e completa de uma vez).
- Venda: 8 % / 2,5 % / 0,3 % por hora, conforme `BaseMarketValue / AskingPrice` ≥ 1,15 / ≥ 0,95 / menor, vezes `GetCategoryMultiplier`.
- Queda de preço: a partir de 72 h, 3 a 7 %, até 3 vezes, 24 h entre elas. Remoção: 3 quedas e 360 h.
- `CreateProceduralListing`: horas de 120 a 9.500, estados e ano sorteados sem relação entre si; `ListedAtUtc` recuado de 1 a 119 h mesmo na reposição.
- **Localização e matrícula (MERCADO-MUNDO, pronto):** `CreateProceduralListing` deixa `LocationICAO` nulo e põe uma matrícula provisória (`GeneratePrefix`). Ao carregar a tela, `MarketViewModel` chama `EnsureMarketInitializedAsync` → `ProcessSimulationTicksAsync` → `GetListingLocationsAsync`, que passa os anúncios sem aeroporto por `AssignNpcLocationsAsync` (país por peso, pista para o modelo, matrícula do país). O avião comprado fica no aeroporto do anúncio.
- `BuyMarketListingAsync` passa estados e `TsmoHours` a `PartMigrationService.ProvisionPurchasedAircraft`, que usa 30 pontos de saúde por vida da peça. A fórmula do motor da § 4.4 segue a mesma proporção.
- TBO do jogo: 500 h pistão, 900 h turbina (não mudar).
- `AircraftValuationRules` (`Domain/Economy`) é o **padrão a copiar** para carregar JSON: `Default`, `Load(directory)`, `LoadFromJson`, `CreateFallback`. Dele vem também `ProductionRange`.
- `InstantSaleRate` = 0,80. As quedas de preço podem levar um anúncio abaixo disso: compra e revenda imediata dão lucro. A § 4.3 fecha essa brecha.
- O catálogo tem 46 modelos (`Infrastructure/CSV/aircrafts.csv`).
- Banco: coluna nova vai na entidade **e** em `EnsureSchemaUpdatedAsync` (`AGENTS.md` § 6; `docs/sistemas/banco.md`).

## 3. Arquivos

**Criar**
- `src/FlightCareer.Infrastructure/Data/market_stock.json`: calibração (§ 4.1). O `csproj` já copia `Data\*.json`.
- `src/FlightCareer.Domain/Economy/MarketStockRules.cs`: leitura e fallback.
- `src/FlightCareer.Domain/Economy/MarketStockModel.cs`: fórmulas puras (§§ 4.2 a 4.4), sem EF.
- `src/FlightCareer.Tests/Economy/MarketStockModelTests.cs` e `MarketStockSimulationTests.cs`.

**Mexer**
- `MarketSimulationService.cs`: os três métodos citados na § 2. Remover as constantes de 90/95/110.
- `MarketState.cs`: `public int RulesVersion { get; set; }`.
- `AppDbContext.cs` (**arquivo quente**): uma linha só, **depois** do `CREATE TABLE IF NOT EXISTS MarketStates`: `"ALTER TABLE MarketStates ADD COLUMN RulesVersion INTEGER NOT NULL DEFAULT 0;"`.
- `MarketSimulationTickTests.cs`: só os testes listados na § 5.3.

**Fora do escopo**
- Venda do avião do piloto: chances atuais (8 / 2,5 / 0,3 % × `GetCategoryMultiplier`), corretagem de 8 % e pagamento **não mudam**.
- `AircraftValuation`, `aircraft_valuation.json`, `BuyMarketListingAsync`, `ReevaluateActiveNpcListingsAsync`, `MarketCategoryClassifier`, telas e ViewModels.
- Matrícula e localização: `AssignNpcLocationsAsync`, `GetListingLocationsAsync`, `GeneratePrefix`, `AircraftRegistrations`, `AircraftReRegistration` e `aircraft_registrations.json` **não mudam**. Todo anúncio novo (estoque inicial, troca de versão e entradas) nasce com `LocationICAO` nulo, para passar por `AssignNpcLocationsAsync`. Não atribua aeroporto nem matrícula em outro lugar.
- `HangarView` e `HangarViewModel`: outra tarefa (HANGAR-UX) está mexendo neles.
- Demanda, concorrência, eventos, tipos de vendedor (etapas 2 e 3).
- Relógio: continua o tempo real (`IClock`), com o limite de 72 h.

## 4. Contrato

### 4.1 `market_stock.json`

Campos gerais:

| Campo | Valor | Uso |
|---|---|---|
| `rulesVersion` | 1 | Mudou → o estoque do mercado é refeito uma vez (§ 4.5) |
| `minCorrection` / `maxCorrection` | 0,25 / 2,0 | Limites da correção de estoque |
| `dealFactors` | `cheap` 3,0 · `fair` 1,0 · `expensive` 0,35 | Multiplicam a chance de venda |
| `cheapRatio` / `fairRatio` | 1,15 / 0,95 | Limites atuais de valor ÷ preço |
| `minMarkup` / `maxMarkup` | 0,82 / 1,25 | Faixa atual do preço pedido |
| `minPriceRatio` | 0,82 | Piso do preço sobre `BaseMarketValue` após quedas |
| `staleFactor` | 3,0 | Remove após `saleDays` × este valor, com 3 quedas |

Grupos (`groups`), estimativas a confirmar no uso:

| `id` | `targetPerModel` | `saleDays` | `annualHours` | `maxAirframeHours` |
|---|---|---|---|---|
| `treino` | 5 | 4 | 300 | 15.000 |
| `desempenho` | 2,7 | 5 | 120 | 8.000 |
| `bimotor` | 3 | 6 | 150 | 12.000 |
| `turboelice` | 1,75 | 7 | 400 | 25.000 |
| `executivo` | 2 | 10 | 350 | 20.000 |
| `regional` | 1,5 | 12 | 2.000 | 60.000 |
| `corredor_unico` | 1 | 12 | 3.000 | 90.000 |
| `fuselagem_larga` | 0,5 | 15 | 4.000 | 110.000 |
| `raro` | 0,1 | 20 | 800 | 40.000 |

Modelos de cada grupo (`models`, nome exato do CSV, comparação sem diferenciar maiúsculas):

- `treino` (7): Cessna C152, C172SP G1000, Piper PA28-236 Dakota, Robin DR400, Piper J-3 Cub, CAP-4, Flight Design CT
- `desempenho` (9): Cirrus SR22, C400 Corvalis, Beechcraft Bonanza, Beechcraft Bonanza V35, Beechcraft Bonanza G36, Diamond DA40NG, Cessna 207T Stationair, NXCub, Cessna 188 AGTruck
- `bimotor` (3): Beechcraft Baron G58, Diamond DA62, Cessna 404 Titan
- `turboelice` (8): C208B, Asobo TBM 930, PC-12 NGX, Beechcraft King Air, Beechcraft King Air 250, Beechcraft King Air C90GTx, DHC-6-300 Twin, Cessna 408 SkyCourier
- `executivo` (3): Cessna Citation CJ4, Pilatus PC-24, Cessna Citation Longitude
- `regional` (2): ATR 42-600, ATR 72-600
- `corredor_unico` (4): A320neo, A321, Airbus A321LR, 737 Max 8
- `fuselagem_larga` (6): A310, A330-200, Airbus A330-300, Boeing 747-400, 747-8i, Boeing 787-10 Dreamliner
- `raro` (4): A330-BelugaXL, A400M, Boeing 747-400 Global Supertanker, ES30

Modelo fora da lista usa `categoryFallback`, pelo `CategoryBadge`: Monomotor Pistão e STOL → `desempenho`; Bimotor Pistão → `bimotor`; Turboélice → `turboelice`; Jato → `executivo`; outro → `desempenho`.

`CreateFallback()` traz os mesmos valores do JSON. Valor inválido (negativo, `saleDays` ≤ 0, `minCorrection` > `maxCorrection`) → usa o do fallback e registra com `Debug.WriteLine`.

### 4.2 Entradas (por modelo, a cada hora)

`n` = anúncios ativos **de NPC** daquele modelo após vendas e remoções da hora; anúncios do piloto não contam.

```
correcao = clamp(1 + (alvo − n) / max(alvo, 1), minCorrection, maxCorrection)
taxa/h   = alvo / (saleDays × 24) × correcao
p        = 1 − e^(−taxa)
```

Um sorteio por modelo por hora: no máximo uma entrada. Alvo 0 nunca gera anúncio. O anúncio novo nasce com `ListedAtUtc = tickUtc`, sem recuo. Não existe mais mínimo nem máximo total.

### 4.3 Saídas e preço (só NPC)

- **Venda por hora:** `p = 1 − e^(−fator / (saleDays × 24))`, com `fator` de `dealFactors`. `GetCategoryMultiplier` passa a valer só para o avião do piloto.
- **Queda de preço:** regra atual, mais o piso `AskingPrice ≥ BaseMarketValue × minPriceRatio`. Queda limitada pelo piso conta como queda. Anúncio que já está abaixo do piso não sobe.
- **Remoção:** 3 quedas e idade ≥ `saleDays × 24 × staleFactor` (substitui as 360 h).
- Ordem na hora: vendas → quedas e remoções → entradas.

### 4.4 Anúncio coerente

`U(a, b)` = sorteio uniforme por `IRandomSource`; `idade` = ano de referência − ano de fabricação, mínimo 0.

```
horas   = clamp(min(idade, 30) × annualHours × U(0,5; 1,5), 20, maxAirframeHours)
TSMO    = min(horas, U(0, 1) × TBO)
motor   = 100 − 30 × TSMO/TBO − U(0, 30)
célula  = 100 − 35 × horas/maxAirframeHours − U(0, 15)
aviônica= 100 − min(30, idade) − U(0, 20)
pneus   = U(35, 100)          (item de troca: independe da idade)
```

Estados arredondados a inteiro. Ano (`ProductionRange`), combustível, preço pedido e textos de histórico estrutural seguem como hoje.

### 4.5 Estoque inicial e mercado que já existe

Em `EnsureMarketInitializedAsync`, gerar o estoque se não houver anúncio ativo de NPC **ou** se `MarketState.RulesVersion` for diferente de `rulesVersion`:

1. Na troca de versão, remover só os anúncios ativos de NPC. Os do piloto e os vendidos recentes ficam.
2. Por modelo: `floor(alvo)` anúncios, mais um com chance igual à parte fracionária.
3. `ListedAtUtc` = agora − `U(0, saleDays × 24)` horas.
4. Gravar `RulesVersion`. Preencher `LastTickUtc` só se estiver nulo, para não engolir horas de venda do avião do piloto.

Tudo numa única gravação. Chamada repetida não muda nada. Os anúncios nascem sem `LocationICAO`; o aeroporto vem no `GetListingLocationsAsync` da mesma abertura da tela.

## 5. Testes

### 5.1 `MarketStockModelTests` (puros)
- `Catalogo_TodoModeloDoCsvEmUmGrupoSo`: 46 modelos, nenhum repetido, nenhum nome do JSON fora do CSV.
- `Fallback_IgualAoJson`: `CreateFallback()` tem os mesmos valores do arquivo.
- `Correcao_RespeitaLimites`: treino com 0 → 2,0; no alvo → 1,0; com 20 → 0,25.
- `ModeloForaDaLista_UsaCategoria`: um jato desconhecido → `executivo`.
- `Coerencia_AviaoNovoTemPoucasHoras`: idade 0 → 20 h em qualquer grupo.
- `Coerencia_LimitesValidos`: 10.000 sorteios com semente fixa: horas entre 20 e o máximo, `TSMO` ≤ horas e ≤ TBO, estados entre 0 e 100.

### 5.2 `MarketStockSimulationTests` (SQLite, `VirtualClock`, semente fixa)
- `NoventaDias_EstoquePorGrupoPertoDoAlvo`: catálogo completo, avançando de 24 em 24 h; descartar 30 dias e medir 60. Critérios na § 6.3.
- `Entradas_SaoGraduais`: mercado vazio de NPC e 1 h processada → no máximo 1 anúncio novo por modelo, todos com `ListedAtUtc` = hora do tick.
- `QuedaDePreco_NaoPassaDoPiso`: anúncio a 0,83 do valor, com 72 h → fica em 0,82 ou mais.
- `CompraERevendaImediata_NaoDaLucro`: nenhum NPC ativo com `AskingPrice` ≤ `InstantSaleNet(BaseMarketValue)`.
- `VersaoNova_RefazEstoqueUmaVez`: banco com 44 jatos de NPC, 1 anúncio do piloto e 1 vendido → o do piloto e o vendido ficam; segunda chamada mantém os mesmos Ids.
- `VersaoNova_AnunciosGanhamAeroportoEMatricula`: banco com aeroportos de 2 países cadastrados em `aircraft_registrations.json`; após `EnsureMarketInitializedAsync`, `ProcessSimulationTicksAsync` (com 1 h ou mais) e `GetListingLocationsAsync(GetActiveListingsAsync())`, todo NPC ativo tem `LocationICAO` e matrícula que casa com o país do aeroporto (`RegistrationCountry.Matches`).
- `VersaoNova_NaoAvancaLastTick`: `LastTickUtc` de 10 h atrás continua igual após a inicialização.
- `AviaoDoPiloto_ChanceDeVendaNaoMudou`: C172 a preço justo vende com sorteio logo abaixo de 0,0325 e não vende logo acima.
- `BancoAntigo_GanhaRulesVersion`: tabela `MarketStates` sem a coluna → `EnsureSchemaUpdatedAsync` duas vezes, sem erro e com valor 0.

### 5.3 Testes existentes que mudam (`MarketSimulationTickTests`)
- `UltimoTick_SobreviveAoReinicio` e `AppFechado30Dias_SimulaSo72h`: contam chamadas do sorteio. Somar 1 por modelo por hora e ajustar o estoque inicial; a intenção (10 h e 72 h processadas) fica.
- `Reposicao_72h_FicaEntre95e110` e `Encalhados_RemovidosNaoContam_ReposicaoChegaA95`: a regra acabou. Substituir por entradas graduais e por remoção com `staleFactor`.
- `AnuncioGerado_AnoDentroDaFaixa`: o A330-BelugaXL tem alvo 0,1 e quase nunca gera anúncio no estoque inicial. Trocar por `A321` (faixa fechada, 1994 a 2021, alvo 1).
- `MarketOfferDetailsTests` não muda.
- Os demais devem passar **sem alteração**. Se algum quebrar, pare e relate.

## 6. Critérios de aceite

1. `dotnet build src/FlightCareer.slnx` com 0 erros; `dotnet test src/FlightCareer.Tests` e `src/FlightCareer.TestPilot.Tests` 100 %.
2. `missions_golden.json`: **deve ficar igual**.
3. `NoventaDias_...`, média de pelo menos 10 sementes: total de 90 a 106; jatos (`executivo` + `corredor_unico` + `fuselagem_larga`) de 9 a 17 %; `treino`, `desempenho`, `bimotor` e `turboelice` a até 15 % do alvo do grupo; cada modelo de `treino` com oferta em pelo menos 98 % dos dias. Colar a tabela por grupo no relatório.
4. O teste da § 6.3 roda em menos de 60 s. Se passar disso, exercite as fórmulas puras em memória e deixe uma semente com SQLite.
5. Sem `new Random()`, `DateTime.Now`/`UtcNow` ou número de calibração solto no serviço.
6. O relatório diz que a tela não foi conferida no app. O MSFS não participa desta tarefa.
7. `docs/CHANGELOG.md` (`## AAAA-MM-DD - Mercado vivo, etapa 1 (MERCADO-VIVO-1) (Gemini)`), `docs/sistemas/economia-dificuldade.md` (item do mercado de usados) e linha B-36 do `HANDOFF.md`, que ainda manda conferir "95 a 110 ativos".
8. Não alterar esta spec nem o plano. Um commit: `feat(economy): estoque por modelo e anúncios coerentes no mercado (MERCADO-VIVO-1)`.

## 7. Referência: simulação da calibração (2026-12-23)

Protótipo fora do repositório, em Python: 30 sementes, 120 dias, 30 descartados, com as regras das §§ 4.2 e 4.3.

| Medida | Resultado |
|---|---|
| Total de anúncios | média 97,9; 98 % dos dias entre 82 e 115; extremos 77 e 121 |
| Jatos | 12,4 % (hoje, 43 % no banco do usuário) |
| Movimento | cerca de 18 entradas e 18 saídas por dia |
| Dias sem oferta, por modelo de treino | 0,04 % |

Média por grupo: treino 35,7 · desempenho 24,4 · bimotor 9,0 · turboélice 13,6 · executivo 5,7 · regional 2,7 · corredor único 3,8 · fuselagem larga 2,7 · raro 0,3.

**Efeito no preço:** o fator médio de estado, 0,71 hoje, iria a cerca de 0,67 no C152, 0,74 nos monomotores de desempenho, 0,76 nos turboélices e 0,77 nos jatos de corredor único. Não inclui o bônus de motor ≥ 95. O revisor confere se o C152 e o C172 continuam compráveis no início da carreira.
