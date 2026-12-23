# Mercado de aeronaves vivo

**Problema (2026-12-23):** o modelo de cada anúncio é sorteado com chance igual. No banco do usuário, 44 de 103 ofertas eram jatos, havia 2 BelugaXL e 9 modelos estavam sem oferta.

## Etapas

| Etapa | Conteúdo | Estado |
|---|---|---|
| 1. MERCADO-VIVO-1 | Estoque médio por modelo, entradas hora a hora, horas e estado coerentes com a idade | Na base (2026-12-23), com o MERCADO-BASE; revisão em `docs/reviews/MERCADO-VIVO-1-revisao.md` |
| 1B. MERCADO-MUNDO | Matrículas e localização do mundo todo | Na base (merge `3b7fb06`, 2026-12-23) |
| 2 | Demanda por categoria (0,7 a 1,4, volta aos poucos a 1) e concorrência entre anúncios parecidos, com indicador na tela | Sem spec |
| 3 | Eventos (companhia aposenta frota, escola renova aviões) e tipos de vendedor (apressado, paciente, revenda) | Sem spec |

## Decisões

- O usuário pediu um mercado "mais real, vivo e dinâmico" e autorizou a spec da etapa 1 (2026-12-23).
- **Etapa 1B (usuário, 2026-12-23, na sessão do layout do mercado; referência: FSEconomy):** o avião comprado fica no aeroporto do anúncio; a matrícula é do país do anúncio, com troca opcional por uma sorteada do país onde o avião está, sem escolher.
- O usuário autorizou delegar a etapa 1 ao Gemini (2026-12-23).
- Propostas do Claude incluídas na spec, a confirmar com o usuário:
  - o mercado segue no relógio real, com limite de 72 h por abertura;
  - saldo e fase do piloto não limitam o que aparece;
  - a venda do avião do piloto mantém as chances atuais. Com os prazos novos, um C172 a preço justo passaria de cerca de 1 para 4 dias reais;
  - na primeira abertura, os anúncios de NPC são refeitos uma vez; os do piloto ficam;
  - alvos, prazos e horas por ano são estimativas, ajustáveis em `market_stock.json`.
- **MERCADO-TIER (2026-12-23):** proporções `tierShares` 25/35/40 (Tier 1 / 2 / 3) aprovadas pelo usuário em 2026-12-23, para mais aviões em aeroportos maiores. Anúncio que já tem aeroporto não muda.
- **MERCADO-BASE (2026-12-23):** proporções `countryShares` 40/20/40 (país da base inicial / continente / resto do mundo) confirmadas pelo usuário em 2026-12-23 (substituída pela MERCADO-REGIAO). Com vários pilotos no mesmo banco, o mercado é um só: vale a base inicial (`Pilot.InitialBaseICAO`) do piloto que está com o Mercado aberto quando o anúncio recebe o aeroporto; anúncio que já tem aeroporto nunca muda.
- **MERCADO-REGIAO (2026-12-23):** decisão do usuário substituindo a MERCADO-BASE: proporções `countryShares` 40/40/20 (país da base / continente / resto do mundo), mínimo de 1 anúncio ativo por grupo no país da base (exceto `raro`, mínimo 0), +50 % de anúncios (`targetPerModel` reescalado e `rulesVersion` = 2), filtro de região na tela do Mercado (`TODOS OS PAÍSES` / `SÓ <PAÍS>` / `MEU CONTINENTE`) e anúncios de NPC refeitos uma vez na atualização da versão.
