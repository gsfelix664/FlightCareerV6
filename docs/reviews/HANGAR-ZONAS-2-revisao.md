# Revisão HANGAR-ZONAS-2 (Claude, 2026-12-03)

**Veredito: APROVADO** (com 1 ajuste feito na revisão).

1. `HangarView_Unloaded` cancelava o evento de rolagem e nada o reassinava: depois de um Unloaded/Loaded, "Ver todas as peças" deixaria de rolar. Removido (a tela vive tanto quanto o ViewModel).

Conferido por leitura: escopo, `UpdateReplacementPlans()` e `SyncSelectedZoneState()` após carga e troca de avião, `null` não é troca de avião, nenhum `part.Health` novo, regras puras e testes conforme a spec.

**Conferido em execução** (tela renderizada fora do app, cópia do banco, C152): sem peças inspecionadas, com peças em vários estados e modo clássico; rolagem de "Ver todas as peças"; uma categoria por vez; busca "HELICE" acha "hélice"; busca vazia; "Expandir/Recolher todas"; lista, busca, categorias e zona sobrevivem à recarga. Sem erros de binding nessas telas.

**Não testado:** cliques reais (Esc, "⋯", Inspecionar, Trocar), filtro na recarga, troca entre dois aviões, coluna estreita, outros modelos, MSFS.
