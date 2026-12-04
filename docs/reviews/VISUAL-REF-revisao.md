# VISUAL-REF — Revisão (Claude, 2026-12-04)

**Veredito: APROVADO** (com um ajuste do revisor).

- `TryPickVisualReferenceArea`: faixa `areaNm`, tipos do catálogo, ≥ 5 NM de aeródromos, dedup por nome, sorteio por popularidade com o `Random` recebido. Ramos sintéticos de instrução local e cheque `area`; área real do DECEA intocada. A maior parte do diff é reindentação do laço antigo no `else`.
- **Ajuste do revisor (segurança):** removidos `montanha`, `pico` e `vulcao` de `areaRefKinds`: a faixa de altitude da área vem da elevação dos aeródromos próximos e o projeto não tem dado de relevo; ancorar num cume podia mandar manobrar abaixo do topo. Golden regerado (só títulos de instrução mudaram).
- Não testado no app nem no MSFS.
