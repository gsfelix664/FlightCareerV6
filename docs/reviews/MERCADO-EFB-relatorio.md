# MERCADO-EFB — Mercado de aeronaves no estilo EFB

**Branch:** `feat/mercado-efb` · **Data:** 2026-11-30

## Plano (antes de codar)
- Criar `MarketDisplayMath` em `Domain/Economy/` (`ConditionLevel` e `MarginVsBluebook`) com testes em `Tests/Economy/MarketDisplayMathTests.cs`.
- Criar o controle `ConditionBars` em `UI/Views/Controls/` (4 barras segmentadas por nível 0–4).
- Acrescentar somente propriedades de exibição em `MarketOffer`, `PlayerAircraftSaleItem` e `MarketViewModel` (mais carga inicial da frota em `InitializeAsync` e resolução do `SelectedOfferBlueprint`).
- Reescrever `MarketView.xaml` (paleta/estilos locais `Mk*`, aba Comprar em 3 colunas `26* | 44* | 30*` com `AircraftDiagram` e aba Vender em grade responsiva via `SizeChanged` em `MarketView.xaml.cs`), preservando todas as funções e fluxos atuais.
- Verificar build, testes, inventário completo (§ 2.1) e capturas reais em carreira de teste (SQLite temporário) a 1280 px e 1920 px com auditoria de bindings WPF.

## O que foi feito
- `src/FlightCareer.Domain/Economy/MarketDisplayMath.cs`: classe estática pura com `ConditionLevel(double)` (retornando `1` para `< 20` incluindo `<= 0`, `2` para `< 40`, `3` para `< 80`, `4` para `>= 80`) e `MarginVsBluebook(double bluebook, double price)`.
- `src/FlightCareer.Tests/Economy/MarketDisplayMathTests.cs`: 12 casos xUnit (`ConditionLevel_Faixas` com 9 valores de entrada, `MarginVsBluebook_AbaixoPositivo`, `MarginVsBluebook_AcimaNegativo`, `MarginVsBluebook_BluebookZero_Zero`).
- `src/FlightCareer.UI/Views/Controls/ConditionBars.xaml(.cs)`: controle WPF de 4 segmentos (`Level`, `SegmentWidth` padrão `10`, `SegmentHeight` padrão `12`) com brushes congelados (`#2ECC71`, `#A3E635`, `#F1C40F`, `#E74C3C` e inativo `#1E293B`).
- `src/FlightCareer.UI/Models/MarketOffer.cs`: adicionadas propriedades `*Level`, `AverageLevel`, `BluebookMarginText`, `BluebookMarginColor` e `SoldAtLocalText` (com `DateTime.SpecifyKind(..., DateTimeKind.Utc).ToLocalTime()`).
- `src/FlightCareer.UI/Models/PlayerAircraftSaleItem.cs`: adicionadas propriedades `*Level` e `AverageLevel`.
- `src/FlightCareer.UI/ViewModels/MarketViewModel.cs`: injetado `ComponentCatalog` (já registrado como singleton em `App.xaml.cs`), adicionada chamada incondicional a `LoadPlayerAircraftsForSaleAsync()` no `InitializeAsync`, e adicionadas propriedades de exibição (`BalanceAfterPurchase`, `BalanceAfterPurchaseText`, `IsBalanceAfterPurchaseNegative`, `FleetTotalValue`, `ActiveListingsCount`, `SelectedOfferBlueprint` via `HangarBlueprints.Default`) e notificações em `OnSelectedOfferChanged`, `OnUserBalanceChanged` e `OnPlayerAircraftsForSaleChanged`. Nenhum método de regra ou comando existente foi alterado.
- `src/FlightCareer.UI/Views/MarketView.xaml.cs`: ajustada a grade da aba Vender via evento `SizeChanged` (e `Loaded`) atualizando a `DependencyProperty` `SellGridColumns` (`1` abaixo de 900 px, `2` até 1500 px, `3` acima).
- `src/FlightCareer.UI/Views/MarketView.xaml`: reescrita completa no estilo EFB com recursos locais `Mk*` (copiados de `HangarView.xaml`), cabeçalho unificado, aba Comprar em 3 colunas com `MkGridSplitter` + `AircraftDiagram` (`Groups` nulo) + `ConditionBars` + fechamento financeiro e botão de compra fixo no rodapé, e aba Vender com faixa de patrimônio/anúncios e grade de cartões da frota.
- `docs/CHANGELOG.md` e `docs/sistemas/economia-dificuldade.md`: atualizados conforme critérios.

