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
| B-16 | P2 | 08/12 (H-4b, fuzz) | Avião comprado usado (e o migrado): `PartMigrationService` cria cada peça com a saúde do grupo ±3 % e não ajusta a barra do componente, então o agregado das peças (0,7 × mín + 0,3 × média) fica ~2 pp abaixo da barra. No início do 1º voo, `PartComponentBridge.ReconcilePartsFromComponents` acha que houve reparo no Hangar e sobe todas as peças até a barra: reparo grátis de até 3 pp e perda da variação entre peças (PS-CIB, King Air: 89 peças subiram, ex. `avionics.adc` 90,5 → 92). Correção sugerida: depois de provisionar, `SyncComponentsFromParts` + `LegacyConditionBridge.WriteToLegacy` (a peça vira a fonte da verdade). Achado pela invariante `pecas_saude` em 12 de 100 voos do 1º lote (todos com o PS-CIB) | `Infrastructure/Services/PartMigrationService.cs` (linhas ~91 e ~231), `FlightMonitor` (~l. 383) |
| B-17 | P3 | 08/12 05h42 (C152 PR-NMS) | Hangar: a linha da pane nativa ligada a peça quebrada mostra o preço da própria pane (`ENGINE_FAILURE` R$ 8.000 × 0,8 = **$6.400**), mas o conserto é a troca da peça da causa (válvulas, **$1.160**): o total "Reparar panes e inspecionar · $1.360" e a cobrança (clicando na linha ou no total) já usam a peça (`DefectPartLink.Quote`), só o rótulo da linha engana. Correção: `DefectRowViewModel` mostrar o custo da cotação (troca da peça) ou "incluída na troca de <peça>" | `UI/ViewModels/DefectRowViewModel.cs`, `PilotAircraftWrapper.cs` (~l. 452) |
| B-13 | P2 | 08/12 (H-4a) | `FlightService.ProcessFlightFinishAsync` não é idempotente: uma 2ª chamada com os mesmos argumentos paga o contrato de novo (o pagamento sai mesmo com `dbMission` nulo), grava outro voo e soma horas ao avião e ao piloto (voo de 06/12 09h14: +R$ 1.124,44, +0,62 h). Só acontece se a finalização disparar 2×; achado pelo `--chaos refinish`. Teste `Replay_ChaosRefinish_DoesNotPayTwice` em Skip até a correção | `FlightService` (linhas ~280 e ~349) |
| B-14 | P2 | 08/12 (H-4d) | `SimTelemetry.IsPrecipitating => AmbientPrecipState > 0.5`, mas `AMBIENT PRECIP STATE` é máscara (SDK: 2 = nenhuma, 4 = chuva, 8 = neve) e vem 2 com tempo bom: o app acha que chove em todo voo, e o gelo no carburador ignora a umidade real. Corrigir para `((int)AmbientPrecipState & 12) != 0` | `Domain/Entities/SimTelemetry.cs:131`, `ExternalEventEngine.cs:165` |
| B-15 | P3 | 08/12 (H-4d) | Conferir: `AMBIENT IN CLOUD` vem 1 em ~90 % dos pacotes dos 3 voos gravados, inclusive no solo (C152: 239 de 250) com visibilidade de 7 km. O usuário confirmou que havia nuvens (08/12), então pode estar certo; num voo de céu limpo, conferir se vai a 0 no solo e no ar (senão todo pouso ganha o bônus de XP "Condições IMC") | `FlightMonitor` (`_approachEnvHistory`), `XpCalculator.cs:134` |
| B-12 | P3 | 08/12 | Auditoria do piloto de teste espera voo entregue mesmo quando o voo gravado terminou em acidente real: o replay de 06/12 23h16 (estol/parafuso após o TGL, igual ao blackbox do app ao vivo) dá 3 FALHA (`fim`, `resultado`, `xp`; o `horas_aviao` virou `horimetro_logbook` na H-4a e passa). Ler o desfecho do blackbox original (ou opção `--expect crash`) e, em perda total, conferir as invariantes do acidente (aeronave perdida, sem `FlightOutcome`, sem receita) Novo caso: voo de 08/12 05h42, perna 4 (`--start 3290`): pane do motor e pouso forçado fora de pista (blackbox `POUSO_FORCADO`); o replay reproduz o app ao vivo e só falha `resultado`. | `FlightCareer.TestPilot` (auditoria) |
| B-9 | P3 | 07/12 | Ponta de asa de turboélice/jato usa o limite genérico de 7°: asa alta (C208, ATR, DHC-6, A400M, ES30, com `highWing`) e asa baixa de turboélice leve (TBM, PC-12, King Air) devem tocar bem depois. Calibrar por geometria como o B-8 | `Data/wear_rules.json` › `touchdown_wingtip_strike` |
| B-11 | P3 | 07/12 (H-3) | Toque pelo caminho de 1 s (sem leitura rápida) passa `bank = null`: inclinação no toque não gera ponta de asa nem pesa no rating. Só afeta voo sem pacotes `fast` | `FlightMonitor` (`SlowTouchdownEstimator`), `PartFlightSession.ProcessTouchdown` |
| B-6 | P3 | 06/12 | Resumo do blackbox mostra "Touchdown FPM: 220" (TGL 2), não o pouso final (103 fpm). Conferir se a nota do pouso usa o pior toque de propósito | mesmo blackbox |
| B-3 | P3 | 05/12 | METAR emprestado só procura nas estações já em cache (pode vir de longe) | `sistemas/missoes-quadro.md` |
| B-4 | P3 | — | Dados sem fonte: SBST sem torre, `SDNY` = Ushuaia no MSFS, `SBJF` sem `mro` | — |

