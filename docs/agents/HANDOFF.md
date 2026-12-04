# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-12-04 (65ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** integrados na base: textos das panes (PANES-TEXTOS), batida no solo com dano frontal (COLISAO), botão único no Hangar, quadro (filtro e largura), acentos, `iniciar.bat`, MISSAO-ORIGEM, BRIEF-PERNAS, CONTRATO-CICLO, FONTES-PADRAO o rótulo do ICAO de origem/destino final no mapa do roteiro e a linha magenta do HUD (avião → próximo waypoint, `NextWaypointResolver`). Build 0 erros, **1.825 testes**. Não conferidos na tela nem no MSFS.
**Próxima tarefa:** multipernas, `docs/plans/multipernas-manifesto.md` (só plano; começar por MP-1; decisões no § 5). BLUEPRINT-MODELO **adiado**.

## Conferir no app/MSFS (usuário)
- **Linha magenta no HUD:** triângulo VFR → linha vai ao ponto de reporte, depois SDFT, SBPC e volta; troca ao passar o reporte e ao validar cada escala.
- **Mapa do briefing:** triângulo VFR mostra o ICAO da origem (rótulo verde), sem duplicar quando volta à origem.
- **Fontes (mín. 12):** abrir todas as telas e procurar texto cortado.
- **Novo:** triângulo de SBMT volta a sair de SBMT; dois contratos iguais = uma perna; SBSJ (pax) + SBTA (carga); batida em árvore/solo gera dano frontal; botão único no Hangar.
- **Escalas (CES):** Triângulo VFR SBSJ → SBJD → SBST → SBSJ. Perna 1 e corte do motor em SBJD → overlay "ESCALA CONCLUÍDA", botão "INICIAR VOO AGORA", hangar abastece. Remover a missão do manifesto → aviso; some do quadro de SBJD; ferry a SBSJ → aparece lá zerada. Se travar, mande o `logs/app-errors.log` (pasta do app).
- Altitude: só missões geradas depois da correção; textos em MSL; HUD com a mesma faixa.
- **Sincronização de aeroportos** com o MSFS: `logs/airport-sync.log` deve terminar em "Fim (Completed)".
- Quadro em SBMT: panorâmico de 1 pax para o C152; traslado ≤ 150 NM na fase 1; destinos VFR variando; UTI longa variada.
- Twin Otter/C152 com carga do EFB → briefing "Payload e PAX" e combustível = EFB; mercado e cartão do briefing.
- Hangar: etiquetas Trem/Motor; ícone de troca nas peças boas; "Reparar tudo" no cartão; Inspecionar/Trocar; Esc; coluna estreita; bimotor, A320, 747.
- Destino de hidráulico, pneumático/pressurização/oxigênio/fogo, hélice, antenas.

## Decisões abertas (usuário)
- Relevo: sem dado de terreno (nem função no SimConnect instalado). Mapa de altitude máxima por célula a partir de base pública seria tarefa própria.
- `SDNY`: o cenário do MSFS chama Nova Iguaçu de "Aeroclube de Ushuaia". Tabela de correção de nomes no seed?
- `SBJF` sem `mro`: sem fonte de oficina em Juiz de Fora; não incluído no `mro_hubs_curated.csv`.
- Ideias de repos analisados: filtro por aproximação (ILS/RNAV) e crédito/hora no quadro; "modos" `.md` e script `doctor`.

## BLUEPRINT-MODELO (adiado; spec/arquitetura → Opus)
- Desenho vetorial próprio por modelo; hoje `tools/blueprints/gen_blueprints.py` → `blueprints.json` (22 silhuetas, 46 modelos). Referências em `referencias/blueprints/INDICE.md` (faltam Grand Caravan, NXCub, Twin Otter, CT, ES-30).

## Pendências
- Escalas: duas multi-escala dividem o rastreador; ponto restaurado vale para outra missão com o mesmo ICAO (MP-6). Limites em `docs/reviews/CES-2-revisao.md`.
- SBST (base militar) sem torre no banco (o cenário não tem objeto de torre).
- Barra de carga sem os 170 lb do piloto; METAR em cache sem aviso; combustível fixo 6,0 lbs/gal; `SimPauseDetector` no solo.
- Git: `main` atrás; branches locais e worktree integradas foram limpas em 2026-12-03.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Cobertura com o banco real: copie `src/FlightCareer.UI/bin/Debug/net10.0-windows/flightcareer.db` e passe `--db <cópia>`.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros em `.../logs/app-errors.log`; REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