## Conferência do inventário (§ 2.1)

| Hoje | Novo lugar | Conferido |
|---|---|---|
| Título "Mercado de Aeronaves", "{n} ofertas no mercado", texto descritivo | Cabeçalho (§ 4.1) | ✓ |
| "SALDO DA EMPRESA" (`UserBalance`) | Cabeçalho, à direita, "SALDO DISPONÍVEL" | ✓ |
| Abas "Mercado de usados (comprar)" / "Meus anúncios / vender aeronave" (`SelectTabCommand` 0/1) | Cabeçalho, abas segmentadas com contagem | ✓ |
| 5 chips de categoria (`SetCategoryFilterCommand`: TODAS, MONOMOTOR, BIMOTOR, TURBOÉLICE, ATÉ $100K) | Coluna esquerda, pílulas compactas | ✓ |
| Busca (`SearchText`) e "ORDENAR" (`SortOptions`/`SelectedSortOption`) | Coluna esquerda, abaixo das pílulas | ✓ |
| Lista `Offers` / `SelectedOffer` (ListBox) | Coluna esquerda, cartões de 4 linhas | ✓ |
| Cartão: modelo, matrícula, `CategoryBadge`, `DealBadge` (+ tooltip), `PriceDropPercentage` (`HasPriceDrop`), "🔒 VENDIDO" + aparência (`IsSold`), `SalePrice`, ano, TTAF, `FuelAmount` GAL, `GeneralState` (`StateColor`), seleção | Cartão da esquerda (§ 4.2) | ✓ |
| Estado vazio "Nenhuma aeronave selecionada" | Centro + direita, quando `SelectedOffer` nulo | ✓ |
| Identificação: ícone, modelo, matrícula, "Fabricação {ano}", selo `GeneralState` | Centro, cabeçalho do dossiê | ✓ |
| Relatório de inspeção: 4 subsistemas com `*ConditionText`/`*ConditionColor`, notas TTAF + `StructuralIncidentHistory`, TSMO / TBO, 2 textos fixos de pneus e aviônicos | Centro, "Relatório de inspeção pré-compra" (4 barras segmentadas; % no tooltip) | ✓ |
| "Avaliação de mercado & garimpo": `DealBadge`, "Valor justo Bluebook" (`BaseMarketValue`), "PREÇO PEDIDO" (`SalePrice`) | Direita, "Avaliação de mercado & garimpo" | ✓ |
| "Revisão estimada pós-compra" (`EstimatedPostBuyCost`) + texto | Centro, fim do relatório de inspeção | ✓ |
| "Especificações do fabricante" (8 métricas) | Centro, grade 4 × 2 | ✓ |
| Botão comprar (`BuyCommand`, `BuyButtonText`, ícone, cores habilitado/desabilitado/vendido) | Direita, rodapé fixo | ✓ |
| Vender: faixa "Corretora aeronáutica • desinvestimento de frota" + texto + "{n} aeronaves na frota" | Aba Vender, faixa do topo | ✓ |
| Vender: estado vazio "Nenhuma aeronave disponível no hangar" | Aba Vender, igual | ✓ |
| Vender, por avião: modelo, matrícula, "🟢 ANUNCIADA", ano, base, TTAF, `GeneralState`, 4 subsistemas, Bluebook, corretagem 8 %, líquido, "Crédito imediato no caixa" | Cartão da grade (§ 4.5) | ✓ |
| Vender, anúncio ativo: "Oferta ativa no mercado vivo", "Aguardando compradores…", `AskingPrice`, "Cancelar anúncio" (`CancelListingCommand`, `{Binding}`) | Cartão, caixa "Mercado aberto" | ✓ |
| Vender, sem anúncio: "Anunciar no mercado vivo ($ `GrossValue`)" (`ListOnMarketCommand`, `{Binding}`) | Cartão, caixa "Mercado aberto" | ✓ |
| "Liquidação imediata (corretora −8 %)" (`SellAircraftCommand`, `{Binding Aircraft}`) | Cartão, caixa "Venda imediata" | ✓ |

