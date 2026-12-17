# Backlog único (bugs, conferências e funcionalidades)

> **Fonte única do que falta fazer.** Criado em 2026-12-06 para os bugs de voo não se perderem entre o HANDOFF, `achados-voo-sdco.md` e `TESTES-PENDENTES.md`.
> Detalhe técnico fica no plano/achado citado na coluna "Onde"; aqui só uma linha por item.

## Como usar
1. **Achou um bug num voo?** O agente que analisa o log acrescenta uma linha em "Aberto" com ID novo (`B-<nº>`), data do voo e onde está o detalhe.
2. **Prioridade:** `P1` quebra pagamento, XP, salvamento ou trava o app; `P2` regra errada (dano, inspeção, falso positivo); `P3` texto, visual, calibração fina.
3. **Corrigiu?** Move para "Feito — conferir no voo" com o commit/ID do CHANGELOG. **Conferiu no voo?** Apaga a linha (o histórico fica no git e no CHANGELOG).
4. **Próxima tarefa = o primeiro `P1` aberto**; sem `P1`, o primeiro `P2`. Funcionalidades novas só quando não houver `P1`.
5. O HANDOFF não repete esta lista: aponta para cá.

## Aberto (bugs)
| ID | P | Origem | Bug | Onde |
|---|---|---|---|---|

