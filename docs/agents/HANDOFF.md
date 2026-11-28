# Passagem de sessão

> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-28 (33ª sessão), Gemini Neon + Hydrogen. Base `feat/component-health-system`. **HANGAR-REDESENHO revisada e integrada.**

## Estado
- **HANGAR-REDESENHO feito (E5 + sugestões 1–9):** `PartHangarView` corrige E5 (`KnownAtAirframeHours == null` → `Uncertain`/`Unknown`); `PartInspectionScope`, `PartVisualBlocks`, `StaleAgeText`, `LatestCheckText` e filtros no domínio; `HangarView`/`PilotAircraftWrapper`/`ComponentRowViewModel` com barra de 4 blocos, 2 colunas, pílulas de resumo, barra proporcional em `CONDIÇÃO GERAL`, `Walkaround · $0` no card de inspeções com hover ciano e zero `%` de condição (modo clássico preservado). Build ok, 1.348/1.348. Revisão: `docs/reviews/HANGAR-REDESENHO-revisao.md`. **Não conferido com o app aberto nem no MSFS.**
- **EXCEDENCIAS, OFICINA-TEMPO-JOGO, MAPA-COORD, TELEMETRIA-RECARGA, NAV-IDA, SEM-PORCENTO, MAPA-ESCALAS, BRIEF-NAV, HANGAR-AVISOS, LIMPA-MAPA e POUSO-DANO** integrados em `feat/component-health-system`, pendentes de conferência no app/MSFS.

## Próximas tarefas
1. **Tarefa 12 — `BRIEF-LINHA` (B5, sessão Sonnet/Hydrogen):** se ainda ocorrer após testar `TELEMETRIA-RECARGA` no MSFS, redesenhar linha tracejada do briefing na 1ª posição válida e ignorar 0/0 durante carregamento (`BriefingViewModel`, quente).
2. **Conferência no app e no MSFS:** novo layout do Hangar (E5, 4 blocos, 2 colunas, filtros, hover de inspeções, Walkaround no card), pausa (`Pause_EX1`/congelamento), slew no pátio, táxi lento (< 12 kt), C152 flap 10° > 85 kt, watchdog de desconexão, oficina em tempo de jogo, coordenadas no briefing e HUD sem rótulos.
3. **Fila seguinte:** `AIRSIM-2` (spec Opus/Neon; depende do MSFS), HUD em modo tablet (`docs/plans/hud-modo-tablet.md`, quando pedido), 8 tipos da E2C, W&B/detecção de aeronave (`docs/plans/simconnect-wb-deteccao-aeronave.md`).
4. **PC do escritório:** `git pull` e `tools/agents/install-global.sh`.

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
