# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-12-01 (58ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** integrada na base a correção de altitude das missões (ALT-REF e ALT-REF2): ponto de reporte, instrução, cheque, panorâmico e trabalho aéreo contam do aeródromo mais próximo do ponto, não da origem. Build 0 erros, **1.659 testes**. Não testado no MSFS.
**Próxima tarefa:** a definir pelo usuário. BLUEPRINT-MODELO **adiado** (2026-11-30).

## Conferir no app/MSFS (usuário)
- Altitude: só missões geradas depois da correção (recompile o app); textos em MSL; HUD com a mesma faixa.
- Escalas: continuar o Triângulo VFR de SNOF → parada completa em SDWL → SBMT (deve pagar só no fim).
- **Sincronização de aeroportos** com o MSFS: ver `logs/airport-sync.log` (deve terminar em "Fim (Completed)").
- Quadro em SBMT: panorâmico de 1 pax para o C152; traslado ≤ 150 NM na fase 1; destinos VFR variando; UTI longa variada.
- Twin Otter/C152 com carga do EFB → briefing "Payload e PAX" e combustível = EFB; mercado e cartão do briefing.
- Hangar: pontos, turbina/jato, avião sem peças, "Seguro vencido (NO-GO)" (status segue "PRONTA PARA VOO").
- Destino de hidráulico, pneumático/pressurização/oxigênio/fogo, hélice, antenas.

## Decisões abertas (usuário)
- **Cancelar contrato com escalas:** `MainViewModel.RemoveMission` não zera `ProgressData`; reaceitar retoma as escalas (visto no código). Zerar?
- Relevo: sem dado de terreno (nem função no SimConnect instalado). Mapa de altitude máxima por célula a partir de base pública seria tarefa própria.
- `SDNY`: o cenário do MSFS chama Nova Iguaçu de "Aeroclube de Ushuaia". Tabela de correção de nomes no seed?
- `SBJF` sem `mro`: sem fonte de oficina em Juiz de Fora; não incluído no `mro_hubs_curated.csv`.
- Ideias de repos analisados: filtro por aproximação (ILS/RNAV) e crédito/hora no quadro; "modos" `.md` e script `doctor`.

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