## Feito — conferir no voo
| ID | Correção | Como conferir |
|---|---|---|
| B-36 / B-37 / B-40 | Mercado grava o último tick no banco e recupera até 72 h com o app fechado; reposição entre 95 e 110 anúncios; ano de fabricação dentro da faixa de produção do modelo, **estimada, sem fonte conferida** (2026-12-16) | Só o app: fechar por algumas horas e abrir o Mercado: anúncios novos e vendidos; avião do piloto vendido nesse tempo credita o saldo já na abertura; nenhum 737 Max antigo |
| B-32 | Pane atua no motor da peça quebrada (motores 1 a 4): falha, fogo, óleo, alternador e magneto; detecção nativa também lê os motores 2 a 4 (2026-12-16) | Bimotor (Baron, DA62, King Air): pane no motor 2 derruba só o 2; fogo no 2 apaga cortando o combustível do 2; reparo no Hangar libera o motor 2 |
| B-33 | C152: óleo frio do simulador não conta como partida a frio (`oilTempUnreliable`). A temperatura continua errada no sim e `oil_temperature_high` não dispara nele (2026-12-16) | C152 com menos de ~18 °C: potência alta sem desgaste por "óleo frio"; no C172 continua valendo |
| B-34 | Duração na tela de logs em tempo simulado; o blackbox ganha "# Tempo Real" (2026-12-16) | Voo com 4x ou 16x: duração igual à do logbook |
| B-38 | "EXCELENTE (MANTEIGA)" só abaixo de 120 fpm; até 250 "EXCELENTE"; acima disso, com nota alta, "BOM (TOQUE FORTE)" (2026-12-16) | Pouso de ~300 fpm não diz mais manteiga |
| B-35 / B-39 | Valor por modelo e ano de fabricação na revenda, nos anúncios e no seguro; venda imediata paga 80 % (2026-12-16) | Só o app: no Mercado, usados antigos bem mais baratos; na aba de venda, C152 "Ano 1980", King Air "Ano 2012" e "DESCONTO (20%)"; no Hangar, "Valor segurado" do King Air ≈ US$ 4,38 milhões |
| B-31 | O modo da pane combina com a peça que quebrou: cada modo lista as peças dele (`parts` em `component_catalog.json`); peça sem modo próprio avisa com o nome e o efeito dela, sem efeito no simulador (2026-12-16) | Peça abaixo de 10 % que quebrar em voo: o alerta fala daquela peça (regulador de tensão → alternador; gravadores/ELT → só o aviso, sem perda elétrica) |
| B-30 | Dano por grupo fica no motor atingido (e nas peças compartilhadas): pane com `damageKind` segue o motor da peça quebrada; ave e FOD sorteiam o motor, ou usam o 1 quando há efeito no simulador; pane nativa de motor limita só o motor 1 (2026-12-16) | Bimotor (DA62, Baron): depois de uma fusão de bronzina ou ave no motor, só as peças de um motor caem no Hangar; o alerta da ave diz "motor N" |
| B-29 | Ciclos das velas aquecedoras contados por motor; antes o contador era um só (2026-12-16) | DA62: depois de partir os dois motores, as velas dos motores 1 e 2 perdem o mesmo tanto no Hangar |
| B-27 | Avião com limite de classe: o estresse nativo do MSFS abre só `caution` (decisão do usuário, 2026-12-16); no RPM sobe a `warning` com taxa ≥ 0,002 e a `severe` com ≥ 0,003. O valor medido ainda pode abrir faixa pior | SR22 ou Bonanza em voo normal: sem `ENGINE_OVERSPEED_INSPECTION` nem `ENGINE_OVERHEAT_INSPECTION`. Gravar com o REC: a taxa `nw-overstress-rate-39` desses aviões nunca foi medida |
| B-28 | A pane quebra só a peça sorteada; as outras do grupo mantêm a saúde. Dano em outras peças só quando o modo declara `damageKind`: colapso do trem → célula, fusão de bronzina → motor, curto no chicote → elétrico (2026-12-16) | Pneu abaixo de 10 % que furar ou murchar: no Hangar, só ele aparece quebrado e os outros seguem com a saúde que tinham |
| B-22 | Tempo mínimo da inspeção conta só o tempo com o valor de fato acima do corte da própria faixa; `ENGINE_OVERSPEED_INSPECTION` passou de 5 s para 10 s simulados (2026-12-14) | C152 em descida a pleno: menos de 10 s simulados acima de ~2754 RPM não gera inspeção (em 4x, 10 s = 2,5 s reais) |
| B-23 | Pneus, freios e trem têm sorteio de pane a cada pouso abaixo de 20 %: 1 % em 20 %, 10 % em 10 %, ~32 % em 5 %, 100 % em 0 %. A peça em 0 % não quebra sozinha, só pelo sorteio (decisão do usuário, 2026-12-14) | Voar com pneu abaixo de 10 %: em poucos pousos vem "PNEU MURCHO" ou "ESTOURO DE PNEU" e a aeronave fica interditada |
| B-20 | Importação do simulador não descarta mais o voo regular no tier (`SimAirportRecordBuilder`, 2026-12-13): os 3.690 aeroportos com voo regular perdiam 15 pontos e 841 caíam de tier (ex.: EGFF e LPMA de 1 para 2). A regra versão 4 recalcula tudo na abertura do app; até 16/12 isso só rodava na criação do banco, corrigido com `EnsureReadyAsync`. Conferido numa cópia do banco do usuário (823 sobem de tier) | Abrir o app: LPMA (Madeira) volta a Tier 1 e SBJF vai a Tier 2; depois de uma sincronização com o MSFS continuam assim |
| B-4 | `SDNY`, `SNJO` e `SSAQ` deixam de se chamar "Aeroclube de Ushuaia" (erro de tradução do MSFS; `AirportNameCorrections`); `SBJF` ganhou `mro` (fonte: ANAC). SBST fica sem torre, de propósito: o MSFS traz 118.650 como rádio (UNICOM), não torre (2026-12-13) | No mapa/briefing: "Aeroclube de Nova Iguaçu", "Aeroclube da Paraíba", "Aeroclube de Passo Fundo" |
| B-3 | METAR emprestado vem da estação mais próxima de verdade (`NearestStationSearch` + `MetarService`, 2026-12-13): busca por área na NOAA a 60 NM e depois 200 NM; além disso não empresta. Conferido ao vivo na API (SDCO → SBKP 34 NM) | No briefing e no quadro, destino sem estação mostra "Via XXXX (N NM)" com N ≤ 200; sem estação perto, "METAR indisponível" em vez de "Buscando..." para sempre |
| B-6 | Resumo do blackbox mostra o pouso final; `# Pior Toque` só quando outro toque foi pior (2026-12-12). A nota segue o pior toque, de propósito. Conferir num voo com toque e arremetida: o resumo e a tela de logs (dica do cartão TOUCHDOWN) | CHANGELOG 2026-12-12 |
| B-9 | Ponta de asa de turboélice por geometria (`wear_rules.json`, 2026-12-09): `touchdown_wingtip_strike_turboprop` (asa baixa: TBM, PC-12, King Air, 11/13/16°) e `_highwing_turboprop` (C208, DHC-6, C408, ATR, ES30, A400M, 14/17/20°); o limite genérico de 7° fica só para jato. Alturas de ponta estimadas | Num turboélice, toque com ~8–10° de inclinação não gera `WINGTIP_STRIKE_INSPECTION`; num jato, sim |
| B-11 | Toque de 1 s (sem leitura rápida) leva a atitude às peças (`SlowTouchdownEstimator.ContactBankDeg`/`ContactNoseUpDeg`, 2026-12-09): pior valor entre o último quadro no ar e o 1º no solo, como o detector rápido; vale para ponta de asa, tail strike e quebra no pouso. Replay do voo 1 de 06/12: 3 toques com 1,6° a 4,8° de inclinação, carreira igual, 26 OK | Num voo com a leitura rápida parada (linha `TOQUE_1HZ` no blackbox), a linha mostra "inclinação X°, nariz Y°" com valores plausíveis |
| B-17 | Linha da pane no Hangar mostra o custo do clique (`PilotAircraftWrapper.DefectRowRepairCost`, 2026-12-09): pane nativa ligada a peça quebrada mostra a troca da peça (ex.: válvulas $1.160), não o preço da pane ($6.400); sem peça, o preço da pane/inspeção como antes | Com uma pane nativa ligada a peça quebrada (ex.: `ENGINE_FAILURE` com válvulas), o botão da linha mostra o mesmo valor do diálogo de cobrança ao clicar |
| B-16 | Peças de usado/migrado não sobem de graça no 1º voo (`PartMigrationService.AlignComponentsToParts`, 2026-12-09): depois de provisionar, cria as barras que faltam e alinha barras e colunas antigas ao agregado das peças; a reconciliação do início do voo não muda nada (4 testes em `B16ProvisionedPartsAlignmentTests`). Aviões já migrados antes não são refeitos | Comprar um usado no mercado e voar: no início do voo nenhuma peça sobe (Hangar › peças com a mesma saúde antes e depois de ativar o monitoramento) |
| B-19 | Regra única de combustível (decisão do usuário 08/12, substitui a cobrança do B-18; `FuelRiseDetector` + `FlightMonitor.RegisterUnpaidFuel`/`HangarFuelGallons`, 2026-12-09): combustível posto com o monitoramento ligado fica fora do Hangar; antes de ativar cancela; no solo com voo ativo invalida e cancela; em voo invalida e segue. Replay do C152 de 07/12 com `stopgo=5;groundfuel=8`: cancelado na escala, Hangar 6,6 gal (14,6 − 8,0 não pagos), saldo igual, invariantes OK | Pelo menu do MSFS: (1) antes de soltar o freio → "COMBUSTÍVEL ALTERADO" e monitoramento cancelado; (2) numa escala de motor ligado → "COMBUSTÍVEL NÃO PAGO" + "VOO INVALIDADO" e cancelamento; (3) em voo → mesmos avisos e o voo segue até o pouso; no fim o Hangar mostra a bordo − não pago |
| B-10 | Salto de posição sem slew invalida o voo (`PositionJumpDetector`, `FlightMonitor`, 2026-12-08): detecta deslocamento impossível pela velocidade (piso 30 kt, margem 2×, tolerância 1.000 m, respeitando `SIMULATION RATE`, ignorando tela de carregamento e `slewActive`); `Replay_ChaosTeleport_Invalidates` ativo e verde | Teleporte pelo mapa do MSFS no ar invalida o voo; voo normal com aceleração de tempo 4x não invalida |
| B-8 | Ponta de asa por geometria: nova feature `highWing` (14 aviões); pistão asa alta 18/21/24°, pistão asa baixa 11/13/16°, turbina mantém 7/10/13,5° (`touchdown_wingtip_strike_highwing` / `_light`, 2026-12-07). Estimativa geométrica (POH não dá a altura da ponta). Replay do voo 2: 8,2° sem inspeção de ponta | Pouso do C152/C172 com 8–10° de inclinação não gera "Inspeção da ponta da asa" |
| B-5 | Quique não reaplica dano de toque: cada métrica (fpm, arfagem, inclinação, deriva) só é aplicada de novo no quique se piorar; toque > 10 s simulados depois do anterior é sequência nova (`PartFlightTracker`, decisão do usuário 07/12). Voo 2: o 2º contato foi o pior (390 fpm/8,2°), então ainda aplica uma vez (ponta de asa = falso positivo do B-8) | Quique mais leve que o 1º toque não gera inspeção nem dano extra; quique pior gera |
| B-1 | Tailstrike de monomotor leve a pistão: 14/16/18° (antes 9,5°) — `touchdown_tailstrike_light` (2026-12-06) | Flare normal do C172 (10–12°) não gera "Inspecionar cauda" |
| F-2 | Missões só com aeroportos do simulador; contrato com aeroporto sumido é devolvido sem multa (`feat(missoes): só aeroportos que existem no simulador (F-2)`, 2026-12-13) | Na tela: parado num aeroporto fora do simulador (ex.: KPBI), quadro vazio com o texto do translado; contrato aceito com aeroporto sumido mostra o alerta com "Devolver contrato" |
| B-7 | Toque pela telemetria de 1 s sem leitura rápida usa `VERTICAL SPEED` do 1º quadro no solo (`SlowTouchdownEstimator`) e exige saída do solo para quique (`fix(voo): toque pela razão vertical sem leitura rápida (B-7)`, 2026-12-06) | Confirmar em voo sem leitura rápida (replay do voo 1: 3 pousos 128/256/160 FPM, 0 bounce, 0 pouso duro) |
| B-2 | Pneus no pouso suave: `ground_tire_skid` só conta com freio aplicado (spin-up do toque não é derrapagem). O resto (~0,93 %/pouso no principal, 1,17 % no nariz) é a vida calibrada de 75/60 ciclos (real ÷ 4, 19/11); replay do voo 1: principal −3,75 → −3,45 % em 3 pousos (2026-12-06) | Pouso suave com freio leve não gera evento de derrapagem; frenagem forte com roda travada ainda gera |
| — | TGL: quique na decolagem → 0; pouso que quica e rola → 1 | `agents/TESTES-PENDENTES.md` |
| — | Multipernas, INSTR-DIST, VISUAL-REF, escalas | `plans/roteiro-msfs-multipernas.md` § 1–8 |
| — | Diálogos (Enter = Sim, Esc = Não); inspeções (pouso duro → "Inspecionar"; anual libera NO-GO) | — |
| — | Mercado/mapa/briefing: filtros JATO/TURBOÉLICE, "Destino final", METAR, ícone, linha magenta, tracejada não presa | — |
| — | Hangar: Trem/Motor, "Reparar tudo", bimotor, A320, 747; batida gera dano frontal; faixa amarela | `plans/perda-desempenho-amarelo.md` § 3 |
| — | `SimPauseDetector` (marcha lenta no solo não é pausa); altitude 1.500–3.500 ft AGL na área sintética | — |
| — | Itens antigos de 22/11 e 26/11 | `agents/TESTES-PENDENTES.md` |

