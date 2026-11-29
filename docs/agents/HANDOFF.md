# Passagem de sessão

> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-29 (38ª sessão), Claude (PC de casa). Base `feat/component-health-system`.

## Estado
- **Integrado nesta sessão: SENSORES-REC** (revisão APROVADO, 1383 testes): "no solo" e slew chegam ao vivo; chaves ignoradas do `wear_rules.json` corrigidas (carregador agora rejeita chave desconhecida); regras de Va, spoiler, trem e arrefecimento só disparam na condição certa. **Não testado no MSFS.**
- Da 37ª sessão (EXCEDENCIAS, HANGAR-REDESENHO, HUD-TABLET, HUD-POUSO): integrados, **sem teste no app nem no MSFS.**
- **BRIEF-LINHA (`f87ea59`, `fix/brief-linha`) e E2C-3 (`c12aa74`, `feat/e2c-3`) não estão no GitHub:** ficaram no PC do escritório sem push.

## Próximo passo
1. **No PC do escritório:** `git push origin fix/brief-linha feat/e2c-3` (se os commits existirem lá). Depois, numa sessão do Claude: revisar os dois e fazer merge na base.
2. **Conferência no app e no MSFS (usuário):** HUD tablet (modos, abas, abastecimento/seguro/iniciar voo, matrícula na aba SERVIÇOS), Hangar novo (E5, blocos, filtros), pausa (`Pause_EX1`), slew, táxi lento, C152 flap 10° > 85 kt, pouso final no cartão, destino no HUD, oficina em tempo de jogo, coordenadas no briefing.
3. **Fila:** `AIRSIM-2` (depende do MSFS), E2C-4 (depende de SimVars), W&B/detecção de aeronave (`docs/plans/simconnect-wb-deteccao-aeronave.md`, dá para fazer sem simulador).

## Pendências
- **Sensores (precisam do MSFS):** C152 com óleo 17–29 °C (conferir `engine_high_power_cold_oil`) e alternador 62,2 A (a sobrecarga exige queda de tensão); conferir no voo `SIM ON GROUND`/slew e o limiar 0,75 de deflexão acima de Va (estimativa).
- `SimPauseDetector`: telemetria congelada também vale no solo com motor > 100 RPM; conferir se marcha lenta parada vira pausa.
- Precisam do MSFS: óleo (`GENERAL ENG OIL LEAKED PERCENT`), desempenho no amarelo, toque (`TOQUE-NORMAL`) contra o REC.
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
