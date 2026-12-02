# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-12-02 (59ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** integrados na base os contratos com escala (CES-1 e CES-2, plano `docs/plans/contratos-escala-cancelamento.md`): a interface não fica mais em "ATIVO" após a perna, o overlay diz "ESCALA CONCLUÍDA", o hangar explica o voo "em preparação", os erros vão para `logs/app-errors.log`, remover do manifesto um contrato com escalas o zera e o devolve ao quadro da origem original. Build 0 erros, **1.683 testes**. Não testado no MSFS.
**Próxima tarefa:** a definir pelo usuário. Sugestão: conferir os contratos com escala no app/MSFS (abaixo). BLUEPRINT-MODELO **adiado** (2026-11-30).

## Conferir no app/MSFS (usuário)
- **Escalas (CES):** Triângulo VFR SBSJ → SBJD → SBST → SBSJ. Perna 1 e corte do motor em SBJD → overlay "ESCALA CONCLUÍDA", botão "INICIAR VOO AGORA", hangar abastece. Remover a missão do manifesto → aviso; some do quadro de SBJD; ferry a SBSJ → aparece lá zerada. Se travar, mande o `logs/app-errors.log` (pasta do app).
- Altitude: só missões geradas depois da correção; textos em MSL; HUD com a mesma faixa.
- **Sincronização de aeroportos** com o MSFS: `logs/airport-sync.log` deve terminar em "Fim (Completed)".
- Quadro em SBMT: panorâmico de 1 pax para o C152; traslado ≤ 150 NM na fase 1; destinos VFR variando; UTI longa variada.
- Twin Otter/C152 com carga do EFB → briefing "Payload e PAX" e combustível = EFB; mercado e cartão do briefing.
- Hangar: pontos, turbina/jato, avião sem peças, "Seguro vencido (NO-GO)" (status segue "PRONTA PARA VOO").
- Destino de hidráulico, pneumático/pressurização/oxigênio/fogo, hélice, antenas.

## Decisões abertas (usuário)
- Relevo: sem dado de terreno (nem função no SimConnect instalado). Mapa de altitude máxima por célula a partir de base pública seria tarefa própria.
- `SDNY`: o cenário do MSFS chama Nova Iguaçu de "Aeroclube de Ushuaia". Tabela de correção de nomes no seed?
- `SBJF` sem `mro`: sem fonte de oficina em Juiz de Fora; não incluído no `mro_hubs_curated.csv`.
- Ideias de repos analisados: filtro por aproximação (ILS/RNAV) e crédito/hora no quadro; "modos" `.md` e script `doctor`.

## BLUEPRINT-MODELO (adiado; spec/arquitetura → Opus)
- Desenho vetorial próprio por modelo; hoje `tools/blueprints/gen_blueprints.py` → `blueprints.json` (22 silhuetas, 46 modelos). Referências em `referencias/blueprints/INDICE.md` (faltam Grand Caravan, NXCub, Twin Otter, CT, ES-30).

## Pendências
- Hangar: tirar chips `FlaggedParts` das categorias (plano `hangar-efb.md` § 7).
- Escalas: duas multi-escala dividem o rastreador; ponto restaurado vale para outra missão com o mesmo ICAO; 1ª perna invalidada não guarda a origem original (`multi_stop` cai na origem atual). Limites em `docs/reviews/CES-2-revisao.md`.
- SBST (base militar) sem torre no banco (o cenário não tem objeto de torre).
- Barra de carga sem os 170 lb do piloto; METAR em cache sem aviso; combustível fixo 6,0 lbs/gal; `SimPauseDetector` no solo.
- Git: branches integradas (`fix/ces-1-escala-interface`, `feat/ces-2-cancelar-contrato`, `feat/vfr-ida-rodizio`, `fix/*`, `preview/conferencia-noite`) e worktree `..\FLIGHTCAREERV6-gemini` podem ser apagadas com OK; `main` atrás.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Cobertura com o banco real: copie `src/FlightCareer.UI/bin/Debug/net10.0-windows/flightcareer.db` e passe `--db <cópia>`.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros em `.../logs/app-errors.log`; REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
