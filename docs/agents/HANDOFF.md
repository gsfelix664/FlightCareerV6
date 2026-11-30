# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-29 (50ª sessão: spec HANGAR-EFB escrita), Claude (PC de casa). Base `feat/component-health-system`.
**Próxima sessão (Gemini):** implementar a **BRIEF-EFB-1** e, em seguida, a **BRIEF-EFB-2** (`docs/agents/specs/spec-BRIEF-EFB.md`; decisões em `docs/plans/briefing-efb.md` § 5), saindo do `feat/quadro-mapa-5d` (ou da base, se ele já estiver integrado). Depois, **HANGAR-EFB-1 e -2** (`docs/agents/specs/spec-HANGAR-EFB.md`; decisões em `docs/plans/hangar-efb.md`). O Claude revisa; os arquivos quentes linha a linha.

## Como trabalhar (o Gemini também pode seguir sozinho; decisão do usuário, 2026-11-29)
- Uma tarefa por branch (`feat/...`), saindo da base; build e testes filtrados (`AGENTS.md` › 3); relatório em `docs/reviews/<ID>-relatorio.md` com a checklist de `ORQUESTRACAO.md` preenchida item a item.
- **Aprovação = o usuário conferir na tela.** Merge na base só com o OK explícito do usuário (`FC_ALLOW_PROTECTED=1 git merge --no-ff`); push só quando ele pedir. O Claude revisa depois o que foi integrado.
- `git add` só dos arquivos da tarefa (nunca `-A`): em 2026-11-29 um `add -A` misturou trabalho de outra sessão. Confira o branch com `git status` antes de cada commit.

## Estado
- **Quadro em mapa:** QUADRO-MAPA-1 e QUADRO-MAPA-3 integradas na base. **Quadro novo em 3 colunas** (lista de cartões | mapa radar | missão e lote, protótipo "AeroDispatch") pronto no `feat/quadro-mapa-5d` (`84a20f2`), que contém a QUADRO-MAPA-2 e as 5A, 5B, 5C e 5D (rolagem fina, divisores, enquadramento só ao abrir), todas com código aprovado pelo Claude (`docs/reviews/QUADRO-MAPA-5*-revisao.md`); 1.535 testes. O usuário aprovou o visual da 5C ("ficou bom"); a 5D ainda não foi vista. A QUADRO-MAPA-4 foi abandonada. Decisões em `docs/plans/quadro-mapa.md` § 4, itens 10 a 13.
- **XP-BARRA integrada:** XP, falta para o nível, horas e dinheiro na barra lateral. Não conferida na tela.
- Base: build 0 erros, **1.462 testes**. Nada disso testado no MSFS.
- CARGA-F6, AIRSIM-2, VOO-CORR2 integrados, sem teste no MSFS. Decisão: manter a calibração do flap do C152.
- **BRIEF-LINHA (`fix/brief-linha`) e E2C-3 (`feat/e2c-3`)** só no PC do escritório, sem push.

## Tarefas restantes (em ordem)
1. **Conferir a 5D na tela (usuário):** a pasta principal está no `feat/quadro-mapa-5d` (compilar com o app fechado). Se aprovado: `FC_ALLOW_PROTECTED=1 git merge --no-ff feat/quadro-mapa-5d` na base (só a 5d; os branches 2/5a/5b/5c ficam contidos nela). Se não: ajustes num branch saindo do 5d.
1b. **BRIEF-EFB-1 e BRIEF-EFB-2 (Gemini):** ver o topo; a coluna direita (W&B da perna, combustível só leitura com autonomia/alcance/custo, atalho do Hangar, checagem no visual da captura) foi acrescentada em 2026-11-29 (plano § 6). Checagem em 4 itens sem o SimConnect (§ 6.7); custo comb. = gasto na perna (§ 6.9). Depois o usuário confere a tela.
1c. **HANGAR-EFB-1 (seguro em 3 planos, RETA obrigatório sem renovação automática, bloqueio do voo) e HANGAR-EFB-2 (tela com diagrama e sanfona) (Gemini):** a 1 sai da base depois do merge da BRIEF-EFB-1; a 2 precisa do `Themes/Quadro.xaml` da BRIEF-EFB-2. Valores do seguro e recomendações do plano (§ 3 e § 4) aprovados pelo usuário.
2. **Conferir na tela (usuário):** cartão "Informação" no briefing e barra lateral de XP.
3. **Depois do OK do quadro:** QUADRO-LIMPEZA (apagar `MissionPinFan`, parte sem uso de `MissionPinLayout` e testes, `MissionsDataGrid_PreviewKeyDown` morto em `MainWindow.xaml.cs`). Extras do protótipo fora de escopo (contratante, reputação, seletor de aeronave) só com pedido do usuário.
4. **Teste da AIRSIM-2 (usuário, MSFS 2024 no menu):** copiar `flightcareer.db` antes; acompanhar o cabeçalho e `logs/airport-sync.log`: campos recusados, tamanho da lista, tempo, SBOK = Amontada, pistas de 10 aeroportos contra o Little Navmap; 2ª abertura sem pedir detalhes.
5. **Conferir (usuário):** oficina agrupada, "Inspecionar", HUD tablet, destino no HUD, oficina em tempo de jogo, coordenadas no briefing, táxi lento; no MSFS, pouso final no HUD e óleo restante.
6. **PC do escritório:** `git push origin fix/brief-linha feat/e2c-3`; integrar depois de conferidos.
7. **Fila:** AIRSIM-3 (missões só com aeroporto do simulador, plano § 4.4), E2C-4 (SimVars), W&B/detecção (`docs/plans/simconnect-wb-deteccao-aeronave.md`), textos de RP (`docs/plans/missoes-locais-rp.md` § 6). Estas precisam de spec; sem spec, pergunte ao usuário antes.

## Pendências
- AIRSIM, depois: prioridade da frota/missões na fila, `TAXI_PARKING`, militar pelo nome, excluídos voltando à fila.
- Inspeções de `wear_rules.json` sem `description`; inspeção diferida pode ficar aberta sem pagar.
- Sensores: óleo do C152 em 18–28 °C o voo todo; tensão do barramento principal sempre 0; limiar 0,75 acima de Va sem teste. `SimPauseDetector`: marcha lenta no solo vira pausa?
- XP do pouso forçado só confere `XP > 0`. Mercado: textos fixos de pneus/aviônicos podem contradizer o estado. RBAC 61.81 só pela orientação da ANAC.

## Notas
- Decisão aberta: altitude da área genérica (`achados-voo-sdco.md`); manter Ctrl+Alt+O. Repositório público: não commitar dados do simulador sem perguntar.
- App aberto trava o build: `-p:OutDir=<pasta temporária>`; testes sem `OutDir`. SDK 2024 em `C:\MSFS 2024 SDK` (casa). PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/` (hora local); REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
