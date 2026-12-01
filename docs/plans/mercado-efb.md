# Plano — Mercado de aeronaves no estilo EFB (2026-11-30)

**Pedido do usuário (2026-11-30):** refazer o visual da tela do Mercado seguindo o protótipo `flightcareer_efb_mercado_de_aeronaves_brokerage.html` (Área de Trabalho do PC de casa; fora do repositório). "Deve seguir o layout proposto, porém sem tirar nenhuma função atual que já existe na tela. Mudança apenas visual e organizada." Spec: `docs/agents/specs/spec-MERCADO-EFB.md` (uma parte). O Gemini implementa.

## 1. O protótipo (seções, para a spec citar)
- **Cabeçalho:** identidade "FLIGHTCAREER // MERCADO DE AERONAVES & BROKERAGE" (base, licenças, relógio), abas Comprar / Vender-avaliar frota / Watchlist com contagem, botão "Avançar tick (+6h)" e "Saldo disponível".
- **Comprar, grade 3 | 5 | 4 (~26 % | 44 % | 30 %):**
  - **Esquerda, "Classificados (n)"** (`renderBuyListings`): filtros compactos (categoria, condição, ordenação) e cartões de 4 linhas: matrícula + selos; modelo (ano); caixa "Local ICAO (NM) · TTAF"; preço + 4 barras de condição (`renderConditionBars`, verde/lima/âmbar/vermelho).
  - **Centro, dossiê técnico** (`renderBuyCenterAndRight`): matrícula, modelo, "Ano · fabricante · categoria", botão Watchlist; silhueta "Blueprints · matrícula" com localização e translado; grade de 7 métricas; "Inspeção pré-compra" com 5 subsistemas (nome, nota, 4 barras) e "Custo estimado de reparo pós-compra".
  - **Direita:** "Valuation & análise de flipping" (FIPE, preço pedido, margem, potencial de flip), "Negociação direta" (slider de oferta, aceite estimado), "Modalidade de aquisição" (à vista / leasing) e o botão "Fechar compra e transferir para Hangar".
- **Vender:** faixa explicativa com "Patrimônio em frota" e "Anúncios ativos"; grade de cartões da frota (saúde MRO em barras, investido × avaliação × lucro, reforma rápida, venda rápida ao broker, anúncio no mercado aberto com preço editável).
- **Watchlist:** anúncios salvos e "feed" do mercado.

## 2. Decisões (2026-11-30)
1. **Usuário:** só visual; nenhuma função atual pode sumir.
2. **Recomendação do Claude na spec (decorre do item 1; o usuário pode reverter):** ficam **fora** os elementos do protótipo que são regra nova, sem dado ou comando hoje: aba Watchlist e feed, botão de tick, negociação/contra-proposta, leasing, inspeção paga e laudo com divergência, localização/translado do anúncio, potencial de flip, custo investido/lucro, reforma rápida, preço de anúncio editável, filtro por condição, ordenação por alcance/carga, toasts no lugar das caixas de mensagem, faixa de base/licenças/relógio. Cada um pode virar spec própria depois.
3. Moeda continua `$` (dólar do jogo), nos formatos de hoje. Textos em português ("Corretagem", não "Brokerage"; "Bluebook" continua, é o nome usado hoje).
4. Só entram propriedades **de exibição** (nível 0–4 das barras, margem sobre o Bluebook, saldo após a compra, patrimônio da frota, anúncios ativos); nenhuma regra de preço, venda ou compra muda.
5. A silhueta do dossiê usa o blueprint por modelo do Hangar (`HangarBlueprints`), sem pontos de componentes.
