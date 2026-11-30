# Spec MERCADO-EFB — Mercado de aeronaves no estilo EFB (só visual)

> Plano e decisões: `docs/plans/mercado-efb.md` (§ 1 o protótipo, § 2 o que fica fora). Uma tarefa, branch `feat/mercado-efb`, saindo da base `feat/component-health-system`.
> **Regra central (usuário, 2026-11-30):** mudança **apenas visual e organizada**. Nenhuma função atual some, nenhuma regra de compra, venda, anúncio, preço ou filtro muda. Na dúvida entre "seguir o protótipo" e "manter a função", **mantenha a função**.
> Nenhum arquivo quente é tocado. `App.xaml.cs` **não muda** (o `ComponentCatalog` já é singleton no DI, linha ~211).

## 1. Objetivo
Reescrever `MarketView.xaml` no layout do protótipo `flightcareer_efb_mercado_de_aeronaves_brokerage.html` (aba Comprar em 3 colunas, aba Vender em grade de cartões), com o mesmo visual do Hangar EFB, mantendo todos os comandos e informações de hoje.

## 2. Fatos já levantados (não redescobrir)
- Tela: `UI/Views/MarketView.xaml` (1.161 linhas; code-behind vazio). VM: `UI/ViewModels/MarketViewModel.cs` (singleton, `AppDbContext` longo legado). Aberta por `MainWindow.xaml:417` (`DataContext="{Binding Market}"`) e pelo botão "+ Adquirir aeronave" do Hangar (`ShowMarketCommand`).
- Modelos: `UI/Models/MarketOffer.cs` (anúncio) e `UI/Models/PlayerAircraftSaleItem.cs` (avião da frota). Cores e palavras de condição: `UI/Models/MarketConditionHelper.cs` (`ConditionText` = `HealthWords`; `ConditionColor`: ≤0/<20 `#E74C3C`, <40 `#F1C40F`, <80 `#A3E635`, senão `#2ECC71`).
- Paleta e estilos do Hangar EFB: `HangarView.xaml:11-300` (`HgBase #0B0F14`, `HgSurface #141C24`, `HgSurfaceDeep #0D131A`, `HgHover #1F2B37`, `HgBorder #263545`, `HgText #F0F4F8`, `HgText2 #8B9BAE`, `HgMuted #526375`, `HgCyan #00E5FF`, `HgGreen #00E676`, `HgLime #B2E03A`, `HgAmber #FFB300`, `HgRed #FF5252`, fontes `HgMono`/`HgSans`, `HgCard`, `HgCardTitle`, `HgLabel`, `HgValue`, `HgPrimary`, `HgSecondary`, `HgDanger`, `HgFilterPill`, `HgGridSplitter`). São recursos **locais** do `HangarView`: copie para `MarketView.Resources` com prefixo `Mk` (não mexa no `HangarView`).
- Rolagem fina: `Themes/Quadro.xaml` (já em `App.xaml`, `ScrollBar` implícito). Não crie outro estilo de rolagem.
- Silhueta: `Views/Controls/AircraftDiagram` (grade fixa 360×300; DPs `Blueprint` e `Groups`, `Groups` pode ficar nulo = só o desenho). O blueprint vem de `HangarBlueprints.Default.Resolve(model, engineClass)` com `engineClass = ComponentCatalog.ResolveEngineClass(aircraftType)` (mesmo caminho de `PilotAircraftWrapper.cs:86-91`).
- Contagem do "Vender": `PlayerAircraftsForSale` só é carregada ao abrir a aba 1 (`OnSelectedTabChanged`).

