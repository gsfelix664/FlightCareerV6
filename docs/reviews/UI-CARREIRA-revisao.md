# Revisão UI-CARREIRA (Claude, 2026-12-18)

**Veredito: APROVADO com correções feitas pelo revisor** (commit `fix(ui)` na mesma branch).

Conferido: escopo, `MainViewModel.cs` linha a linha, `PhaseProgress` e testes, XAML, auditoria do executor (nenhuma ação a conferir) e a janela real renderizada fora da tela em 1400x800 com quatro situações.

Corrigido:
1. `InitializeForPilotAsync` roda no timer de 60 s, fora da thread da UI, e `Career.Update` mexia em listas ligadas à tela (exceção engolida pelo `catch` do ciclo do mundo vivo). Agora passa pelo `Dispatcher`.
2. Com a janela em 800 px, "HUD OVERLAY" e "Debug SimConnect" ficavam cortados. Menu lateral mais compacto.
3. 999,97 h aparecia como "1,000.0 h" no resumo e na dica do anel. Agora arredonda para baixo.
4. Recarga sem mudança não recria mais a trilha (perdia o foco do teclado).

Não testado: cliques e homologação no app com o banco, e a correção 1 em execução (conferida só por leitura).
