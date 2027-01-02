# HUD-UNICO — revisão (Claude, 2027-01-02)

**Veredito: APROVADO**, com 2 correções feitas pelo revisor.

1. HUD minimizado pela barra de tarefas continua `IsVisible`: os avisos ficariam num HUD que ninguém vê. `DebugOverlayWindow.IsOnScreen` considera o `WindowState` e reage a `StateChanged`.
2. Voo sem contrato mostrava "Nenhum voo em andamento." no bloco CONTRATO. A visibilidade agora segue `ObjectiveCardViewModel.HasFlight`, e o `ObjectiveCardService` atualiza o conteúdo sempre que há voo.

Conferido: diff inteiro de código, um só template de aviso e de objetivos, encerramento do app sem abrir janela nova, `missions_golden.json` igual, auditoria do Gemini limpa. Imagens geradas da tela nos 3 modos, com e sem avisos.
Testes: 2521 + 219. **Não testado no MSFS nem visto no app aberto** (foco do simulador ao clicar num aviso, abrir e fechar o HUD em voo).
