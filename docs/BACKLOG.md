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
| B-15 | P3 | 08/12 (H-4d) | Conferir: `AMBIENT IN CLOUD` vem 1 em ~90 % dos pacotes dos 3 voos gravados, inclusive no solo (C152: 239 de 250) com visibilidade de 7 km. O usuário confirmou que havia nuvens (08/12), então pode estar certo; num voo de céu limpo, conferir se vai a 0 no solo e no ar (senão todo pouso ganha o bônus de XP "Condições IMC") | `FlightMonitor` (`_approachEnvHistory`), `XpCalculator.cs:134` |
| B-21 | P3 | 13/12 (F-3a) | Teste intermitente (~1 em 12): a saúde da barra e o agregado das peças diferem em 0,01 (87,86 × 87,85) por arredondamento. Depende da semente (`aircraft.Id.GetHashCode()`, Guid sorteado no teste). Sem efeito visível no jogo; alinhar o arredondamento ou fixar o Guid no teste | `B16ProvisionedPartsAlignmentTests.cs` (`AssertAlignedAndStable`), `PartMigrationService.AlignComponentsToParts` |
| B-22 | P2 | 14/12 (30 voos) | Tempo mínimo da inspeção (`minSeconds`) conta a excedência inteira, não a faixa: o tempo acumulado na faixa `caution` já satisfaz os 5 s da `severe`, e a inspeção impeditiva sai no 1º instante. Provado com 1,5 s acima de 1,08× a linha vermelha (RPM × 0,9955) | `PartWearEngine.ApplyTick` (`_exceedanceDurations[trackingKey]` × `insp.MinSeconds`) |
| B-23 | P2 | 14/12 (30 voos) | Peça a 0 % continua em serviço: pneus principais a 0 % fizeram os voos 16 a 20 inteiros sem pane nem interdição (nota 99–100 %); a pane só veio no 21º. Só `IsBroken` bloqueia. O risco de pane é por hora de uso, e o pneu só conta os poucos minutos no solo. Decidir: quebrar a 0 % ou risco por pouso | `PartAirworthiness.GroundingParts`, `PartFailureEngine.Evaluate` |
| B-24 | P2 | 14/12 (voo real + 30 voos) | Frenagem normal vira "alta energia": toque a 53 kt e freio a 46 kt deram 114 % da referência (88 % só com freio aplicado); inspeção em 17 de 30 voos e desgaste de 2,0× nos freios, 2,6× nos rolamentos e 1,4× nos pneus. A soma inclui a desaceleração sem freio (até 2 s) e o arrasto, e 100 % equivale a uma parada comum a partir de 1,3 Vs0 | `PartEventDeriver.CheckBrakeEnergy`, `wear_rules.json` (`brake_high_energy_antiskid`) |
| B-25 | P3 | 14/12 (30 voos) | Horímetro, logbook e TBO usam minutos inteiros; as peças usam o tempo exato: 10,50 h × 10,75 h após 30 voos iguais de 21,5 min | `FlightService` (`durationMinutes`, `FlightTimeMinutes` int) |
| B-26 | P3 | 14/12 (30 voos) | Calibração: no C152 do MSFS, potência plena na subida dá ~2610 RPM, acima dos 2550 do POH; a faixa `caution` abriu em todos os 30 voos (válvulas a ~2× o desgaste natural). Conferir se a tolerância deve partir do `rpmNativeOnset` (2600) | `cessna-c152.json`, `wear_rules.json` (`piston_rpm_overspeed`) |

## Feito — conferir no voo
| ID | Correção | Como conferir |
|---|---|---|
| B-20 | Importação do simulador não descarta mais o voo regular no tier (`SimAirportRecordBuilder`, 2026-12-13): os 3.690 aeroportos com voo regular perdiam 15 pontos e 841 caíam de tier (ex.: EGFF e LPMA de 1 para 2). A regra versão 4 recalcula tudo na abertura do app. Conferido numa cópia do banco | Abrir o app: LPMA (Madeira) volta a Tier 1 e SBJF vai a Tier 2; depois de uma sincronização com o MSFS continuam assim |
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
| F-3 | Panes por disjuntor/circuito, mapa elétrico, flap elétrico × mecânico. **F-3a pronta** (2026-12-13: `SimVarProbe circuits`); falta rodar no MSFS (C152, C172) e depois domínio (F-3b) e atuação (F-3c) | `plans/iluminacao-panes-disjuntor.md` |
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

