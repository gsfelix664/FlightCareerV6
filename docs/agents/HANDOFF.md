# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-30 (55ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** integrados na base: **MERCADO-EFB** (mercado no estilo EFB, só visual), cartão da aeronave ativa no briefing (`fix/brief-aeronave-ativa`) e **PESO-SIM** (payload pelas estações `PAYLOAD STATION WEIGHT:1..15` e combustível total por `FUEL TOTAL QUANTITY EX1`). Build 0 erros, **1.636 testes**.
**Conferir no app/MSFS (usuário):** Twin Otter no pátio com carga do EFB → briefing "Payload e PAX" verde (548) e combustível = EFB; repetir num C152/C172; mercado (compra/venda/anúncio reais) e o cartão do briefing com nome longo.
**Achado (medido na sonda, 2026-11-30):** `FUEL TOTAL QUANTITY` já inclui o não utilizável também no sistema moderno (Twin Otter: = EX1); somar `UNUSABLE` era contagem dupla.
**Próxima tarefa:** a definir pelo usuário. BLUEPRINT-MODELO **adiado** (2026-11-30).

## BLUEPRINT-MODELO (adiado; quando voltar: spec/arquitetura → Opus)
- Um desenho vetorial exclusivo para cada modelo do catálogo, o mais fiel possível às referências; desenhos próprios, sem copiar/vetorizar imagem de terceiros.
- Hoje: `tools/blueprints/gen_blueprints.py` (`SPECS`, `MODELS`) gera `Infrastructure/Data/blueprints.json`, 22 silhuetas para 46 modelos; app em `AircraftDiagram` + `Domain/Parts/HangarBlueprints.cs`. Testes exigem âncora de toda categoria, distância ≥ 20.
- Referências: `referencias/blueprints/INDICE.md` (local, fora do git). **Faltam salvar:** Grand Caravan, NXCub, Twin Otter, Flight Design CT, ES-30.
- Melhorar também: nos monomotores os pontos ficam amontoados no nariz/raiz da asa. Prévia: renderizar o JSON num programa WPF no scratchpad e mostrar ao usuário.

## Git
- Push da base **não feito** (usuário pede; o classificador do Claude Code já recusou). Branches integradas e `preview/conferencia-noite` + worktree `..\FLIGHTCAREERV6-gemini` podem ser apagadas com OK do usuário.

## Conferir/decidir (usuário)
- Hangar no app real: clique nos pontos, turbina/jato, avião sem peças, diálogo "Seguro vencido (NO-GO)". Visto só C152 e CAP-4 em capturas.
- Confirmar destino de hidráulico (comandos), pneumático/pressurização/oxigênio/fogo/emergência (equipamentos), hélice (motor), antenas (aviônicos).
- Com seguro vencido o status segue "PRONTA PARA VOO"; selo "CRÍTICO" aparece em grupo não inspecionado.
- Antigos: briefing com MSFS (checagem, METAR), cheque, "0 / 1 + piloto", destinos novos, barra de XP; AIRSIM-2 (copiar o banco, `logs/airport-sync.log`).
- PC do escritório: `git push origin fix/brief-linha feat/e2c-3`. Fila sem spec: AIRSIM-3, E2C-4, W&B/detecção, textos de RP.

## Pendências
- Hangar: tirar os chips amarelos `FlaggedParts` das categorias (redundantes com as barras; plano `hangar-efb.md` § 7). Mudança pequena, fazer quando houver oportunidade.
- Escalas: `DistanceNM` após parada vira reta; duas missões multi-escala juntas dividem o rastreador; ponto restaurado vale para outra missão com o mesmo identificador.
- Aeroportos: `SDNY` como "Aeroclube de Ushuaia" perto de SJJR; SBJF sem `mro`; países sem oficina. `DbUpdateConcurrencyException` uma vez (`SimAirportSyncStore` ~330-400).
- Barra de carga sem os 170 lb do piloto; panorâmico 2-3 pax no C152; METAR usa estação em cache sem avisar; combustível fixo 6,0 lbs/gal; `wear_rules.json` sem `description`; inspeção diferida pode ficar aberta; sensores do C152; `SimPauseDetector` no solo.
- SimConnect fechado na saída não testado com MSFS; branches `fix/*` antigas integradas podem ser apagadas; stash `REORG-CATEGORIAS`; `main` atrás.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
