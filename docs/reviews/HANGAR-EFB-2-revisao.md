# HANGAR-EFB-2 — Revisão (Claude, 2026-11-30)

## Rodada 1: APROVADO com um ajuste feito pelo revisor
- Commit `ab7474f`. Build ok, 1.580 testes. Auditoria: única leitura fora da pasta foi o protótipo na Área de Trabalho (autorizada na spec).
- `HangarView` carregada num programa de teste com cópia do banco principal (C152): XAML sem erro; os 2 erros de binding são os comandos da janela (`ShowMarketCommand`, `OpenFerryWindowCommand`), esperados sem a `MainWindow`.
- Comandos e realces da tela antiga presentes; os bindings que saíram são os que a spec substitui (barra de condição geral, valores soltos do seguro).
- **Ajuste do revisor:** em 1280 px a ficha técnica (pousos, MTOW) e o preço da revisão de ignição ficavam cortados; trocado `TextTrimming` por `TextWrapping` em 6 textos.
- **Não conferido:** avião sem peças (modo clássico), grupo vermelho/quebrado (anel pulsando), clique no diagrama, divisores e app real. Não testado no MSFS.
- Observações para o usuário (sem mudança): o selo "CRÍTICO" do grupo (já existia: indica componente crítico) aparece mesmo com o grupo não inspecionado; com seguro vencido o status do avião segue "PRONTA PARA VOO", embora o voo seja bloqueado; os rótulos das barras de revisão cortam em tela estreita (há dica ao passar o mouse).
