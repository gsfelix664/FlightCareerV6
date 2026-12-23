# Mercado de aeronaves vivo

**Problema (2026-12-23):** o modelo de cada anúncio é sorteado com chance igual. No banco do usuário, 44 de 103 ofertas eram jatos, havia 2 BelugaXL e 9 modelos estavam sem oferta.

## Etapas

| Etapa | Conteúdo | Estado |
|---|---|---|
| 1. MERCADO-VIVO-1 | Estoque médio por modelo, entradas hora a hora, horas e estado coerentes com a idade | Spec em `docs/reviews/MERCADO-VIVO-1-spec.md` |
| 1B | Matrículas e localização do mundo todo | Falta decidir (abaixo) |
| 2 | Demanda por categoria (0,7 a 1,4, volta aos poucos a 1) e concorrência entre anúncios parecidos, com indicador na tela | Sem spec |
| 3 | Eventos (companhia aposenta frota, escola renova aviões) e tipos de vendedor (apressado, paciente, revenda) | Sem spec |

## Decisões

- O usuário pediu um mercado "mais real, vivo e dinâmico" e autorizou a spec da etapa 1 (2026-12-23).
- Propostas do Claude incluídas na spec, a confirmar com o usuário:
  - o mercado segue no relógio real, com limite de 72 h por abertura;
  - saldo e fase do piloto não limitam o que aparece;
  - a venda do avião do piloto mantém as chances atuais. Com os prazos novos, um C172 a preço justo passaria de cerca de 1 para 4 dias reais;
  - na primeira abertura, os anúncios de NPC são refeitos uma vez; os do piloto ficam;
  - alvos, prazos e horas por ano são estimativas, ajustáveis em `market_stock.json`.

## Em aberto

- **Etapa 1B:** o UI-MERCADO (2026-12-23) pôs os anúncios em aeroportos do Brasil porque as matrículas geradas são brasileiras. O addon é global: sortear o país primeiro e tirar dele matrícula e aeroporto? A compra continua entregando o avião no aeroporto do piloto?
