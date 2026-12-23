# Spec MERCADO-BASE — Mercado favorece o país da base inicial do piloto

Segunda parte da branch `feat/mercado-vivo-1`, depois da MERCADO-VIVO-1. Sistema: `docs/sistemas/economia-dificuldade.md`.

## 1. Objetivo
Sortear o país de cada anúncio com preferência pelo país da base inicial do piloto, depois pelo continente, depois pelo resto do mundo.

## 2. Fatos já levantados
- Pedido do usuário (2026-12-23): "se a base inicial do jogador for brasil, saia mais aeronaves brasileiras e o resto espalhada pelo mundo". As porcentagens 40/20/40 são **proposta a confirmar**.
- `MarketSimulationService.AssignNpcLocationsAsync` sorteia o país com `AircraftRegistrations.Pick(available, random)`; `available` já são só os países com pista para o modelo. É chamado por `GetListingLocationsAsync`, que `MarketViewModel.LoadOffersAsync` chama ao abrir a tela (`_currentPilotName` está à mão).
- `Pilot.InitialBaseICAO` é a base inicial; `Airport.Country` é o código ISO. `Pilot.CurrentAirportICAO` **não** serve.
- `registrations.CountryOfModel` (CAP-4 → BR) vem antes de tudo e continua assim.
- `Airport` não guarda o continente. Use a tabela pronta `src/FlightCareer.Infrastructure/Data/country_continents.json`, que o revisor já deixou commitado nesta branch (gerado da coluna `continent` do `airports.csv`).
- A MERCADO-VIVO-1 refaz os anúncios de NPC uma vez na troca de `rulesVersion`; `rulesVersion` continua 1 (nada disso foi publicado ainda).

## 3. Arquivos
- Criar: `src/FlightCareer.Domain/Economy/MarketCountryPicker.cs` (lógica pura e leitura de `country_continents.json`), `src/FlightCareer.Tests/Economy/MarketCountryPickerTests.cs`.
- Mexer: `market_stock.json` e `MarketStockRules.cs` (bloco `countryShares`), `MarketSimulationService.cs` (só `GetListingLocationsAsync` e `AssignNpcLocationsAsync`), `IMarketSimulationService.cs`, `MarketViewModel.cs` (só o argumento novo na chamada).
- **Fora do escopo:** `AircraftRegistrations.cs`, `aircraft_registrations.json`, `AircraftReRegistration.cs` (outra branch está mexendo neles), `HangarView`, `HangarViewModel`, banco de dados, anúncios do piloto, regras de estoque e preço da parte 1.

## 4. Contrato
- `market_stock.json`: `"countryShares": { "home": 0.40, "continent": 0.20, "world": 0.40 }`. Negativo ou soma zero → fallback com os mesmos valores.
- `GetListingLocationsAsync(listings, string? pilotName = null)`. Base = país do aeroporto `InitialBaseICAO` do piloto com esse nome.
- `MarketCountryPicker.Pick(available, baseCountry, registrations, shares, random)`:
  1. `baseCountry` nulo ou vazio → `registrations.Pick(available, random)`, igual a hoje, com os mesmos sorteios.
  2. Grupos disjuntos entre os disponíveis com peso > 0: casa (= país da base), continente (mesmo continente, sem o da base), mundo (os demais).
  3. Grupo vazio sai, e a parte dele se divide entre os outros na proporção das partes deles. Se só restarem grupos com parte zero, cair no item 1.
  4. Um sorteio escolhe o grupo; `registrations.Pick(grupo, random)` escolhe o país pelos pesos atuais.
- País da base fora dos 57: grupo casa vazio, sobra continente e mundo (1/3 e 2/3). Continente desconhecido: só mundo.
- **Vários pilotos no mesmo banco:** o mercado é um só. Vale a base do piloto que está com o Mercado aberto quando o anúncio recebe o aeroporto. Anúncio que já tem aeroporto nunca muda. Registrar no plano e em `docs/sistemas/economia-dificuldade.md`.

## 5. Testes (`IRandomSource` com semente fixa ou valores dados)
- `BaseBrasil_40_20_40`: todos os países disponíveis, 20.000 sorteios → BR 40 %, América do Sul sem BR 20 %, resto 40 %, tolerância de 1,5 ponto.
- `BaseFranca_...`: mesma conta para FR e Europa.
- `BaseForaDaLista_ContinenteEMundo`: base `CU` → 1/3 América do Norte (US, CA, MX...), 2/3 resto; nunca `CU`.
- `SemPistaNoPais_Redistribui`: BR fora dos disponíveis → 1/3 e 2/3.
- `SoCasaDisponivel_SempreCasa` e `SemBase_IgualAoSorteioAtual` (mesma semente, mesma sequência de `registrations.Pick`).
- `DentroDoGrupo_ValemOsPesos`: base BR, grupo continente → AR cerca de 3 vezes BO.
- `Tabela_Cobre57Paises`: todo país de `AircraftRegistrations.Default` tem continente.
- SQLite: `Anuncio_UsaBaseInicialENaoPosicaoAtual` (base no Brasil, piloto nos EUA; sorteio 0,0 → anúncio no Brasil); `Cap4_SoNoBrasil` com base na França; `OutroPiloto_NaoMudaAnuncioJaLocalizado`; `AnuncioDoPiloto_NaoMuda`.
- `MarketOfferDetailsTests` passa sem alteração.

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` com 0 erros; `src/FlightCareer.Tests` e `src/FlightCareer.TestPilot.Tests` 100 %.
2. `missions_golden.json` igual.
3. Nenhuma porcentagem no código fora do fallback.
4. `docs/agents/TESTES-PENDENTES.md` (item do Mercado), `docs/CHANGELOG.md` (`## 2026-12-23 - Mercado pela base inicial do piloto (MERCADO-BASE) (Gemini)`), `docs/sistemas/economia-dificuldade.md` e linha em `docs/plans/mercado-vivo.md` › Decisões (40/20/40 como proposta a confirmar; regra de vários pilotos).
5. O relatório diz o que não foi testado no app.
6. Um commit: `feat(economy): mercado favorece o país da base inicial (MERCADO-BASE)`.
