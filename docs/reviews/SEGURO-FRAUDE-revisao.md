# Revisão SEGURO-FRAUDE (Claude, 2026-12-30)

**Veredito: APROVADO** (1 rodada). Commit `88cd35e`.

- Diff de produção lido inteiro, inclusive `FlightMonitor.cs` (4 linhas) e `AppDbContext.cs`. Escopo respeitado; auditoria do `agy` sem ações fora do projeto.
- Build 0 erros; `FlightCareer.Tests` 2505 e `FlightCareer.TestPilot.Tests` 214, todos aprovados.
- **Migração** rodada 2 vezes numa cópia do banco real: preços pagos dos 3 aviões iguais às transações e 3 perdas totais marcadas (06, 20 e 30/12).
- **Queda real de 30/12** reproduzida pelo piloto de teste numa cópia preparada (C152 pago a US$ 37.771,50, plano Total, anunciado): `LossHullValue` 37.771,50, anúncio removido, voo marcado como perda total. As falhas do auditor são as esperadas em voo que termina em queda.

## Simulação do golpe (arnês fora do git, regras e mercado reais, 46 modelos)
1.000 carreiras, até 100 golpes cada, sempre o melhor anúncio que cabe no caixa, US$ 100 mil iniciais, Fácil, RETA mais barata.

| Regra | Plano | Golpes | Com lucro | Caixa mediano: 1 / 5 / 20 / 100 golpes |
|---|---|---|---|---|
| Antes | Total | 100.000 | 100.000 | 158 mil / 967 mil / 156 mi / 5,3 bi |
| Antes | Padrão | 100.000 | 100.000 | 131 mil / 436 mil / 8,8 mi / 1,8 bi |
| Depois | Total | 32.489 | 0 | 98 mil / 90 mil / 58 mil / 31 mil (para sem caixa) |
| Depois | Padrão | 10.476 | 0 | 93 mil / 66 mil / 29 mil / 29 mil (para sem caixa) |

Varredura de 50.014 anúncios: antes 96 % davam lucro no Total; depois 0 % (melhor caso −7,2 % do preço).

## Limite conhecido
Nunca há lucro sobre a compra, mas no plano Total derrubar um avião gasto rende até 13 % do valor de mercado a mais que a venda imediata (93 % contra 80 %) e ~1 % a mais que o anúncio (92 %). Decisão aberta no `BACKLOG.md`. O agravo do prêmio pouco pesa nisso: o casco custa ~0,2 % do valor por contratação.

## Franquia por histórico (SEGURO-FRANQUIA, Claude, 2026-12-30)
Resolve quase todo o limite acima. Avião gasto, parte do valor de mercado que a queda paga (venda imediata 80 %, anúncio 92 %):

| Acidentes anteriores | Total | Padrão |
|---|---|---|
| 0 | 93 % | 75 % |
| 1 | 83 % | 65 % |
| 2 | 73 % | 55 % |
| 3 | 63 % | 45 % |
| 5 ou mais | 43 % | 25 % |

Golpe repetido (1.000 carreiras): 0 com lucro; caixa mediano no Total de US$ 98 mil / 63 mil / 21 mil após 1 / 5 / 20 golpes. Queda de 30/12 reproduzida numa cópia do banco: `LossPriorAccidents` = 3. A primeira queda sem histórico ainda paga 1 ponto a mais que o anúncio.
Testes: 2507 + 214. Não testado no MSFS nem visto no app aberto.
