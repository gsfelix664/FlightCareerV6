# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-12-01 (56ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** integrados na base (`db93d59`): rodízio semanal do pool de **Navegação VFR iniciante** (sorteio ponderado 1/distância, semente origem + semana), **`LimitCandidates`** mantendo sempre os tier 1-2 além de 600 NM e **`orgaos`** com destino de saúde ×10. Build 0 erros, **1.638 testes**.
**Simulação de cobertura (SBMT, 50 quadros):** programa descartável no scratchpad (não versionado). Depois das correções: `vip_internacional` 94%, `executivo_corporativo` 96%, `orgaos` 52%, VFR ida 21/21 em 50 semanas.
**Próxima tarefa:** a definir pelo usuário. BLUEPRINT-MODELO **adiado** (2026-11-30).

## Decisões abertas (usuário)
- `uti_longa_distancia` (e `medevac_remoto`) seguem com hospital ×100: com os distantes sempre presentes, `uti_longa_distancia` caiu para 17% de cobertura. Baixar para ×10 também?
- Versionar a simulação de cobertura como comando do Replay (`board-report --radius-coverage`)?
- Ideias de repos analisados: filtro por aproximação (ILS/RNAV) e crédito/hora no quadro (msfs2024-mission-companion); "modos" `.md` e script `doctor` para os agentes (career-ops).

## Conferir no app/MSFS (usuário)
- Quadro novo em SBMT: destinos VFR variando entre semanas de carreira; tipos de longo alcance com destinos distantes.
- Twin Otter/C152 com carga do EFB → briefing "Payload e PAX" e combustível = EFB; mercado e cartão do briefing.
- Hangar: pontos, turbina/jato, avião sem peças, "Seguro vencido (NO-GO)" (status segue "PRONTA PARA VOO").
- Destino de hidráulico, pneumático/pressurização/oxigênio/fogo, hélice, antenas.

## BLUEPRINT-MODELO (adiado; spec/arquitetura → Opus)
- Desenho vetorial próprio por modelo; hoje `tools/blueprints/gen_blueprints.py` → `blueprints.json` (22 silhuetas, 46 modelos). Referências em `referencias/blueprints/INDICE.md` (faltam Grand Caravan, NXCub, Twin Otter, CT, ES-30). Monomotores com pontos amontoados.

## Pendências
- Panorâmico gera 2-3 pax para o C152 (máx. 1 pax/530 lb); traslado de posicionamento de 279 NM na fase 1.
- Hangar: tirar chips `FlaggedParts` das categorias (plano `hangar-efb.md` § 7).
- Escalas: `DistanceNM` após parada vira reta; duas multi-escala dividem o rastreador; ponto restaurado vale para outra missão com o mesmo ICAO.
- Aeroportos: `SDNY` nome errado; SBJF sem `mro`; `DbUpdateConcurrencyException` (`SimAirportSyncStore` ~330-400). SBST (base militar) sem torre no banco.
- Barra de carga sem os 170 lb do piloto; METAR em cache sem aviso; combustível fixo 6,0 lbs/gal; `SimPauseDetector` no solo.
- Git: branches integradas (`feat/vfr-ida-rodizio`, `fix/*`, `preview/conferencia-noite`) e worktree `..\FLIGHTCAREERV6-gemini` podem ser apagadas com OK; `main` atrás.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
