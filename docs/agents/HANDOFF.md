# Passagem de sessão

> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-29 (42ª sessão), Claude (PC de casa). Base `feat/component-health-system`.

## Estado
- **VOO-CORR2 integrado:** oficina agrupada (motor+óleo; elétrica+ignição+instrumentos; trem+pneus+freios), circuito com 1–3 TGL, textos e botões de inspeção (correções c, d, e), "Interditada" com pane NO-GO, inspeção paga revela as peças. Não testado na tela nem no MSFS. Contratos antigos de circuito podem pedir até 6 TGL até vencerem.
- Hélice e flaps do C152 conferidos: dano pequeno e coerente. **Usuário decidiu manter a calibração do flap.**
- Voo SBMT→SDAI anterior concluído; pane de freio OK.
- **BRIEF-LINHA (`f87ea59`, `fix/brief-linha`) e E2C-3 (`c12aa74`, `feat/e2c-3`) não estão no GitHub:** ficaram no PC do escritório sem push.

## Próximo passo
1. **Conferir (usuário):** oficina agrupada, botões "Inspecionar", HUD tablet, destino no HUD, oficina em tempo de jogo, coordenadas no briefing, táxi lento; no MSFS, pouso final no HUD/tablet e óleo restante (gravar 95 aquece o óleo e baixa a pressão?).
2. **PC do escritório:** `git push origin fix/brief-linha feat/e2c-3`; depois revisar e fazer merge.
3. **Fila:** `AIRSIM-2` (MSFS), E2C-4 (SimVars), W&B/detecção de aeronave (`docs/plans/simconnect-wb-deteccao-aeronave.md`, sem simulador).

## Pendências
- Várias inspeções de `wear_rules.json` ainda sem `description` (aparecem com o texto genérico).
- Inspeção diferida (ex.: flap) pode ficar aberta sem pagar; o usuário não pediu mudança.
- **Sensores:** óleo do C152 ficou em 18–28 °C o voo todo (baixo demais; `engine_high_power_cold_oil` não disparou); tensão do barramento principal leu sempre 0 (alternador pico 62,8 A, sem sobrecarga); limiar 0,75 de deflexão acima de Va sem teste.
- `SimPauseDetector`: conferir se marcha lenta parada no solo (> 100 RPM) vira pausa.
- Precisam do MSFS: desempenho no amarelo.
- Teste de XP do pouso forçado só confere `XP > 0`. Mercado: textos fixos de pneus e aviônicos podem contradizer o estado.
- RBAC 61.81 conferido só pela orientação da ANAC (150 NM, dois pousos completos), não pelo texto vigente.

## Decisões abertas do usuário
- Altitude da área genérica (`achados-voo-sdco.md`); manter Ctrl+Alt+O.

## Notas
- O Gemini não deve se autoaprovar: revisão e merge são do Claude (`docs/agents/ORQUESTRACAO.md`).
- Repositório público: não commitar dados do simulador sem perguntar. `REGRAS_tiers.txt` (se existir) é do usuário.
- `C:/projetos/ref/` tem `atools` e `littlenavmap` (GPL, só consulta). Base LNM: `references/lnm/` (fora do git).
- PC do escritório: 4 GB, uma tarefa do Gemini por vez, sem MSFS.
- App aberto trava o build: use `-p:OutDir=<scratchpad>`; testes sem `OutDir`. Saída do dotnet pode vir em inglês (`Passed!`, `Error(s)`).
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/` (hora local); REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
