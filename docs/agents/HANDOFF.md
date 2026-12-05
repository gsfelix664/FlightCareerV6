# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-12-05 (68ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** integrados na base: PANES-TEXTOS, COLISAO, botão único no Hangar, quadro, acentos, `iniciar.bat`, MISSAO-ORIGEM, BRIEF-PERNAS, CONTRATO-CICLO, FONTES-PADRAO, rótulo ICAO no mapa, linha magenta do HUD, **MP-1** (voo leva só os contratos do aeródromo do avião) **MP-2** (avisos de capacidade por perna, `ManifestRules`, `exclusiveCabin`; só avisa) **MP-2B** (instrução/cheque não divide perna; panorâmico na fase 2), **INSTR-DIST** (distâncias RBAC 61; Atibaia só no cheque), **VISUAL-REF** (área sintética em represa/lago/ilha...) cheat de caixa no Debug, **TGL-QUIQUE**, **DIALOGOS** (`AppMessageBox` em toda a UI) e **INSPECAO-PRECOS** (anual cobre as pendentes; ocorrência = 40% da anual com teto; escala pela raiz do preço). Build 0 erros, **1.886 testes**. Branches `fix/tgl-quique-dialogos` e `fix/inspecao-precos` ainda não integrados na base (merge bloqueado pela permissão). Não conferidos na tela nem no MSFS.
**Próxima tarefa:** **MP-3** (ordem da rota; `docs/plans/multipernas-manifesto.md` § 4). Ao entregar cada MP, acrescentar o bloco dela em `docs/plans/roteiro-msfs-multipernas.md` (pedido do usuário: roteiro de testes no MSFS ao fim de todas). BLUEPRINT-MODELO **adiado**.

## Conferir no app/MSFS (usuário)
- **Diálogos novos:** login (apagar perfil), criar piloto, mercado (compra/venda/anúncio), traslado, remover contrato, iniciar voo bloqueado. Enter = Sim/OK, Esc = Não/Cancelar.
- **TGL:** decolar, quicar e decolar de novo → 0 TGL; circuito com pouso que quica e rola → 1 TGL.
- **Inspeções:** pouso duro → "Inspecionar · $250" (C152); duas pendentes → dica da anual; anual libera o NO-GO.
- **MP-1/2/2B, INSTR-DIST, VISUAL-REF:** seguir `docs/plans/roteiro-msfs-multipernas.md` § 1, 2, 2B e 2C.
- **Linha magenta no HUD:** triângulo VFR → linha vai ao ponto de reporte, depois SDFT, SBPC e volta; troca ao passar o reporte e ao validar cada escala.
- **Mapa do briefing:** triângulo VFR mostra o ICAO da origem (rótulo verde), sem duplicar quando volta à origem.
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

## BLUEPRINT-MODELO (adiado; spec/arquitetura → Opus)
- Desenho vetorial próprio por modelo; hoje `tools/blueprints/gen_blueprints.py` → `blueprints.json` (22 silhuetas, 46 modelos). Referências em `referencias/blueprints/INDICE.md` (faltam Grand Caravan, NXCub, Twin Otter, CT, ES-30).

## Pendências
- MP-3: `navegacao_vfr` + carga para a 1ª escala gera pernas SDCO→SNZG→SDCO→SNZG (encadeamento ruim; hoje bloqueia pela MP-2B).
- MP-1: rota do overlay antes do voo (`DebugOverlayViewModel`) ainda usa todos os aceitos; com todos fora, o briefing mostra "Nenhum contrato aceito" junto do aviso.
- Escalas: duas multi-escala dividem o rastreador; ponto restaurado vale para outra missão com o mesmo ICAO (MP-6). Limites em `docs/reviews/CES-2-revisao.md`.
- SBST (base militar) sem torre no banco (o cenário não tem objeto de torre).
- Barra de carga sem os 170 lb do piloto; METAR em cache sem aviso; combustível fixo 6,0 lbs/gal; `SimPauseDetector` no solo.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros em `.../logs/app-errors.log`; REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
