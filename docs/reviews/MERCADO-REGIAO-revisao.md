# Revisão MERCADO-REGIAO (Claude, 2026-12-23)

**Veredito: APROVADO** (commit 7fe2225, sem correções no código).

Conferido:
- Diff de produção e testes linha a linha; auditoria do executor sem ação a conferir.
- Build 0 erros; `FlightCareer.Tests` 2465/2465; `FlightCareer.TestPilot.Tests` 214/214.
- Simulação do revisor com o serviço real, numa cópia do banco (6 carreiras × 90 dias, medidos os dias 30–89, base no Brasil):

| | Total | País da base | Continente | Mundo |
|---|---:|---:|---:|---:|
| Anúncios (média) | 146 | 66 | 53 | 27 |

| Grupo | Média na base | Dias com algum na base |
|---|---:|---:|
| treino, desempenho, bimotor, turboelice, executivo | 3,4 a 26,7 | 100 % |
| corredor_unico | 2,5 | 98 % |
| regional | 1,8 | 93 % |
| fuselagem_larga | 2,1 | 93 % (uma carreira com 65 %) |
| raro (sem mínimo) | 0,5 | 40 % |

- No primeiro dia, todos os grupos com mínimo têm avião na base nas 6 carreiras. Nenhum anúncio mudou de aeroporto depois de localizado.
- Os dias sem avião do grupo vêm depois de uma venda, até surgir anúncio novo: o mínimo não cria anúncio (regra da spec).
- Tela carregada fora do app: rótulos alinhados, os três filtros, categoria + região, recarga mantendo a região e lista vazia. Conferida por posição, texto e visibilidade dos elementos, **sem imagem** (sessão do Windows desconectada).

Não testado: aparência e cliques no app aberto; troca de piloto com base em outro país. O MSFS não participa.
