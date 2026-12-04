# INSTR-DIST — Revisão (Claude, 2026-12-04)

**Veredito: APROVADO** (com um ajuste do revisor).

- Catálogo conferido contra a tabela (tiers, `minRunwayFtByTier {"4": 2500}`, pernas/totais, `areaNm`, `triangle_long` fase 2, cheque `area`/`out_and_back` 50/50).
- `InstructionDestinations` puro; triângulo, out-and-back e só ida leem os limites do perfil (fixos só como fallback).
- Cheque `out_and_back` via gerador do triângulo, com queda para a área; texto `cheque:out_and_back` usa `{stop_a}` (o `{dest}` desse ramo é a origem) — correto.
- Golden: 74/280 registros; em todas as 10 origens alteradas a 1ª mudança é numa missão de instrução (resto = sorteio em cadeia). Conferido por script.
- **Ajuste do revisor:** com tier 4 elegível, o laço de pares do triângulo passou a filtrar antes as escalas na faixa de perna da origem (resultado idêntico, golden inalterado).
- Não testado no app nem no MSFS.
