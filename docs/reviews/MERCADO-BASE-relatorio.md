# MERCADO-BASE — Mercado favorece o país da base inicial do piloto

**Branch:** `feat/mercado-vivo-1` · **Data:** 2026-12-23

## Plano (antes de codar)
- Adicionar bloco `countryShares` (`home: 0.40`, `continent: 0.20`, `world: 0.40`) em `src/FlightCareer.Infrastructure/Data/market_stock.json` (mantendo `rulesVersion = 1`) e validar/expor `MarketCountryShares` em `MarketStockRules.cs` (único local com os valores de fallback no código).
- Criar `src/FlightCareer.Domain/Economy/MarketCountryPicker.cs` com leitura de `country_continents.json` e sorteio em 3 grupos disjuntos (casa, mesmo continente sem casa, resto do mundo), redistribuição proporcional para grupos vazios e fallback para `registrations.Pick`.
- Atualizar `IMarketSimulationService.GetListingLocationsAsync(listings, string? pilotName = null)`, `MarketSimulationService` (`GetListingLocationsAsync` e `AssignNpcLocationsAsync`, resolvendo `Airport.Country` a partir de `Pilot.InitialBaseICAO` e preservando `CountryOfModel`) e a chamada em `MarketViewModel.LoadOffersAsync`.
- Criar `src/FlightCareer.Tests/Economy/MarketCountryPickerTests.cs` cobrindo os cenários estatísticos, de tabela e de integração SQLite da § 5, mantendo `MarketOfferDetailsTests` inalterado.
- Atualizar `docs/agents/TESTES-PENDENTES.md`, `docs/sistemas/economia-dificuldade.md`, `docs/plans/mercado-vivo.md`, `docs/CHANGELOG.md` e commitar em um único commit na branch `feat/mercado-vivo-1` sem push.

## O que foi feito
- `src/FlightCareer.Infrastructure/Data/market_stock.json`: adicionado `"countryShares": { "home": 0.40, "continent": 0.20, "world": 0.40 }` após `"staleFactor"`.
- `src/FlightCareer.Domain/Economy/MarketStockRules.cs`: adicionado record `MarketCountryShares(double Home, double Continent, double World)`, propriedade `CountryShares`, campo estático `DefaultCountryShares` (único lugar no código com as porcentagens de fallback), parâmetro opcional no construtor, DTO e validação em `LoadFromJson` (ausente, negativo, não finito ou soma `<= 0` → fallback com `Debug.WriteLine`).
- `src/FlightCareer.Domain/Economy/MarketCountryPicker.cs`: classe de domínio puro que carrega `country_continents.json` (sem `catch {}` silencioso), expõe `ContinentOf` e `Pick(available, baseCountry, registrations, shares, random)`. Trata `baseCountry` nulo/vazio delegando direto a `registrations.Pick` (mesma sequência de sorteios), particiona países disponíveis com peso > 0 em casa/continente/mundo, redistribui proporcionalmente quando um grupo está vazio, cai em `registrations.Pick` se só restarem grupos com parte zero e sorteia o país dentro do grupo pelos pesos atuais.
- `src/FlightCareer.Application/Interfaces/IMarketSimulationService.cs`: assinatura de `GetListingLocationsAsync` atualizada com `string? pilotName = null`.
- `src/FlightCareer.Infrastructure/Services/MarketSimulationService.cs`: alterados somente `GetListingLocationsAsync` e `AssignNpcLocationsAsync`. O país da base inicial é consultado uma única vez antes do laço via `Pilot.InitialBaseICAO` → `Airports.Country` (direto em `_context.Airports`, funcionando mesmo se a base for Tier 4, fora do simulador ou fora dos 57 países); `registrations.CountryOfModel` (ex.: `CAP-4` → `BR`) continua tendo precedência antes do `MarketCountryPicker`.
- `src/FlightCareer.UI/ViewModels/MarketViewModel.cs`: `LoadOffersAsync` passa `_currentPilotName` para `GetListingLocationsAsync`.
- `src/FlightCareer.Tests/Economy/MarketCountryPickerTests.cs`: 16 execuções de teste (14 `[Fact]` + 1 `[Theory]` com 2 casos): `BaseBrasil_40_20_40`, `BaseFranca_40_20_40`, `BaseForaDaLista_ContinenteEMundo`, `SemPistaNoPais_Redistribui`, `SoCasaDisponivel_SempreCasa`, `SemBase_IgualAoSorteioAtual` (`null` e `""`), `DentroDoGrupo_ValemOsPesos`, `Tabela_Cobre57Paises`, `ContinenteDesconhecido_SoMundo`, `GruposRestantesComParteZero_CaiNoSorteioAtual`, `CountryShares_JsonInvalidoOuNegativoOuSomaZero_UsaFallback` e 4 testes SQLite (`Anuncio_UsaBaseInicialENaoPosicaoAtual`, `Cap4_SoNoBrasil`, `OutroPiloto_NaoMudaAnuncioJaLocalizado`, `AnuncioDoPiloto_NaoMuda`).
- Documentação atualizada: `docs/agents/TESTES-PENDENTES.md`, `docs/sistemas/economia-dificuldade.md`, `docs/plans/mercado-vivo.md` e `docs/CHANGELOG.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros; `src/FlightCareer.Tests` e `src/FlightCareer.TestPilot.Tests` 100 % — verificado abaixo.
- [x] `missions_golden.json` igual — não alterado (`git status`/`git diff --stat`).
- [x] Nenhuma porcentagem no código fora do fallback — conferido via `Select-String`; apenas `DefaultCountryShares` em `MarketStockRules.cs`.
- [x] `docs/agents/TESTES-PENDENTES.md`, `docs/CHANGELOG.md`, `docs/sistemas/economia-dificuldade.md` e `docs/plans/mercado-vivo.md` atualizados.
- [x] O relatório diz o que não foi testado no app.
- [x] Arquivos fora do escopo (`AircraftRegistrations.cs`, `aircraft_registrations.json`, `AircraftReRegistration.cs`, `HangarView*`, banco, anúncios do piloto, regras de estoque/preço, `MarketOfferDetailsTests`) intocados.
- [x] Commit único `feat(economy): mercado favorece o país da base inicial (MERCADO-BASE)` na branch `feat/mercado-vivo-1` (sem push).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: código 0, **0 Error(s)**.
- `dotnet test src/FlightCareer.Tests --no-build`: **2408 aprovados, 0 falhas, 0 ignorados** (50 s).
- Filtro `MarketCountryPickerTests|MarketOfferDetailsTests`: **31 aprovados, 0 falhas, 0 ignorados** (3 s) — 16 novos em `MarketCountryPickerTests` e 15 em `MarketOfferDetailsTests` (inalterado).
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: **214 aprovados, 0 falhas, 0 ignorados** (38 s).

## Não testado
- Tela do Mercado no app WPF aberto (distribuição visual real dos anúncios ao abrir o Mercado para um piloto com base no Brasil/França e comportamento com múltiplos pilotos no banco real).
- MSFS não participa desta tarefa.

## Dúvidas e decisões para o revisor
- As proporções `countryShares` **40/20/40** (país da base / continente / resto do mundo) seguem como **proposta a confirmar com o usuário** (registrado em `docs/plans/mercado-vivo.md`).
- Regra de **vários pilotos no mesmo banco**: o mercado é único; vale a base inicial (`Pilot.InitialBaseICAO`) de quem abre o Mercado quando o anúncio recebe o aeroporto, sem alterar anúncios já localizados (registrado em `docs/plans/mercado-vivo.md` e `docs/sistemas/economia-dificuldade.md`).
