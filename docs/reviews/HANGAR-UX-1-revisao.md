# Revisão HANGAR-UX-1 — regra da decisão (Domain)

**Veredito: APROVADO** (Claude, 2026-12-22), commit `a8d0fcc`.

- Escopo: só Domain e testes; a UI não mudou.
- `HangarDecisionPlanner.Build` lido inteiro: prioridades, ranks, textos e junção de motivos batem com a tabela da spec.
- Peça `Uncertain` só entra como contagem (nenhum nome nem saúde revelados).
- Build 0 erros; 2355 testes passam (15 novos, com valores completos). Auditoria do executor sem itens.
- Dúvida 2 do relatório: peça quebrada conta como "estado conhecido"; está certo (o jogador vê que quebrou).
