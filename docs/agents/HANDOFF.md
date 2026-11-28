# Passagem de sessão

> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-28 (32ª sessão), Gemini. Branch `fix/excedencias` (a partir de `feat/component-health-system`). **EXCEDENCIAS implementada (não commitada); aguarda revisão/merge.**

## Estado
- **EXCEDENCIAS feito (D7–D9 + achados SDCO):** `cessna-c152.json` v9 (`vfe:1` = 85 kt POH); `PartWearEngine` filtra slew (`ctx-is-slew-active`), solo (`requiresAirborne`), picos implausíveis de IAS (> 2× Vne) e aplica histerese (`hysteresis: 0.02` em `piston_rpm_overspeed`); `InspectionDefectPolicy` respeita `isGrounding`; `ground_tire_skid` exige GS > 12 kt; `FuelUsageAccumulator` trata queda transitória para 0 e micro-recuo (≤ 0,05 lb); `SimPauseDetector` + `Pause_EX1` suspendem tempo, qualidade e desgaste em pausa/slew. Build ok, 1.343/1.343. **Não testado no MSFS.**
- **OFICINA-TEMPO-JOGO, MAPA-COORD, TELEMETRIA-RECARGA, NAV-IDA, SEM-PORCENTO, MAPA-ESCALAS, BRIEF-NAV, HANGAR-AVISOS, LIMPA-MAPA e POUSO-DANO** integrados em `feat/component-health-system`, pendentes de conferência no app/MSFS.

## Próximas tarefas
1. **Revisão e merge de `fix/excedencias` → `feat/component-health-system`** (alterações no working tree, sem commit/push).
2. **Tarefa 10 — `HANGAR-REDESENHO` (sessão Opus para spec; Gemini implementa em etapas):** item E5 (peça nunca inspecionada sem ✓ verde) e sugestões 1–9 em `docs/plans/correcoes-voo-forcado-sdco.md`. `HangarViewModel` nunca em paralelo.
3. **Tarefa 12 — `BRIEF-LINHA` (B5, sessão Sonnet):** se ainda ocorrer após testar `TELEMETRIA-RECARGA` no MSFS, redesenhar linha tracejada do briefing na 1ª posição válida e ignorar 0/0 durante carregamento (`BriefingViewModel`, quente).
4. **Conferência no app e no MSFS:** pausa (`Pause_EX1`/congelamento), slew no pátio, táxi lento (< 12 kt), C152 flap 10° > 85 kt, watchdog de desconexão, oficina em tempo de jogo, coordenadas no briefing e HUD sem rótulos.
5. **Fila seguinte:** `AIRSIM-2` (spec Opus; depende do MSFS), HUD em modo tablet (`docs/plans/hud-modo-tablet.md`, quando pedido), 8 tipos da E2C, W&B/detecção de aeronave (`docs/plans/simconnect-wb-deteccao-aeronave.md`).
6. **PC do escritório:** `git pull` e `tools/agents/install-global.sh`.

## Pendências
- Precisam do MSFS: óleo (`GENERAL ENG OIL LEAKED PERCENT`); desempenho no amarelo; toque (`TOQUE-NORMAL`) contra o REC.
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
