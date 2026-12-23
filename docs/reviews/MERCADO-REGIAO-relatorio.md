# MERCADO-REGIAO — Mais aviões no país da base, mínimo por categoria e filtro por região

**Branch:** feat/mercado-regiao · **Commit:** (neste commit) · **Data:** 2026-12-23

## Plano (antes de codar)
1. Atualizar `market_stock.json` e `MarketStockRules.cs` (`rulesVersion` = 2, `countryShares` 40/40/20, `targetPerModel` +50 %, novo campo `homeMinimum` 1 em todos e 0 em `raro`, fallback idêntico ao JSON, `Debug.WriteLine` só quando `homeMinimum` for negativo).
2. Criar classes puras no Domain: `MarketHomeMinimum.cs` (promoção aleatória via `IRandomSource` para cumprir o mínimo do grupo no país da base) e `MarketRegionFilter.cs` (`MarketRegion` e `Matches`, continente inclui a base).
3. Adicionar `Country` ao fim de `ListingLocation` e atualizar `AssignNpcLocationsAsync` em `MarketSimulationService.cs` para sortear todos os pendentes primeiro (inclusive vendidos), aplicar o mínimo contando ativos já localizados no país da base (uma consulta `AsNoTracking`) e respeitando `CountryOfModel` e pista mínima, e por fim sortear tier, aeroporto e matrícula.
4. Adicionar `Country` em `MarketOffer`, `RegionOptions` / `SelectedRegion` / `MarketRegionOption` em `MarketViewModel` e linha `REGIÃO:` alinhada com `ORDENAR:` + mensagem de lista vazia em `MarketView.xaml`.
5. Atualizar testes afetados pelos novos valores (sem afrouxar tolerâncias), criar `MarketHomeMinimumTests.cs` e `MarketRegionFilterTests.cs`, e atualizar `docs/sistemas/economia-dificuldade.md`, `docs/plans/mercado-vivo.md` e `docs/CHANGELOG.md`.