### 2.1 Inventário: tudo o que existe hoje e onde fica (nada some)
| Hoje | Novo lugar |
|---|---|
| Título "Mercado de Aeronaves", "{n} ofertas no mercado", texto descritivo | Cabeçalho (§ 4.1) |
| "SALDO DA EMPRESA" (`UserBalance`) | Cabeçalho, à direita, "SALDO DISPONÍVEL" |
| Abas "Mercado de usados (comprar)" / "Meus anúncios / vender aeronave" (`SelectTabCommand` 0/1) | Cabeçalho, abas segmentadas com contagem |
| 5 chips de categoria (`SetCategoryFilterCommand`: TODAS, MONOMOTOR, BIMOTOR, TURBOÉLICE, ATÉ $100K) | Coluna esquerda, pílulas compactas |
| Busca (`SearchText`) e "ORDENAR" (`SortOptions`/`SelectedSortOption`) | Coluna esquerda, abaixo das pílulas |
| Lista `Offers` / `SelectedOffer` (ListBox) | Coluna esquerda, cartões de 4 linhas |
| No cartão: modelo, matrícula, `CategoryBadge`, `DealBadge` (+ tooltip "Índice de oportunidade vs valor justo"), `PriceDropPercentage` (quando `HasPriceDrop`), "🔒 VENDIDO" + aparência de vendido (`IsSold`), `SalePrice`, ano, TTAF, `FuelAmount` GAL, "CONDIÇÃO: `GeneralState`" (`StateColor`), destaque do selecionado | Cartão da esquerda (§ 4.2) |
| Estado vazio "Nenhuma aeronave selecionada" | Centro + direita, quando `SelectedOffer` nulo |
| Identificação: ícone, modelo, matrícula, "Fabricação {ano}", selo `GeneralState` | Centro, cabeçalho do dossiê |
| Relatório de inspeção: 4 subsistemas com `*ConditionText`/`*ConditionColor` e barra de progresso; notas: TTAF + `StructuralIncidentHistory`; TSMO / TBO; os 2 textos fixos de pneus e aviônicos | Centro, "Relatório de inspeção pré-compra" (barras de 4 segmentos; o % vai para o tooltip) |
| "Avaliação de mercado & garimpo": `DealBadge`, "Valor justo Bluebook" (`BaseMarketValue`), "PREÇO PEDIDO" (`SalePrice`) | Direita, "Avaliação de mercado & garimpo" |
| "Revisão estimada pós-compra" (`EstimatedPostBuyCost`) + texto | Centro, fim do relatório de inspeção |
| "Especificações do fabricante" (8: tipo/motorização, alcance, cruzeiro, carga, PAX, pista mínima, combustível, consumo) | Centro, grade de métricas |
| Botão comprar (`BuyCommand`, `BuyButtonText`, ícone, cores de habilitado/desabilitado/vendido) | Direita, rodapé fixo |
| Vender: faixa "Corretora aeronáutica • desinvestimento de frota" + texto + "{n} aeronaves na frota" | Aba Vender, faixa do topo |
| Vender: estado vazio "Nenhuma aeronave disponível no hangar" | Aba Vender, igual |
| Vender, por avião: modelo, matrícula, "🟢 ANUNCIADA NO MERCADO VIVO", ano, base, TTAF, `GeneralState`, 4 subsistemas, Bluebook, corretagem 8 %, líquido, "Crédito imediato no caixa" | Cartão da grade (§ 4.5) |
| Vender, anúncio ativo: "Oferta ativa no mercado vivo", "Aguardando compradores…", `AskingPrice`, "Cancelar anúncio" (`CancelListingCommand`, parâmetro `{Binding}`) | Cartão, caixa "Mercado aberto" |
| Vender, sem anúncio: "Anunciar no mercado vivo ($ `GrossValue`)" (`ListOnMarketCommand`, `{Binding}`) | Cartão, caixa "Mercado aberto" |
| "Liquidação imediata (corretora −8 %)" (`SellAircraftCommand`, parâmetro `{Binding Aircraft}`) | Cartão, caixa "Venda imediata" |
Todas as caixas de confirmação (`MessageBox`) continuam como estão. `SellCommand`, `SellButtonText` e `SelectedPlayerAircraft` não aparecem na tela hoje: **não remova** do VM.

## 3. Arquivos
- Mexer:
  - `UI/Views/MarketView.xaml` (reescrever).
  - `UI/Views/MarketView.xaml.cs` (só se precisar do ajuste de colunas da grade de venda, § 4.5).
  - `UI/Views/Controls/ConditionBars.xaml(.cs)` (novo, § 4.6).
  - `UI/Models/MarketOffer.cs`, `UI/Models/PlayerAircraftSaleItem.cs` (propriedades de exibição, § 5).
  - `UI/ViewModels/MarketViewModel.cs` (propriedades de exibição, blueprint, carga da frota no início, § 5).
  - `Domain/Economy/MarketDisplayMath.cs` (novo) + `Tests/Economy/MarketDisplayMathTests.cs` (novo).
