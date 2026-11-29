# Passagem de sessão

> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-29 (45ª sessão), Claude (PC de casa). Base `feat/component-health-system`.

## Estado
- **Specs QUADRO-MAPA-1 a 3 prontas** (`docs/agents/specs/`), ainda não delegadas. 1 antes de 2; a 3 é independente.
- **CARGA-F6:** carga de 20.000 lb ou mais exige a fase 6 (`phase` no perfil do catálogo). Quadros salvos mantêm a fase antiga até vencer. 1.422 testes, não testado na tela.
- **AIRSIM-2 integrada** (cliente SimConnect do importador de aeroportos; `docs/reviews/AIRSIM-2-revisao.md`). **Não testada no MSFS**; só fecha com o teste do usuário.
- VOO-CORR2 integrado (oficina agrupada, TGL 1–3, inspeções), não testado na tela nem no MSFS. Contratos antigos de circuito podem pedir até 6 TGL.
- **Decisão do usuário:** manter a calibração do flap do C152.
- **BRIEF-LINHA (`f87ea59`, `fix/brief-linha`) e E2C-3 (`c12aa74`, `feat/e2c-3`) não estão no GitHub:** ficaram no PC do escritório sem push.

## Próximo passo
0. **Delegar ao Gemini:** `tools/agents/gemini-task.sh QUADRO-MAPA-1 feat/quadro-mapa-1 docs/agents/specs/spec-QUADRO-MAPA-1.md` (e a 3 em paralelo, se a máquina aguentar; no escritório, uma por vez). Revisar `MainViewModel`/`BriefingViewModel` linha a linha; a 2 só depois do merge da 1.
1. **Teste da AIRSIM-2 (usuário):** fechar o app, recompilar, abrir com o MSFS 2024 no menu; acompanhar o texto no cabeçalho e `logs/airport-sync.log` (pasta do app): campos recusados, tamanho da lista, tempo, SBOK = Amontada, pistas de 10 aeroportos contra o Little Navmap, tela fluida; 2ª abertura sem pedir detalhes. Copiar `flightcareer.db` antes (a importação reescreve aeroportos e pistas).
2. **Conferir (usuário):** oficina agrupada, botões "Inspecionar", HUD tablet, destino no HUD, oficina em tempo de jogo, coordenadas no briefing, táxi lento; no MSFS, pouso final no HUD/tablet e óleo restante (gravar 95 aquece o óleo e baixa a pressão?).
3. **PC do escritório:** `git push origin fix/brief-linha feat/e2c-3`; depois revisar e fazer merge.
4. **Fila:** AIRSIM-3 (missões só com aeroporto do simulador, plano § 4.4), E2C-4 (SimVars), W&B/detecção (`docs/plans/simconnect-wb-deteccao-aeronave.md`), textos de roleplay (`docs/plans/missoes-locais-rp.md` § 6, plano futuro), quadro centrado no mapa (`docs/plans/quadro-mapa.md`).

## Pendências
- AIRSIM, para depois: prioridade da frota/missões na fila, `TAXI_PARKING`, militar pelo nome, excluídos voltando à fila.
- Várias inspeções de `wear_rules.json` sem `description`. Inspeção diferida pode ficar aberta sem pagar.
- **Sensores:** óleo do C152 em 18–28 °C o voo todo (`engine_high_power_cold_oil` não disparou); tensão do barramento principal sempre 0; limiar 0,75 de deflexão acima de Va sem teste.
- `SimPauseDetector`: conferir se marcha lenta parada no solo (> 100 RPM) vira pausa.
- Precisam do MSFS: desempenho no amarelo.
- Teste de XP do pouso forçado só confere `XP > 0`. Mercado: textos fixos de pneus e aviônicos podem contradizer o estado.
- RBAC 61.81 conferido só pela orientação da ANAC (150 NM, dois pousos completos), não pelo texto vigente.

## Decisões abertas do usuário
- Altitude da área genérica (`achados-voo-sdco.md`); manter Ctrl+Alt+O.

## Notas
- O Gemini não deve se autoaprovar: revisão e merge são do Claude (`docs/agents/ORQUESTRACAO.md`).
- Repositório público: não commitar dados do simulador sem perguntar. `REGRAS_tiers.txt` (se existir) é do usuário.
- `C:/projetos/ref/` (atools, littlenavmap; GPL, só consulta) não existe no PC de casa. Base LNM: `references/lnm/` (fora do git). SDK 2024 em `C:\MSFS 2024 SDK` (casa).
- PC do escritório: 4 GB, uma tarefa do Gemini por vez, sem MSFS.
- App aberto trava o build: use `-p:OutDir=<scratchpad>`; testes sem `OutDir`. Saída do dotnet pode vir em inglês.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/` (hora local); REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
