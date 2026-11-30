# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-30 (53ª sessão: 4 tarefas da passagem + ajustes e blueprints do Hangar), Claude, PC de casa. Base `feat/component-health-system`.
**Próxima tarefa (decisão do usuário):** **BLUEPRINT-MODELO**: um desenho vetorial exclusivo para cada modelo do catálogo, o mais fiel possível às referências (spec/arquitetura → Opus).

## BLUEPRINT-MODELO (sair de `feat/hangar-blueprint`)
- Hoje: `tools/blueprints/gen_blueprints.py` (`SPECS` paramétricos, `MODELS`) gera `Infrastructure/Data/blueprints.json`, 22 silhuetas para 46 modelos; app em `AircraftDiagram` + `Domain/Parts/HangarBlueprints.cs`. Testes exigem âncora de toda categoria, distância ≥ 20.
- Fazer: uma silhueta por modelo, com proporções conferidas em cada foto; começar pelos que têm referência. Desenhos próprios, sem copiar/vetorizar imagem de terceiros.
- Referências: `referencias/blueprints/INDICE.md` (local, fora do git). **Faltam salvar** (pedir ao usuário): Grand Caravan, NXCub, Twin Otter, Flight Design CT, ES-30.
- Melhorar também: nos monomotores os pontos ficam amontoados no nariz/raiz da asa. Prévia: renderizar o JSON num programa WPF no scratchpad e mostrar ao usuário.

## Prontas para conferir (aprovadas na revisão, **só locais, sem push, fora da base**)
- `fix/escalas-progresso` (voo com escalas em partes; falta MSFS) e `chore/quadro-limpeza` (só remoções).
- Cadeia do Hangar, cada uma sai da anterior: `feat/hangar-efb-1` (seguro 3 planos/RETA) → `-efb-2` (tela) → `-efb-3` (4 barras clicáveis, slider âmbar, 17 categorias) → `feat/hangar-blueprint`.
- `preview/conferencia-noite`: base + tudo; build 0 erros, **1.614 testes**. Worktree `..\FLIGHTCAREERV6-gemini` (com cópia do banco): `dotnet run --project ..\FLIGHTCAREERV6-gemini\src\FlightCareer.UI` (fechar o app aberto antes, senão não recompila).
- Merge na base, com OK do usuário: escalas, `hangar-blueprint` (traz a cadeia), quadro-limpeza; conflito só no CHANGELOG (manter os lados).
- **Push recusado** pelo classificador de permissões do Claude Code; aguarda o usuário enviar ou liberar (a base tem 2 commits de passagem não enviados).

## Conferir/decidir (usuário)
- Hangar no app real: clique nos pontos, turbina/jato, avião sem peças, diálogo "Seguro vencido (NO-GO)". Visto só C152 e CAP-4 em capturas.
- Confirmar destino de hidráulico (comandos), pneumático/pressurização/oxigênio/fogo/emergência (equipamentos), hélice (motor), antenas (aviônicos).
- Com seguro vencido o status segue "PRONTA PARA VOO"; selo "CRÍTICO" aparece em grupo não inspecionado.
- Antigos: briefing com MSFS (checagem, METAR), cheque, "0 / 1 + piloto", destinos novos, barra de XP; AIRSIM-2 (copiar o banco, `logs/airport-sync.log`).
- PC do escritório: `git push origin fix/brief-linha feat/e2c-3`. Fila sem spec: AIRSIM-3, E2C-4, W&B/detecção, textos de RP.

## Pendências
- Escalas: `DistanceNM` após parada vira reta; duas missões multi-escala juntas dividem o rastreador; ponto restaurado vale para outra missão com o mesmo identificador.
- Aeroportos: `SDNY` como "Aeroclube de Ushuaia" perto de SJJR; SBJF sem `mro`; países sem oficina. `DbUpdateConcurrencyException` uma vez (`SimAirportSyncStore` ~330-400).
- Barra de carga sem os 170 lb do piloto; panorâmico 2-3 pax no C152; METAR usa estação em cache sem avisar; combustível fixo 6,0 lbs/gal; `wear_rules.json` sem `description`; inspeção diferida pode ficar aberta; sensores do C152; `SimPauseDetector` no solo.
- SimConnect fechado na saída não testado com MSFS; branches `fix/*` antigas integradas podem ser apagadas; stash `REORG-CATEGORIAS`; `main` atrás.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