- **Fora do escopo:** `MarketSimulationService` e toda regra de preço, venda (8 %), anúncio e compra; os textos das `MessageBox`; filtros/ordenação (`ApplyFilter` igual); `HangarView.xaml`; `App.xaml.cs`; `MainWindow.xaml`; banco (sem coluna). Os itens do protótipo listados no plano § 2.2 (watchlist, tick, negociação, leasing, inspeção paga, translado, flip, reforma, preço editável, toasts, base/licenças/relógio) **não entram**, nem como botão desabilitado ou texto de exemplo.

## 4. Layout
Visual geral: fundo `MkBase`, cartões `MkSurface` com borda `MkBorder`, cantos 12; títulos de painel em caixa alta 11–12 px com **barra de acento vertical** à esquerda (ciano na lista, âmbar na inspeção, verde no fechamento); números em `MkMono`; rótulos pequenos (9–10 px) em caixa alta `MkText2`. Tudo cabe sem corte a partir de 1280 px de largura (sem rolagem horizontal; textos longos com `TextTrimming` + tooltip).

### 4.1 Cabeçalho (as duas abas)
Uma faixa em 3 colunas (`Auto | * | Auto`):
- Esquerda: quadradinho de acento ciano + "MERCADO DE AERONAVES & CORRETAGEM" (mono, negrito) e, embaixo, em `MkText2` 11 px, o texto descritivo de hoje + " · {n} ofertas no mercado".
- Centro: abas segmentadas num contêiner arredondado: "🛒 COMPRAR AERONAVES ({Offers.Count})" e "🏷️ VENDER / AVALIAR FROTA ({PlayerAircraftsForSale.Count})", `SelectTabCommand` 0/1; a ativa com fundo `MkHover`, borda ciano e texto branco.
- Direita: cartão "SALDO DISPONÍVEL" com `UserBalance` (`${0:N2}`, verde).

### 4.2 Comprar — coluna esquerda ("Classificados")
Grade da aba: colunas `26* | 44* | 30*` com `GridSplitter` no estilo `HgGridSplitter` copiado (`MkGridSplitter`).
- Topo: título "CLASSIFICADOS ({Offers.Count})"; pílulas das 5 categorias (estilo `HgFilterPill` copiado, ativa em ciano), em `WrapPanel`; linha com a busca (🔍 + `TextBox`) e "ORDENAR:" + `ComboBox` (mantenha o estilo escuro de hoje).
- Lista (ListBox com a mesma `SelectedItem`), cartão de 4 linhas:
  1. Matrícula (ciano, mono, negrito) + selo `CategoryBadge` + selo `DealBadge` (cor `DealBadgeColor`, tooltip de hoje) + selo "−n %" âmbar (só `HasPriceDrop`) + à direita "🔒 VENDIDO" (só `IsSold`).
  2. Modelo (branco, negrito) + " ({ano})" em `MkText2`.
  3. Caixa `MkSurfaceDeep`: "TTAF **{n}h**" à esquerda, "**{FuelAmount} GAL**" (âmbar) à direita.
  4. `SalePrice` grande (verde, mono) à esquerda; à direita `ConditionBars` (`AverageLevel`) + `GeneralState` pequeno na `StateColor`.
- Selecionado: fundo `MkHover` e borda ciano (como no protótipo); vendido: opacidade 0,55 e preço riscado/cinza, como hoje.

### 4.3 Comprar — centro ("Dossiê técnico"), com rolagem
1. **Cabeçalho:** selo da matrícula; modelo grande (18 px); "Fabricação {ano} · {CategoryBadge} · {BaseType.Type}"; à direita o selo `GeneralState`.
2. **Blueprint:** caixa `MkSurfaceDeep` com rótulo "BLUEPRINT · {matrícula}" e o `AircraftDiagram` dentro de um `Viewbox` (altura ~150, `Groups` nulo) ligado a `SelectedOfferBlueprint`. Ao lado (coluna estreita), 2 blocos: "TTAF" (`AirframeHours` h) e "MOTOR TSMO / TBO" (`TsmoHours` / `TboHours` h).
3. **Métricas** (grade 4 × 2, rótulo pequeno em cima e valor mono embaixo): TIPO / MOTORIZAÇÃO, CRUZEIRO, ALCANCE MÁX., CARGA MÁX., ASSENTOS (PAX), PISTA MÍNIMA, CONSUMO, COMBUSTÍVEL A BORDO (âmbar). Mesmos bindings e formatos de hoje.
4. **"RELATÓRIO DE INSPEÇÃO PRÉ-COMPRA"** (acento âmbar): 4 linhas-cartão, na ordem de hoje (Célula/Fuselagem, Grupo motopropulsor, Trem de pouso & pneus, Aviônicos & elétrica). Cada uma: nome em branco; à direita a palavra (`*ConditionText`, cor `*ConditionColor`) e `ConditionBars` com o nível da peça; embaixo a nota de hoje em `MkText2` 11 px (TTAF + incidentes; TSMO / TBO; os 2 textos fixos). Tooltip da linha: "{n} %" da condição.
5. **"Revisão estimada pós-compra"**: faixa âmbar com `EstimatedPostBuyCost` (`${0:N2}`) e o texto de hoje.

