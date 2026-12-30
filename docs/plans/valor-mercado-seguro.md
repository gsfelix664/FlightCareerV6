# Valor de mercado por ano de fabricação (revenda e seguro)

> Criado em 2026-12-16 (Claude). Cobre o B-35 e a decisão do seguro. **Implementado em 2026-12-16** (`reviews/B-35-revisao.md`); falta conferir nas telas e executar um sinistro. A § 2 descreve o estado anterior.

## 1. Decisão do usuário (2026-12-16)
O seguro segue a vida real: o casco vale o que diz uma **tabela de referência por modelo e ano de fabricação** (como a FIPE dos carros), não o preço de catálogo de avião novo. Substitui a base "preço de catálogo" de `hangar-efb.md` § 4; taxas, cobertura e franquia dos planos continuam.

## 2. Situação no código
- `PilotAircraft` não guarda o ano: a compra descarta `YearOfManufacture` do anúncio.
- A venda usa `PurchaseDate.Year` como ano (B-35): `MarketViewModel.cs:321` e `:487`, `MarketSimulationService.cs:485`, `PlayerAircraftSaleItem.cs:45`.
- `AircraftValuation.CalculateBaseMarketValue`: idade pesa 0,5 % ao ano, piso 0,70, vezes o estado das peças.
- Seguro: `PilotAircraftWrapper.HullValue => PurchasePrice` (catálogo). Alimenta prêmio, franquia e cobertura; `HangarViewModel.ClaimInsurance` paga a partir dele.

## 3. Proposta (recomendação do Claude, a detalhar na spec)
1. Coluna `YearOfManufacture` em `PilotAircraft`, também em `EnsureSchemaUpdatedAsync`; a compra de usado copia o ano do anúncio e o avião novo recebe o ano da compra.
2. Função pura única no `Domain`: **valor de tabela = preço de catálogo × fator da idade**, com a curva em JSON (calibração em dados, `AGENTS.md` § 5).
3. Revenda e anúncios: valor de tabela × estado das peças. Seguro (prêmio, franquia e cobertura): só o valor de tabela, sem o estado, como na FIPE.
4. Testes: usado comprado e revendido sem voar não ganha pelo ano; indenização de usado abaixo da de novo; migração de banco existente.

## 4. Decisões do usuário (2026-12-16, antes da spec)
- **Curva realista**, para todas as classes: 92 % do novo com 1 ano, 77 % aos 5, 61 % aos 10, 47 % aos 20, 36 % aos 30, 28 % aos 40, piso de 20 % aos 50. Dados em `aircraft_valuation.json`.
  - Base: monomotores a pistão 77/61/47 % aos 5/10/20 anos (análise da Windsock, lida só no resumo da busca: o site recusou o acesso); Aircraft Bluebook citado por AVweb/Flying: A36 1972 a US$ 190 mil (2022), B36TC 1985 a US$ 270 mil (2022) e B36TC 1990 a ~US$ 315 mil (2025), comparados com ~US$ 1 milhão do catálogo. Os pontos de 1 e 30 anos são estimados. Turboélices e jatos usam a mesma curva, sem fonte própria.
- **Modelos fora de linha** (J-3, CAP-4, C152, C188, C207T, V35, Dakota, C404, DHC-6-300, A310): o preço do catálogo já é de usado, então não levam desconto de idade.
- **Venda imediata paga 80 %** da avaliação (era 92 %), para não dar lucro na hora com anúncio novo (mínimo 82 %). Anúncio no mercado continua com 8 % de corretagem. Anúncio encalhado, com até 3 quedas de preço, ainda pode dar lucro na hora.
- **Aviões sem ano gravado:** 1980 para modelo fora de linha (C152 PR-NMS) e 2012 para os demais (King Air PS-CIB). São valores escolhidos: o anúncio do PS-CIB não está em nenhum backup.
- **Apólice ativa:** a indenização e a franquia usam o valor novo já; o prêmio muda na próxima renovação.
- Anúncios NPC já gravados são reavaliados uma vez, mantendo a razão pedido/avaliação.

## 5. Conferência
Repetir compra → venda com o arnês e `revenda.csv` de `frota-mono-20261216/` (pasta no HANDOFF) e comparar; executar também um sinistro, que não foi testado em 16/12.

## 6. Decisões de 2026-12-30 (SEGURO-FRAUDE; mudam a base do seguro da § 4)
- **Usuário:** corrigir a brecha de comprar barato e derrubar, e aumentar o prêmio conforme o histórico de acidentes do piloto, em qualquer aeronave.
- **Valor segurado:** menor entre o preço pago e o valor de mercado no estado do avião no início do voo do acidente (não na contratação: 30 dias de carreira são ~480 h voadas). Sem compra (C152 inicial), vale o de mercado. Reforma não aumenta o teto.
- **Prêmio (valores do Claude, ajustáveis em `insurance_plans.json`):** +50 % por perda total, teto de +300 %, sobre RETA e casco. O acidente deixa de contar depois de 100 h voadas pelo piloto. Perdas antigas contam (voos com receita e XP zero).
- Simulação e limite conhecido: `reviews/SEGURO-FRAUDE-revisao.md`.
- **Franquia por histórico (usuário aprovou em 2026-12-30; valores do Claude em `insurance_plans.json`):** +10 pontos por acidente anterior nas últimas 100 h voadas, até +50. O próprio acidente não conta; o número é gravado na queda. A franquia sai da indenização e não exige mais saldo em caixa.
