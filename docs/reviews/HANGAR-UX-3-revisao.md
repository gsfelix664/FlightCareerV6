# Revisão HANGAR-UX-3 — colunas laterais e limpeza

**Veredito: APROVADO** (Claude, 2026-12-23), commit `f1e4eb1`, com ajustes pequenos do revisor.

- Diff dos ViewModels, do Domain e do code-behind lido linha a linha; os testes removidos cobriam só `AircraftStatusEvaluator.Evaluate` e textos apagados, e o relatório diz qual teste novo substitui cada um.
- Tela conferida em imagens da `HangarView` com cópia do banco, em 924, 1124, 1600 e 2284 px: dados reais dos dois aviões, tudo conhecido, pane que impede o voo, anual e seguro vencidos, modo clássico, perda total e hangar vazio. Sem erro de binding.
- Build 0 erros; 2356 testes + 214 do piloto de teste. Auditoria do executor: só a exclusão de `DefectRowViewModel.cs`, pedida na spec.

## Ajustes do revisor
- Chips da frota em duas linhas abaixo de 300 px (com 228 px saíam cortados na janela padrão).
- Cartão da frota: "Seguro básico/padrão/total" ou "Sem seguro" no lugar de `RETA BÁSICO`/`ALL-RISK`/`SEG. VENCIDO`; o nome completo está na dica.
- Seguro recolhido sem repetir plano e dias; combustível planejado em duas linhas; "Pátio" no lugar de "Aeródromo".
- Painel da área empilhado cresce com o conteúdo (até 420 px), em vez de altura fixa com espaço vazio.
- Hangar vazio: o divisor da direita não fica mais por cima do texto.

## Não testado
Cliques, dicas, `Esc`, janela aberta de verdade e o HUD; nada no MSFS.