### 4.4 Comprar — direita ("Avaliação e fechamento")
Duas linhas: conteúdo com rolagem (`*`) e rodapé fixo (`Auto`).
1. **"AVALIAÇÃO DE MERCADO & GARIMPO"** (acento ciano), selo `DealBadge` no título:
   - "Valor justo Bluebook:" `BaseMarketValue`.
   - "Preço pedido:" `SalePrice` (grande, verde).
   - "Margem vs. Bluebook:" `BluebookMarginText` na `BluebookMarginColor`.
   - Só com `HasPriceDrop`: caixa âmbar "Preço reduzido pelo vendedor: de ${OriginalAskingPrice} · {PriceDropsCount} redução(ões) · −{PriceDropPercentage} %".
   - Só com `IsSold`: caixa vermelha "Aeronave vendida" com `SoldAtUtc` (data local, `dd/MM HH:mm`).
2. **"FECHAMENTO"** (acento verde): "Preço da aeronave" (`SalePrice`), "Saldo disponível" (`UserBalance`), divisor, "Saldo após a compra" (`BalanceAfterPurchaseText`; vermelho quando negativo).
3. **Rodapé fixo:** o botão de compra de hoje (largura total, `BuyCommand`, `BuyButtonText`, ícone `IconPlane`, mesmos gatilhos: verde habilitado, cinza desabilitado, vermelho vendido), cantos 12, altura ~46.
- `SelectedOffer` nulo: centro e direita mostram o estado vazio de hoje (uma mensagem só, centralizada sobre as duas colunas).

### 4.5 Vender — faixa e grade de cartões
- **Faixa do topo** (cartão largo): título com acento "AVALIAÇÃO DE FROTA & DESINVESTIMENTO", o texto de hoje da corretora; à direita 3 indicadores separados por divisor: "PATRIMÔNIO EM FROTA" (`FleetTotalValue`, `${0:N0}`), "ANÚNCIOS ATIVOS" (`ActiveListingsCount`), "AERONAVES NA FROTA" (`PlayerAircraftsForSale.Count`).
- **Grade** (`ItemsControl` com `UniformGrid`): 1 coluna abaixo de 900 px, 2 até 1500 px, 3 acima (code-behind no `SizeChanged` ou converter; diga qual no relatório). Estado vazio igual ao de hoje.
- **Cartão de cada avião** (de cima para baixo):
  1. Selo da matrícula + selo "🟢 ANUNCIADA" (só `IsListed`) e, à direita, o selo `GeneralState`.
  2. Modelo (negrito) e "Base **{ICAO}** · TTAF **{n}h** · Ano {ano} · {Aircraft.AircraftType.Type}".
  3. Caixa "SAÚDE MRO": `ConditionBars` grande (`AverageLevel`) e, embaixo, as 4 linhas compactas dos subsistemas (nome · palavra colorida · `ConditionBars`; tooltip com %).
  4. Grade de 3 colunas: "AVALIAÇÃO BLUEBOOK" (`BluebookValue`), "CORRETAGEM (8 %)" (`−BrokerFee`, vermelho), "LÍQUIDO A RECEBER" (`NetValue`, verde, com "Crédito imediato no caixa").
  5. Duas caixas lado a lado:
     - **"VENDA IMEDIATA À CORRETORA (−8 %)"**: `NetValue` e o botão "Vender agora" (`SellAircraftCommand`, `{Binding Aircraft}`), estilo `HgDanger` copiado.
     - **"MERCADO ABERTO"**, com selo "ANUNCIADA" (verde) ou "NÃO ANUNCIADA" (cinza). Anunciada: `AskingPrice`, "Aguardando compradores e propostas de NPCs ou outros pilotos." e "Cancelar anúncio" (`CancelListingCommand`, `{Binding}`). Não anunciada: "Preço do anúncio" `GrossValue` e "Publicar anúncio" (`ListOnMarketCommand`, `{Binding}`), ciano.

