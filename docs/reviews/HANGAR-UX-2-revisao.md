# Revisão HANGAR-UX-2 — ViewModels e coluna central

**Veredito: APROVADO**, com ajustes de layout levados à HANGAR-UX-3 (Claude, 2026-12-23), commit `e8d70dd`.

- ViewModels lidos linha a linha: cada ação chama o comando que já existia; preço da peça sai do mesmo plano da troca.
- Tela conferida em imagens geradas da `HangarView` com uma cópia do banco (1124, 1600 e 2284 px): dados reais dos dois aviões, tudo conhecido, pane que impede o voo, anual e seguro vencidos, modo clássico. Sem erro de binding.
- Build 0 erros; 2359 testes passam.

## Ajustes feitos na revisão (Claude)
- Motivo do cartão: o nome de uma peça sozinho não dizia o problema ("Pneus."). Agora "Pneus: perto do limite."; com vários itens, cita o primeiro ("15 peças do motor sem inspeção recente e mais 2 itens recomendados.").
- Barra do óleo no mesmo sentido das outras (cheia = recém-trocado); `IsElapsedBar` saiu.

## Ajustes pedidos na HANGAR-UX-3
- Coluna central estreita: diagrama e áreas empilhados; nome de peça não pode quebrar em pedaços; revisões em 2 colunas.