## Capturas de tela (carreira de teste em SQLite temporário)
Geradas via harness temporário (removido antes do commit) sem tocar no banco do usuário, com **0 warnings/errors de data binding** (`PresentationTraceSources.DataBindingSource`):

- Aba Comprar (normal, 1280×800): ![Comprar normal 1280](capturas/MERCADO-EFB/comprar-normal-1280.png)
- Aba Comprar (redução de preço, 1280×800): ![Comprar desconto 1280](capturas/MERCADO-EFB/comprar-desconto-1280.png)
- Aba Comprar (vendido, 1280×800): ![Comprar vendido 1280](capturas/MERCADO-EFB/comprar-vendido-1280.png)
- Aba Vender (2 colunas, com e sem anúncio ativo, 1280×800): ![Vender 1280](capturas/MERCADO-EFB/vender-1280.png)
- Aba Comprar (tela cheia, 1920×1080): ![Comprar normal 1920](capturas/MERCADO-EFB/comprar-normal-1920.png)
- Aba Vender (3 colunas, com e sem anúncio ativo, 1920×1080): ![Vender 1920](capturas/MERCADO-EFB/vender-1920.png)

## Critérios de aceite
- [x] 1. `dotnet build src/FlightCareer.slnx` com 0 erros; `dotnet test src/FlightCareer.Tests` 100 % (1.626/1.626, sendo 12 novos em `MarketDisplayMathTests`).
- [x] 2. `missions_golden.json` inalterado (`git diff` vazio).
- [x] 3. `git diff` de `MarketViewModel.cs` apenas acrescenta construtor (`ComponentCatalog`), propriedades de exibição e chamada a `LoadPlayerAircraftsForSaleAsync()` em `InitializeAsync`; `MarketSimulationService` e `MarketConditionHelper` sem diff.
- [x] 4. Tabela § 2.1 conferida linha a linha (acima) + 6 capturas em 1280 px e 1920 px com carreira de teste em SQLite temporário (sem usar o banco do usuário).
- [x] 5. Seção "Não testado" documenta o escopo não executado no app interativo e independência do MSFS.
- [x] 6. `docs/CHANGELOG.md` e `docs/sistemas/economia-dificuldade.md` atualizados.
- [x] 7. Commit único `feat(mercado): tela do mercado no estilo EFB (MERCADO-EFB)` contendo apenas os arquivos da tarefa.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos nos arquivos da tarefa (saída incremental limpa).
- `dotnet test src/FlightCareer.Tests --no-build`: 1.626 aprovados, 0 falhas, 0 pulados (novos: 12 casos em `MarketDisplayMathTests` — `ConditionLevel_Faixas` [9 casos], `MarginVsBluebook_AbaixoPositivo`, `MarginVsBluebook_AcimaNegativo`, `MarginVsBluebook_BluebookZero_Zero`).

## Não testado
- Execução real das ações de compra, liquidação imediata, publicação de anúncio e cancelamento de anúncio no app interativo (os fluxos no `MarketViewModel` e suas `MessageBox` não foram modificados; validou-se visualmente a renderização e bindings na carreira de teste).
- Nada nesta tarefa depende do MSFS.

## Dúvidas e decisões para o revisor
- **Grade responsiva da aba Vender:** implementada via `SizeChanged` + `Loaded` no code-behind (`MarketView.xaml.cs`) atualizando a `DependencyProperty` `SellGridColumns` (`< 900` → 1, `<= 1500` → 2, `> 1500` → 3), evitando conversor extra.
- Nenhuma dúvida bloqueante.