## Feito — conferir no voo
| ID | Correção | Como conferir |
|---|---|---|
| B-19 | Regra única de combustível (decisão do usuário 08/12, substitui a cobrança do B-18; `FuelRiseDetector` + `FlightMonitor.RegisterUnpaidFuel`/`HangarFuelGallons`, 2026-12-09): combustível posto com o monitoramento ligado fica fora do Hangar; antes de ativar cancela; no solo com voo ativo invalida e cancela; em voo invalida e segue. Replay do C152 de 07/12 com `stopgo=5;groundfuel=8`: cancelado na escala, Hangar 6,6 gal (14,6 − 8,0 não pagos), saldo igual, invariantes OK | Pelo menu do MSFS: (1) antes de soltar o freio → "COMBUSTÍVEL ALTERADO" e monitoramento cancelado; (2) numa escala de motor ligado → "COMBUSTÍVEL NÃO PAGO" + "VOO INVALIDADO" e cancelamento; (3) em voo → mesmos avisos e o voo segue até o pouso; no fim o Hangar mostra a bordo − não pago |
| B-10 | Salto de posição sem slew invalida o voo (`PositionJumpDetector`, `FlightMonitor`, 2026-12-08): detecta deslocamento impossível pela velocidade (piso 30 kt, margem 2×, tolerância 1.000 m, respeitando `SIMULATION RATE`, ignorando tela de carregamento e `slewActive`); `Replay_ChaosTeleport_Invalidates` ativo e verde | Teleporte pelo mapa do MSFS no ar invalida o voo; voo normal com aceleração de tempo 4x não invalida |
| B-8 | Ponta de asa por geometria: nova feature `highWing` (14 aviões); pistão asa alta 18/21/24°, pistão asa baixa 11/13/16°, turbina mantém 7/10/13,5° (`touchdown_wingtip_strike_highwing` / `_light`, 2026-12-07). Estimativa geométrica (POH não dá a altura da ponta). Replay do voo 2: 8,2° sem inspeção de ponta | Pouso do C152/C172 com 8–10° de inclinação não gera "Inspeção da ponta da asa" |
| B-5 | Quique não reaplica dano de toque: cada métrica (fpm, arfagem, inclinação, deriva) só é aplicada de novo no quique se piorar; toque > 10 s simulados depois do anterior é sequência nova (`PartFlightTracker`, decisão do usuário 07/12). Voo 2: o 2º contato foi o pior (390 fpm/8,2°), então ainda aplica uma vez (ponta de asa = falso positivo do B-8) | Quique mais leve que o 1º toque não gera inspeção nem dano extra; quique pior gera |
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

