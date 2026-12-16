# Valor de mercado por ano de fabricação (revenda e seguro)

> Criado em 2026-12-16 (Claude). Cobre o B-35 e a decisão do seguro. Nada implementado ainda.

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

## 4. A resolver na spec
- Aviões já no hangar não têm ano. Ver se o anúncio de origem ainda está no banco; se não, escolher um ano padrão e avisar o usuário.
- Curva de idade: pesquisar preços reais de usados por ano (o 0,5 % ao ano atual não tem fonte registrada aqui).
- Mesmo com o ano certo, 5 das 15 revendas do teste de 16/12 deram lucro, por anúncio abaixo do valor: decidir se é oportunidade aceitável.
- Apólice ativa: recomendação é valer o valor novo na próxima renovação para o prêmio e já para a indenização; confirmar com o usuário.

## 5. Conferência
Repetir compra → venda com o arnês e `revenda.csv` de `frota-mono-20261216/` (pasta no HANDOFF) e comparar; executar também um sinistro, que não foi testado em 16/12.
