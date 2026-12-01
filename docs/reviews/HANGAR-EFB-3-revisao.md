# HANGAR-EFB-3 — Revisão (Claude, 2026-11-30)

## Rodada 1: APROVADO (conferência de tela junto com a HANGAR-BLUEPRINT)
- Commit `a8c188f`. 1.610 testes; build do executor com 0 erros em `OutDir` temporário (o app de conferência estava aberto e travava `bin`).
- Categorias: só exibição; `ComponentKind`, desgaste e preços intactos; peças, planos de troca e peças com atenção agrupados por categoria.
- `tools/agents/gemini-task.sh` trocava `&` da spec por `{{SPEC}}` (bash 5.2): corrigido na branch seguinte.
- Não testado no MSFS.
