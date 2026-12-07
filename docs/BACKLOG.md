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
| B-5 | P2 | 06/12 (C172) e 07/12 (C152, SDAM) | Quique reaplica o dano de toque. Voo 2 (C152, leitura rápida): o quique de ~0,8 s no ar no pouso 2 (95 fpm em 565,6 s → 390 fpm/8° em 569,0 s) **não** gerou ciclo extra (4 pousos = +4 ciclos, status "POUSO BOUNCE"), mas o 2º toque disparou de novo `touchdown_crosswind_crab` (moderada: pneu principal −0,4 %, `gear.trunnions_side_stays` −0,25 %) e `touchdown_wingtip_strike` (ponta −1,5 %, ailerons −0,8 % + inspeção). Regra a decidir: toques até ~N s depois do primeiro contam como o mesmo pouso (pior valor, uma vez só). Voo 1: quique de 0,1–0,3 s com dois TOQUE (1793,4/1794,4 s) | blackbox `flight_20261207_063343_SDAM_SDAM_PR-NMS.csv`; REC `20261207-0633-Cessna_C152-input.jsonl.gz`; voo 1 `flight_20261206_092203_SDAM_SDAM_PR-DJJ.csv` |
| B-8 | P2 | 07/12 (C152, SDAM) | `touchdown_wingtip_strike` usa 7/10/13,5° para qualquer avião (falso positivo: 8° no C152 de asa alta, onde a ponta só tocaria por volta de 20° — estimativa geométrica, conferir no POH). Precisa de limite por classe/geometria, como o tailstrike do B-1 | `Data/wear_rules.json` › `touchdown_wingtip_strike`; mesmo blackbox do B-5 |
| B-6 | P3 | 06/12 | Resumo do blackbox mostra "Touchdown FPM: 220" (TGL 2), não o pouso final (103 fpm). Conferir se a nota do pouso usa o pior toque de propósito | mesmo blackbox |
| B-3 | P3 | 05/12 | METAR emprestado só procura nas estações já em cache (pode vir de longe) | `sistemas/missoes-quadro.md` |
| B-4 | P3 | — | Dados sem fonte: SBST sem torre, `SDNY` = Ushuaia no MSFS, `SBJF` sem `mro` | — |

## Feito — conferir no voo
| ID | Correção | Como conferir |
|---|---|---|
| B-1 | Tailstrike de monomotor leve a pistão: 14/16/18° (antes 9,5°) — `touchdown_tailstrike_light` (2026-12-06) | Flare normal do C172 (10–12°) não gera "Inspecionar cauda" |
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
| F-2 | AIRSIM-3: missões só com `IsInSimulator`, contrato com aeroporto sumido sem multa | `plans/importador-aeroportos-simconnect.md` §§ 4.4, 4.5, 7 |
| F-3 | Panes por disjuntor/circuito, mapa elétrico, flap elétrico × mecânico | `plans/iluminacao-panes-disjuntor.md` |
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
- Multipernas: prazo de entrega do contrato aceito (recomendação: não criar por ora).
- Tarefas a autorizar: referências visuais (`navegacao-instrucao.md`), espaço aéreo fora do Brasil, relevo por célula.

