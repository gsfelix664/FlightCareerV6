# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-12-05 (70ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** integrados na base: PANES-TEXTOS, COLISAO, botão único no Hangar, MISSAO-ORIGEM, BRIEF-PERNAS, CONTRATO-CICLO, FONTES-PADRAO, linha magenta do HUD, INSTR-DIST, VISUAL-REF, TGL-QUIQUE, DIALOGOS, INSPECAO-PRECOS e **todo o plano multipernas MP-1 a MP-7**: **MP-3** ordem da rota ótima (≤ 7 permutação, acima vizinho mais próximo) + ▲/▼ e "Rota automática" (`Mission.RouteOrder`), carga para escala de parada completa entregue na escala; **MP-4** combustível da rota inteira + reserva, ponto e custo de abastecimento, aviso em contrato sem reabastecimento; **MP-5** botões "Quadro local"/"Próxima perna" no overlay e filtro "Cabe a bordo"; **MP-6** um rastreador por contrato multi-escala, pontos restaurados por missão (nota por pouso removida a pedido do usuário: só XP por perna, MP-6B); **MP-7** espera no solo do bate-volta (`saude_familia` 90 min) com "Aguardar" no relógio de carreira; também MERCADO-CATEGORIA, DESTINO-FINAL, MAPA-ROTULO, METAR-CARD e AVIAO-CENTRO (código que tinha ficado fora do commit da INSPECAO-PRECOS). Build 0 erros, **1.951 testes**. Nada conferido na tela nem no MSFS.
**Próxima tarefa:** usuário roda `docs/plans/roteiro-msfs-multipernas.md` (§ 1 a 8) no MSFS e reporta. Sem tarefa de código pendente do plano; BLUEPRINT-MODELO **adiado**.

## Conferir no app/MSFS (usuário)
- **Diálogos novos:** login (apagar perfil), criar piloto, mercado (compra/venda/anúncio), traslado, remover contrato, iniciar voo bloqueado. Enter = Sim/OK, Esc = Não/Cancelar.
- **TGL:** decolar, quicar e decolar de novo → 0 TGL; circuito com pouso que quica e rola → 1 TGL.
- **Inspeções:** pouso duro → "Inspecionar · $250" (C152); duas pendentes → dica da anual; anual libera o NO-GO.
- **Mercado/mapa:** filtros JATO e TURBOÉLICE (TBM 930 turboélice); nó "Destino final" do briefing preenchido; card de METAR sem repetição; ícone do avião centrado na linha magenta.
- **Multipernas (MP-1 a MP-7), INSTR-DIST, VISUAL-REF:** seguir `docs/plans/roteiro-msfs-multipernas.md` § 1 a 8.
- **Linha magenta no HUD:** triângulo VFR → linha vai ao ponto de reporte, depois SDFT, SBPC e volta; troca ao passar o reporte e ao validar cada escala. Mapa do briefing: ICAO da origem em verde, sem duplicar.
- **Fontes (mín. 12):** abrir todas as telas e procurar texto cortado.
- **Novo:** triângulo de SBMT volta a sair de SBMT; dois contratos iguais = uma perna; SBSJ (pax) + SBTA (carga); batida em árvore/solo gera dano frontal; botão único no Hangar.
- **Escalas (CES):** Triângulo VFR SBSJ → SBJD → SBST → SBSJ. Perna 1 e corte do motor em SBJD → overlay "ESCALA CONCLUÍDA", botão "INICIAR VOO AGORA", hangar abastece. Remover a missão do manifesto → aviso; some do quadro de SBJD; ferry a SBSJ → aparece lá zerada. Se travar, mande o `logs/app-errors.log` (pasta do app).
- Altitude: só missões geradas depois da correção; textos em MSL; HUD com a mesma faixa. **Sincronização de aeroportos** com o MSFS: `logs/airport-sync.log` deve terminar em "Fim (Completed)".
- Quadro em SBMT: panorâmico de 1 pax para o C152; traslado ≤ 150 NM na fase 1; destinos VFR variando; UTI longa variada.
- Twin Otter/C152 com carga do EFB → briefing "Payload e PAX" e combustível = EFB; mercado e cartão do briefing.
- Hangar: etiquetas Trem/Motor; ícone de troca nas peças boas; "Reparar tudo" no cartão; Inspecionar/Trocar; Esc; coluna estreita; bimotor, A320, 747. Destino de hidráulico, pneumático/pressurização/oxigênio/fogo, hélice, antenas.

## Decisões abertas (usuário)
- **Inspeções:** com a anual escalada, 1 de 5 bots agressivos quebra no dia 691 no `career-stab`; aceitar ou suavizar mais?
- Referências visuais: cidades, rodovias e rios (GeoNames/OSM) e espaço aéreo SBP/SBR/SBD fora do Brasil (openAIP, licença NC) são tarefas próprias.
- Relevo: sem dado de terreno (nem função no SimConnect instalado). Mapa de altitude máxima por célula a partir de base pública seria tarefa própria.
- `SDNY` com nome errado no cenário ("Aeroclube de Ushuaia"): tabela de correção no seed? `SBJF` sem `mro` (sem fonte).

## Pendências
- MP-3: carga com destino igual ao destino **final** de um multi-escala não é agrupada com ele (vira unidade própria com o mesmo destino). Limites das escalas em `docs/reviews/CES-2-revisao.md`.
- MP-1: rota do overlay antes do voo (`DebugOverlayViewModel`) ainda usa todos os aceitos; com todos fora, o briefing mostra "Nenhum contrato aceito" junto do aviso.
- SBST (base militar) sem torre no banco (o cenário não tem objeto de torre).
- Barra de carga sem os 170 lb do piloto; METAR em cache sem aviso; combustível fixo 6,0 lbs/gal; `SimPauseDetector` no solo.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros em `.../logs/app-errors.log`; REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
- BLUEPRINT-MODELO (adiado; Opus): Desenho vetorial próprio por modelo; hoje `tools/blueprints/gen_blueprints.py` → `blueprints.json` (22 silhuetas, 46 modelos). Referências em `referencias/blueprints/INDICE.md` (faltam Grand Caravan, NXCub, Twin Otter, CT, ES-30).
