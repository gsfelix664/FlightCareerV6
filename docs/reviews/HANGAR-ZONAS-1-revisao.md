# Revisão HANGAR-ZONAS-1 (Claude, 2026-12-03)

**Veredito: APROVADO** (com 2 ajustes feitos na revisão).

1. **Zona fechava depois de cada serviço** (defeito): `Fleet = new` faz a `ListBox` gravar `SelectedAircraft = null` antes do wrapper novo, e o `null` era tratado como troca de avião. Agora `null` não limpa a zona.
2. Peça com inspeção vencida aparecia como "Não inspecionada"; agora "Inspeção antiga".

Conferido por leitura: escopo, `RepairComponent` sem mudança de texto/custo/tempo/panes, plano da zona só com itens do `ReplacementPlan`, nenhum `part.Health` novo, zonas e testes conforme a spec.

**Não testado:** nada foi visto no app (itens do § 7 da spec). Limite: Esc não fecha a zona se outra janela do app (ex.: HUD) estiver visível.