## Funcionalidades (em ordem sugerida)
| ID | Item | Onde |
|---|---|---|
| F-1 | **Piloto de teste sem interface**: H-1 e H-2 prontos (2026-12-06: `FlightCareer.TestPilot replay`, voo 1 pago e auditado). Faltam H-3 (mutações e caos com semente) e H-4 (gerador sintético e lote `fuzz`). A TP-0 fica só para ver o voo na tela | `plans/piloto-teste-automatico.md` § 10 |
| F-3 | Panes por disjuntor/circuito, mapa elétrico, flap elétrico × mecânico. **F-3a pronta** (2026-12-13: `SimVarProbe circuits`); **F-3b pronta** (2026-12-16: disjuntor só em lógica pura, sem efeito no jogo; valores estimados); **C152 e C172 G1000 mapeados no MSFS** (2026-12-17, § 3 do plano); falta a atuação com o `electricalMap` nos perfis (F-3c) | `plans/iluminacao-panes-disjuntor.md` |
| F-4 | Perda de desempenho na faixa amarela (depende do teste § 3) | `plans/perda-desempenho-amarelo.md` § 2 |
| F-5 | Peças: perda econômica F4.2b/F4.3; MEL, calendário 24 meses, cascatas, TBO, top overhaul | `plans/pecas-desgaste-falhas.md`, `pecas-sugestoes-usuario.md` |
| F-6 | Taxas/solo F2–F4 (GPU, degelo, pushback) | `plans/taxas-aeroporto-servicos-solo.md` § 5 |
| F-7 | XP: pesos da nota por tipo de missão e declividade | `plans/xp-proficiencia.md` §§ 5.2, 6.5 |
| F-8 | Missões: tipos futuros, horários e histórias RP | `plans/catalogo-missoes.md` §§ 10–11, `missoes-locais-rp.md` |
| F-9 | AircraftMatcher, payload/CG, variantes; SimVars passos 1, 1b, 2, 4, 6 | `plans/simconnect-wb-deteccao-aeronave.md`, `validacao-simvars.md` |
| F-10 | BLUEPRINT-MODELO (Opus) e career-stab do seguro | `plans/hangar-efb.md` §§ 4, 6 |

## Decisões abertas (usuário)
- `CargaMax` do `aircrafts.csv` já desconta os 170 lb do piloto?
- Inspeções: com a anual escalada, 1 de 5 bots agressivos quebra no dia 691 (`career-stab`); aceitar ou suavizar?
- **Adiado pelo usuário (16/12), verificar mais tarde.** Bônus "Condições IMC" (+50 XP): usa `AMBIENT VISIBILITY` < 4.828 m, que o SDK descreve como só a visibilidade das partículas do ar; em 08/12 ficou em 3,6–4,2 km nos toques, sem chuva nem nuvem. Conferir no MSFS com tempo bom.
- Multipernas: prazo de entrega do contrato aceito (recomendação: não criar por ora).
- Tarefas a autorizar: referências visuais (`navegacao-instrucao.md`), espaço aéreo fora do Brasil, relevo por célula.