### 4.6 Controle `ConditionBars`
`UserControl` com DP `Level` (int 0–4) e `SegmentWidth`/`SegmentHeight` (padrão 10 × 12). Desenha 4 retângulos (cantos 2, espaço 2): os `i ≤ Level` na cor do nível (4 `#2ECC71`, 3 `#A3E635`, 2 `#F1C40F`, 1 `#E74C3C`), os demais `#1E293B`. `Level` 0 = 4 cinzas.

## 5. Contrato (só exibição)
1. `Domain/Economy/MarketDisplayMath.cs` (estático, sem dependências):
   - `int ConditionLevel(double condition)`: `> 0 e < 20` → 1; `< 40` → 2; `< 80` → 3; `≥ 80` → 4; `≤ 0` → 1 (quebrado também é vermelho). Mesmas faixas de `MarketConditionHelper.ConditionColor`.
   - `double MarginVsBluebook(double bluebook, double price)` = `(bluebook − price) / bluebook` (0 quando `bluebook ≤ 0`).
2. `MarketOffer` e `PlayerAircraftSaleItem`: `AirframeLevel`, `EngineLevel`, `TiresLevel`, `AvionicsLevel`, `AverageLevel` (via `ConditionLevel`). `MarketOffer` também: `BluebookMarginText` ("−12,4 % ($ 8.200 abaixo)" quando abaixo; "+3,1 % acima" quando acima; "Igual ao Bluebook" quando |margem| < 0,05 %) e `BluebookMarginColor` (abaixo `#00E676`, acima `#FF5252`, igual `#8B9BAE`). Formatos com a cultura que a tela já usa.
3. `MarketViewModel`:
   - `BalanceAfterPurchase` / `BalanceAfterPurchaseText` / `IsBalanceAfterPurchaseNegative` (com `SelectedOffer` nulo: texto "—"); notifique ao mudar `SelectedOffer` e `UserBalance`.
   - `FleetTotalValue` (Σ `GrossValue`) e `ActiveListingsCount` (n.º de `IsListed`); notifique ao trocar `PlayerAircraftsForSale`.
   - `SelectedOfferBlueprint` (`AircraftBlueprint?`): resolvido ao mudar `SelectedOffer`, com `ComponentCatalog` novo no construtor (já registrado no DI) e `HangarBlueprints.Default`.
   - `InitializeAsync` passa a chamar também `LoadPlayerAircraftsForSaleAsync()` (só leitura, para a contagem da aba e a faixa). Nada mais muda nos métodos existentes.

## 6. Testes (nome → cenário → resultado)
- `MarketDisplayMathTests`:
  - `ConditionLevel_Faixas`: 0 → 1; 10 → 1; 20 → 2; 39,9 → 2; 40 → 3; 79,9 → 3; 80 → 4; 100 → 4.
  - `MarginVsBluebook_AbaixoPositivo`: (100.000, 90.000) → 0,10.
  - `MarginVsBluebook_AcimaNegativo`: (100.000, 110.000) → −0,10.
  - `MarginVsBluebook_BluebookZero_Zero`.

## 7. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 %, com os testes da § 6.
2. `missions_golden.json` **igual** (nada de missões muda).
3. `git diff` de `MarketViewModel.cs` só **acrescenta** (construtor, propriedades de exibição e a chamada em `InitializeAsync`): nenhum método existente alterado além disso. `MarketSimulationService` e `MarketConditionHelper` sem diff.
4. Conferência da tabela § 2.1: o relatório traz a tabela com uma coluna "conferido" (✓ para cada linha) e capturas da aba Comprar (com anúncio normal, com redução de preço e vendido) e da aba Vender (com e sem anúncio ativo), em 1280 px e em tela cheia. Rode o app com uma carreira de teste; **não** use o banco do usuário.
5. O relatório diz o que não foi testado: compra, venda e anúncio de verdade (só se clicou até a caixa de confirmação e cancelou, ou numa carreira de teste). Nada depende do MSFS.
6. `docs/CHANGELOG.md` (`## AAAA-MM-DD - Mercado EFB (MERCADO-EFB) (Gemini)`); `docs/sistemas/economia-dificuldade.md`, linha do mercado: "tela no estilo EFB (comprar em 3 colunas, vender em cartões)".
7. Um commit: `feat(mercado): tela do mercado no estilo EFB (MERCADO-EFB)`. `git add` só dos arquivos da tarefa.