## O que foi feito
- `src/FlightCareer.Infrastructure/Data/market_stock.json`: `rulesVersion` 2, `countryShares` 0.40/0.40/0.20, `targetPerModel` +50 % (treino 7.5, desempenho 4.05, bimotor 4.5, turboelice 2.625, executivo 3, regional 2.25, corredor_unico 1.5, fuselagem_larga 0.75, raro 0.15) e `homeMinimum` (1 em todos, 0 em `raro`). `tierShares` 25/35/40 mantido.
- `src/FlightCareer.Domain/Economy/MarketStockRules.cs`: `DefaultCountryShares` 40/40/20, `MarketStockGroup` com `int HomeMinimum = 0` no fim, `MarketStockGroupDto.HomeMinimum` como `int?` (ausente usa fallback silenciosamente; negativo registra `Debug.WriteLine` e usa fallback; `0` explícito aceito) e `CreateFallback` atualizado com valores idênticos ao JSON.
- `src/FlightCareer.Domain/Economy/MarketHomeMinimum.cs`: classe pura com `HomeMinimumCandidate` e `SelectPromotions` usando `IRandomSource` para sortear ao acaso quais pendentes elegíveis vão para o país da base.
- `src/FlightCareer.Domain/Economy/MarketRegionFilter.cs`: enum `MarketRegion` (`All`, `HomeCountry`, `HomeContinent`) e `Matches` comparando país sem diferenciar maiúsculas; `HomeContinent` usa `MarketCountryPicker.Default.ContinentOf` e inclui o país da base mesmo se o continente for desconhecido.
- `src/FlightCareer.Application/DTOs/ListingLocation.cs`: adicionado `string Country` no fim do record.
- `src/FlightCareer.Infrastructure/Services/MarketSimulationService.cs`: `GetListingLocationsAsync` preenche `airport.Country` no `ListingLocation`; `AssignNpcLocationsAsync` sorteia o país de todos os pendentes primeiro (inclusive vendidos), consulta em uma única query `AsNoTracking` os anúncios NPC ativos já localizados no país da base, soma os pendentes ativos que já caíram na base, aplica `MarketHomeMinimum.SelectPromotions` apenas em pendentes ativos sem `CountryOfModel` e com pista compatível na base, e depois sorteia tier, aeroporto e matrícula com o país final.
- `src/FlightCareer.UI/Models/MarketOffer.cs`: adicionado `string? Country`.
- `src/FlightCareer.UI/ViewModels/MarketViewModel.cs`: adicionado `MarketRegionOption`, `RegionOptions` e `SelectedRegion` (padrão `All`, nulo tratado como `All`), rótulos `TODOS OS PAÍSES`, `SÓ <NOME DO PAÍS>` (pt-BR em maiúsculas via `AircraftRegistrations.Default.For(base)?.Name`, fallback `SÓ PAÍS DA BASE`) e `MEU CONTINENTE`. País da base lido de `Pilot.InitialBaseICAO` em `LoadOffersAsync`, preservando a região escolhida ao recarregar e atualizando o rótulo ao trocar de piloto. Filtro aplicado em `ApplyFilter` (junto com busca e categoria, inclusive vendidos).
- `src/FlightCareer.UI/Views/MarketView.xaml`: linha `REGIÃO:` logo acima de `ORDENAR:` com `Margin="0,0,0,6"` e `SharedSizeGroup="MarketFilterLabel"` para alinhar as duas colunas de rótulo; `ListBox` oculto e `TextBlock` `Nenhum avião à venda com esses filtros.` exibido via `DataTrigger` em `Offers.Count == 0`. Fontes só por recursos `Font*`.
- `src/FlightCareer.Tests/Economy/MarketCountryPickerTests.cs`: renomeados `BaseBrasil_40_40_20` e `BaseFranca_40_40_20`; ajustados `BaseForaDaLista_ContinenteEMundo` e `SemPistaNoPais_Redistribui` para 2/3 continente e 1/3 mundo.
- `src/FlightCareer.Tests/Economy/MarketStockModelTests.cs`: `Fallback_IgualAoJson` compara `HomeMinimum`; `Correcao_RespeitaLimites` usa `executivo` (`targetPerModel = 3`) para o ponto `1.0`; novo teste `HomeMinimum_JsonAusenteOuNegativo_UsaFallback`.
- `src/FlightCareer.Tests/Economy/MarketStockSimulationTests.cs`: `NoventaDias_EstoquePorGrupoPertoDoAlvo` ajustado para `135..159`; `VersaoNova_RefazEstoqueUmaVez` atualizado para os novos alvos (`treino` 7.5 e `corredor_unico` 1.5).
- `src/FlightCareer.Tests/Economy/MarketSimulationTickTests.cs`: `UltimoTick_SobreviveAoReinicio` atualizado para estoque inicial 7 de C172 (`(7 + 1) * 10` chamadas ao RNG).
- `src/FlightCareer.Tests/Economy/MarketHomeMinimumTests.cs`: 7 novos testes cobrindo seleção sem anúncio, já atendido, mínimo zero, distribuição ao acaso (1000 sementes, 4 candidatos, 20–30 %), SQLite com `countryShares` 0/0/1, pista mínima / modelo preso (CAP-4) e contagem de ativos já localizados (vs vendido).
- `src/FlightCareer.Tests/Economy/MarketRegionFilterTests.cs`: novos testes cobrindo `All`, `HomeCountry`, `HomeContinent` (incluindo base e continente desconhecido), nulos/vazios e maiúsculas/minúsculas.
- Documentação: `docs/sistemas/economia-dificuldade.md` (linhas 13–14), `docs/plans/mercado-vivo.md` e `docs/CHANGELOG.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros — verificado (`0 Error(s)`, sem avisos novos nos arquivos da tarefa).
- [x] `dotnet test src/FlightCareer.Tests` 100 % — verificado (`2465/2465` aprovados, 0 falhas).
- [x] `missions_golden.json` igual — não foi tocado (`git status`).
- [x] Não rodar simulações longas de mercado — não foram rodadas.
- [x] Relatório declara que a tela não foi conferida visualmente — seção "Não testado".
- [x] `docs/CHANGELOG.md` e `docs/plans/mercado-vivo.md` atualizados nos textos pedidos.
- [x] Um commit único na branch `feat/mercado-regiao` com a mensagem exata pedida (sem push).

## Build e testes
- `dotnet build src/FlightCareer.slnx`: 0 erros, 0 avisos novos nos arquivos alterados/criados (apenas avisos pré-existentes no projeto).
- `dotnet test src/FlightCareer.Tests`: 2465 aprovados, 0 falhas (1 m 2 s).
  - Na primeira execução, 1 teste novo falhou (`Anuncios_MinimoContaOsJaLocalizados`: `UNIQUE constraint failed: AircraftTypes.Id` por passar a propriedade de navegação `AircraftType = a321` após `ChangeTracker.Clear()`). Corrigido no teste passando apenas `AircraftTypeId = a321.Id`; reexecução completa passou 2465/2465.
  - Novos arquivos de teste: `MarketHomeMinimumTests` (7 testes), `MarketRegionFilterTests` (4 teorias / 22 casos) e `MarketStockModelTests.HomeMinimum_JsonAusenteOuNegativo_UsaFallback`.

## Não testado
- A tela do Mercado (`MarketView.xaml`) não foi conferida visualmente no aplicativo aberto (alinhamento dos rótulos `REGIÃO:` / `ORDENAR:`, troca dinâmica do rótulo do país da base, aparência do texto de lista vazia).
- O MSFS não participa desta tarefa.
- Simulações longas de mercado não foram rodadas (ficam para o revisor).

## Dúvidas e decisões para o revisor
- Dois testes adicionais que fixavam o `targetPerModel` antigo precisaram ser atualizados além dos listados explicitamente na spec (sem afrouxar nenhuma tolerância):
  - `MarketSimulationTickTests.UltimoTick_SobreviveAoReinicio`: com `treino.targetPerModel = 7.5` e amostra `0.5`, o estoque inicial de C172 passou de 5 para 7 (espera `(7 + 1) * 10 = 80` chamadas ao RNG em vez de `60`).
  - `MarketStockSimulationTests.VersaoNova_RefazEstoqueUmaVez`: com `C172SP G1000` (alvo 7.5 → 7 ou 8) e `A320neo` (alvo 1.5 → 1 ou 2), substituído o literal `7` por conferência da faixa de cada modelo + `1` anúncio do piloto, mantendo a igualdade exata após a segunda chamada.
- `MarketStockSimulationTests.NoventaDias_EstoquePorGrupoPertoDoAlvo` passou dentro da nova faixa `135..159` e de todas as verificações de grupo, jatos e disponibilidade de treino sem nenhuma alteração adicional.
- Sem dúvidas bloqueantes.
