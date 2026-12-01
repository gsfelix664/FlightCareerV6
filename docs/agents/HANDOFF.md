# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-12-01 (57ª sessão), Claude, PC de casa, sem o usuário (autorizado a seguir sozinho). Base `feat/component-health-system`.
**Estado:** integrados na base: hospital ×10 em `uti_longa_distancia`/`medevac_remoto` (decisão do usuário), **`board-report --radius-coverage`** no Replay (comando em `docs/agents/COMANDOS.md`), panorâmico de 1 pax + traslado longo fora da fase 1, e **correção dos Ids do seed** (causa da `DbUpdateConcurrencyException` na sincronização de aeroportos). Build 0 erros, **1.643 testes**.
**Próxima tarefa:** a definir pelo usuário. BLUEPRINT-MODELO **adiado** (2026-11-30).

## Conferir no app/MSFS (usuário)
- **Sincronização de aeroportos** com o MSFS: o `EnsureSchemaUpdatedAsync` converte os Ids na primeira abertura; ver `logs/airport-sync.log` (deve terminar em "Fim (Completed)").
- Quadro em SBMT: panorâmico de 1 pax para o C152; traslado de posicionamento ≤ 150 NM na fase 1; destinos VFR variando entre semanas; UTI de longa distância mais variada.
- Twin Otter/C152 com carga do EFB → briefing "Payload e PAX" e combustível = EFB; mercado e cartão do briefing.
- Hangar: pontos, turbina/jato, avião sem peças, "Seguro vencido (NO-GO)" (status segue "PRONTA PARA VOO").
- Destino de hidráulico, pneumático/pressurização/oxigênio/fogo, hélice, antenas.

## Decisões abertas (usuário)
- `SDNY`: o cenário do MSFS (via Little Navmap) chama Nova Iguaçu de "Aeroclube de Ushuaia". Criar uma tabela de correção de nomes no seed? (não feito: mecanismo novo).
- `SBJF` sem `mro`: não achei fonte de oficina em Juiz de Fora; sem fonte, não incluí no `mro_hubs_curated.csv`.
- Ideias de repos analisados: filtro por aproximação (ILS/RNAV) e crédito/hora no quadro; "modos" `.md` e script `doctor` para os agentes.

## BLUEPRINT-MODELO (adiado; spec/arquitetura → Opus)
- Desenho vetorial próprio por modelo; hoje `tools/blueprints/gen_blueprints.py` → `blueprints.json` (22 silhuetas, 46 modelos). Referências em `referencias/blueprints/INDICE.md` (faltam Grand Caravan, NXCub, Twin Otter, CT, ES-30).

## Pendências
- Hangar: tirar chips `FlaggedParts` das categorias (plano `hangar-efb.md` § 7).
- Escalas: `DistanceNM` após parada vira reta; duas multi-escala dividem o rastreador; ponto restaurado vale para outra missão com o mesmo ICAO.
- SBST (base militar) sem torre no banco (o cenário não tem objeto de torre).
- Barra de carga sem os 170 lb do piloto; METAR em cache sem aviso; combustível fixo 6,0 lbs/gal; `SimPauseDetector` no solo.
- Git: branches integradas (`feat/vfr-ida-rodizio`, `fix/*`, `preview/conferencia-noite`) e worktree `..\FLIGHTCAREERV6-gemini` podem ser apagadas com OK; `main` atrás.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Cobertura com o banco real: copie `src/FlightCareer.UI/bin/Debug/net10.0-windows/flightcareer.db` e passe `--db <cópia>`.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
