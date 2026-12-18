# Revisão B-35 — Valor de mercado e seguro por ano de fabricação (B-35 + B-39)

**Veredito: APROVADO** (Claude, 2026-12-16)

- Escopo: só os arquivos da spec; `AppDbContext` (quente) com as duas adições pedidas; simuladores, `economy_targets.json` e `missions_golden.json` intactos.
- Os 4 pontos que usavam `PurchaseDate.Year` passam por `AircraftValuation.ResolveYear`; a compra copia o ano do anúncio.
- Build 0 erros; `FlightCareer.Tests` 2172/2172; `FlightCareer.TestPilot.Tests` 185/185. Auditoria do `agy`: 69 ações, 0 para conferir.
- Cópia do banco real: a migração funciona; C152 (1980) tabela US$ 60.000, indenização Total US$ 57.000 (igual a antes); King Air (2012) tabela US$ 4.376.600, indenização Total US$ 4.157.770 (antes US$ 7.505.000).
- Mercado na cópia: 33 anúncios antigos mantidos, preço médio 0,57 do anterior (inclui quedas de preço do próprio ciclo); a segunda chamada não muda nada.
- 5 compras pelo serviço: ano gravado igual ao do anúncio, revenda igual à avaliação do anúncio, nenhuma com lucro na venda imediata.
- Resta lucro na venda imediata em 7 de 69 anúncios da cópia, todos com 3 quedas de preço (pedido a 0,73–0,79 da avaliação). O limite foi avisado ao usuário.
- Não executado: telas do app e o botão de sinistro (a indenização foi calculada pelas mesmas funções). Nada testado no MSFS. A cadeia compra → voo → venda de 16/12 não foi repetida com voo.
