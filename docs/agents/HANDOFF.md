# Passagem de sessão

> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-28 (36ª sessão), Gemini Neon. Branch `feat/hud-tablet` (base `feat/component-health-system`). **HUD-TABLET commitado e enviado (`origin/feat/hud-tablet`), pendente de conferência no app/MSFS e revisão/merge.**

## Estado
- **BRIEF-LINHA (B5)** commitada em `fix/brief-linha` (`f87ea59`). Pendente de revisão/merge e conferência no app/MSFS.
- **E2C-3** commitada em `feat/e2c-3` (`c12aa74`, 5 tipos sem SimVar nova, 1.357 testes OK). Pendente de revisão/merge e conferência no app/MSFS.
- **HUD-TABLET** commitada em `feat/hud-tablet` e enviada para `origin/feat/hud-tablet`: modo Tablet horizontal (`920x560`), 3 abas (`VOO`, `BRIEFING`, `SERVIÇOS`), iniciar/cancelar voo pelo HUD e mapa grande à direita. Build 0 erros e **1.356/1.356** testes OK. **Não testado no app/MSFS.**
- **HANGAR-REDESENHO, EXCEDENCIAS, OFICINA-TEMPO-JOGO, MAPA-COORD, TELEMETRIA-RECARGA, NAV-IDA, SEM-PORCENTO, MAPA-ESCALAS, BRIEF-NAV, HANGAR-AVISOS, LIMPA-MAPA e POUSO-DANO** integrados em `feat/component-health-system`, pendentes de conferência no app/MSFS.

## Próximas tarefas
1. **Conferência no app e no MSFS:** `HUD-TABLET` (alternância de modos, abas, abastecimento/seguro/iniciar voo pelo HUD e mapa), `BRIEF-LINHA`, `E2C-3`, novo layout do Hangar (E5), pausa (`Pause_EX1`), slew, táxi lento, C152 flap 10° > 85 kt, watchdog, oficina em tempo de jogo e coordenadas no briefing.
2. **Fila seguinte:** `AIRSIM-2` (spec Opus/Neon; depende do MSFS), E2C-4 (`pulverizacao`, `adaptacao_noturna`, `evacuacao_por_do_sol` — depende de SimVars no MSFS), W&B/detecção de aeronave (`docs/plans/simconnect-wb-deteccao-aeronave.md`).
3. **PC do escritório:** `git pull` e `tools/agents/install-global.sh`.

## Pendências
- Precisam do MSFS: HUD em modo tablet, linha do briefing (`BRIEF-LINHA`), voo dos 5 tipos da E2C-3, óleo (`GENERAL ENG OIL LEAKED PERCENT`), desempenho no amarelo, toque (`TOQUE-NORMAL`) contra o REC.
- Teste de XP do pouso forçado só confere `XP > 0`.
- Mercado: textos fixos de pneus e aviônicos podem contradizer o estado mostrado.
- RBAC 61.81 conferido só pela orientação da ANAC (150 NM, dois pousos completos), não pelo texto vigente.

## Decisões abertas do usuário
- Altitude da área genérica (`achados-voo-sdco.md`); manter Ctrl+Alt+O.

## Notas
- Repositório público: não commitar dados do simulador sem perguntar. `REGRAS_tiers.txt` (se existir) é do usuário.
- `C:/projetos/ref/` tem `atools` e `littlenavmap` (GPL, só consulta). Base LNM: `references/lnm/` (fora do git).
- PC do escritório: 4 GB, uma tarefa do Gemini por vez.
- App aberto trava o build: use `-p:OutDir=<scratchpad>`; testes sem `OutDir`.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/` (hora local); REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC). Sonda rápida do sim: `dotnet run --project src/FlightCareer.SimVarProbe -- --duration 5 --filter "<regex>"`.
