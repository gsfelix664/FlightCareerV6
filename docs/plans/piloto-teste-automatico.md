# Piloto de teste automático e slew de teste (F-1)

> Plano de 2026-12-06 (Claude). Objetivo: achar **bugs brutos** (pagamento, XP, nível, salvamento, diálogos, inspeções, crash, multipernas) sem voar de verdade. Bugs finos (calibração de desgaste, SimVars reais) continuam exigindo voo real no MSFS.

## 1. O que já existe
| Ferramenta | O que faz | Limite |
|---|---|---|
| **Debug SimConnect** (menu lateral › FERRAMENTAS & DEBUG) | Checkbox "Habilitar Injeção Manual" liga `ISimConnectService.DebugMode`; `SetDebugData` dispara `OnDataReceived` → **o `FlightMonitor` real** processa (contrato, blackbox, REC, pagamento). Botões START ENGINES, TAKE OFF, LAND, presets C152/C172/B350, teletransporte por ICAO, cheat de caixa. | Manual: cada fase é um clique e um salto (TAKE OFF = 500 ft instantâneo, LAND = 0 kt). Não há subida, cruzeiro, toque com razão de descida, nem tempo de voo coerente. |
| `Replay` (CLI) | Reproduz um CSV do REC no motor de desgaste; `fuzz` gera voos aleatórios. | Fora do app: não grava no banco, não paga, não dá XP. |
| `career` / `career-stab` (CLI) | Bots de carreira por dias simulados (economia). | Modelo estatístico, não passa pelo `FlightMonitor`. |

Conclusão: o caminho certo é **automatizar a injeção que já existe**, porque ela passa pelo mesmo código de um voo real.

## 2. Proposta: "Piloto de teste" na janela de Debug
1. **Gerador de voo (Domain, puro e testável):** `ScriptedFlightGenerator` recebe um `TestFlightScenario` e devolve a sequência de `SimTelemetry` por passo de tempo simulado. Fases: parado/frio → partida → táxi → decolagem → subida → cruzeiro em rota (orto até o destino do contrato, com as escalas e os waypoints da missão) → descida → aproximação → toque (com a razão de descida, pitch, banco e G do cenário) → rolagem → táxi → corte. Aleatoriedade por `IRandomSource` (semente gravada no log para repetir o voo).
2. **Cenários** (combináveis): normal; pouso duro (300/600/900 fpm); crash; TGL (n toques); overspeed/Vne; flap acima de Vfe; estol; frenagem forte; táxi rápido em curva; motor superaquecido; combustível acabando; pausa; slew no solo/no ar; abortar no meio; pousar em outro aeroporto (desvio). Opção **"Aleatório"** sorteia um cenário ponderado (maioria normal).
3. **Execução no app:** botão **"Voar contrato aceito"** usa a missão ativa (origem, destino, avião, carga) e roda o gerador num timer com `SimulationRate` = 16 (ou 64) → o app conta o tempo de jogo multiplicado, como no MSFS acelerado. Um voo de 1 h dura ~4 min a 16× ou ~1 min a 64×.
4. **Lote:** "Rodar N voos" = aceita uma missão do quadro (sorteada entre as compatíveis com o avião), voa, responde os diálogos de fim de voo com a opção padrão, repete. Ao fim, grava um resumo `logs/test-pilot/<data>.csv` (missão, cenário, semente, pagamento, XP, nível, inspeções, erros de `app-errors.log`) para a análise do Claude.
5. **Marcação:** cada voo leva `TEST` no contexto do REC e no blackbox (para nunca confundir com voo real na análise).

## 3. Slew de teste no MSFS real
- Hoje `SlewMonitor` invalida o voo se o slew for usado no ar ou após a decolagem (e no solo acima de 1.000 m).
- Proposta: chave **"Modo de teste"** (Debug/HUD) + botão **"SLEW"** no HUD que envia o evento de slew pelo `SimConnectService.SendEvent` (conferir o nome no SDK: Key Events › Slew, provavelmente `SLEW_TOGGLE`/`SLEW_ON`/`SLEW_OFF`).
- Com o modo de teste ligado: o slew **não invalida**, registra `SLEW (teste)` no blackbox/REC e o voo fica marcado `TEST`. Durante o slew o `FlightMonitor` já trata como pausa de movimento (`motionPaused`), então desgaste e tempo de voo param. Desligado, tudo como hoje.
- Uso típico: decolar, subir, ligar slew até perto do destino, desligar, aproximar e pousar de verdade. Combinado com 16× no MSFS, um voo longo fica em ~10 min.

## 3b. Base real: dois voos de referência do C152 (decisão do usuário, 2026-12-06)
- O usuário voa **dois voos reais de C152** (um normal, um abusivo) com o REC ligado. Eles são a **base** do piloto IA: o gerador não inventa valores, ele parte do que o C152 real produziu e **varia** a partir daí.
- Desde 2026-12-06 o REC grava também `<prefixo>-input.jsonl.gz` (`SimInputRecorder`): **cada pacote que o addon recebe** (`SimTelemetry` a ~30 Hz, combustível, peso, integridade, crash, recarga do avião e os marcadores do HUD). É exatamente o que o piloto IA precisa injetar; o CSV de 445 sensores (~1–2 Hz) e o blackbox completam a análise.
- **Como os dados reais viram o piloto IA:**
  1. **Reprodução fiel (TP-0):** ler o `-input.jsonl.gz` e reinjetar no app pelo modo Debug, no ritmo original ou acelerado. O addon deve dar o mesmo pagamento, XP e desgaste do voo real: vira teste de regressão do pipeline inteiro.
  2. **Perfil por fase:** cortar o voo real em fases (frio, partida, táxi, decolagem, subida, cruzeiro, descida, aproximação, toque, rolagem, corte) e tirar de cada uma as faixas e a dinâmica (velocidade, VS, pitch, banco, G, RPM, CHT, flaps, luzes, freios, combustível por minuto).
  3. **Mutação:** o gerador recombina as fases e sorteia valores **dentro e fora** das faixas reais: decolagem sem flap ou com flap 30, sem luzes, banco e G fora do normal, pouso macio, duro, com quique, fora da pista, de lado ou rápido, TGL, arremetida, pane, pausa, slew. O voo abusivo real ensina como cada abuso aparece nos dados; o normal dá o "centro" das faixas.
  4. Cada voo gerado grava a semente e o cenário: um bug achado pode ser repetido igual.
- **Dados antigos que sobraram** (os REC de 14/11 a 05/12 foram apagados em 06/12, sem cópia): 3 voos REC no repositório (`src/FlightCareer.Tests/Fixtures/Flights/`: C152 calibração, C152 SBMT→SNEJ com toques, C172 teste elétrico; 15/11) e 5 blackbox de 03 a 05/12 (C152/C172, `logs/flights/`, 1 linha a cada 2 s). Servem para os perfis por fase ao lado dos dois voos novos; não têm o `-input.jsonl.gz`, então não servem para a TP-0.
- **Carreira:** os voos de teste vão na **carreira principal** (decisão do usuário: o banco atual é de teste).

## 4. Tarefas (cada uma com spec para o Gemini; arquivos quentes com revisão linha a linha)
| ID | Escopo | Arquivos |
|---|---|---|
| TP-0 | Reprodução de um `-input.jsonl.gz` no app pelo modo Debug (ritmo 1× a 64×), botão na janela de Debug | `DebugViewModel`, Infrastructure (leitor) |
| TP-1 | `TestFlightScenario` + `ScriptedFlightGenerator` (Domain) + testes (perfil coerente: VS no toque, tempo, distância, fases) | Domain, Tests |
| TP-2 | Painel "Piloto de teste" na janela de Debug: cenário, aceleração, "Voar contrato aceito", parar | `DebugViewModel`, `DebugWindow.xaml` |
| TP-3 | Lote de N voos + resumo CSV + resposta automática dos diálogos no modo de teste | `MainViewModel`/`BriefingViewModel` (quentes) |
| TP-4 | Modo de teste + botão SLEW (evento no SDK) sem invalidar | `FlightMonitor`, `SimConnectService` (quentes), HUD |

Ordem: TP-0 (com os voos de referência) → TP-1 (perfis tirados deles) → TP-2 (já dá para clicar e voar um contrato) → TP-4 → TP-3.

## 5. Decisão (2026-12-06)
- Voos de teste na **carreira principal**: o banco atual é de teste (usuário).

## 6. Roteiro dos dois voos de referência (C152)
**Antes de cada voo:** feche o app e copie o banco **com o `-wal`** (o SQLite guarda as mudanças recentes nele; no voo 1 a cópia só do `.db` ficou parada em 05/12). O Claude compara antes × depois (caixa, XP, nível, desgaste, inspeções):
`$d = "$env:LOCALAPPDATA\FlightCareer\sensor-logs\antes-voo<N>"; New-Item -ItemType Directory -Force $d; Copy-Item src\FlightCareer.UI\bin\Debug\net10.0-windows\flightcareer.db* $d`
Depois, abra o app, aceite o contrato e **ligue o REC no HUD antes de ligar o avião** (frio e escuro); desligue só depois do corte e do resumo de pagamento. A cada abuso, digite o texto na caixa ao lado do REC e clique **Marcar** ("flap 30 a 120 kt", "pouso duro") para o Claude achar o trecho. Pode usar 16× no cruzeiro (o REC grava a `SIMULATION RATE`).

**Voo 1 — normal (circuito ou navegação curta com TGL):** partida com checklist, luzes (beacon, nav, táxi, pouso), táxi lento, decolagem com flap 10, subida normal, curvas de 15–25°, 1 TGL, pouso completo macio (< 200 fpm) na pista, táxi, corte. No addon: abastecer e abrir o Hangar para ver o desgaste.

**Voo 2 — abusivo (mesmo avião, contrato parecido):** sem luzes na partida, partida com acelerador aberto, táxi rápido com curva fechada, decolagem sem flap e outra com flap 30, curvas de 45–60° com G alto, estol, mergulho até Vne/overspeed, flap acima de Vfe, RPM acima do limite, pouso duro (> 600 fpm), quique, pouso de lado/rápido, frenagem forte, toque fora da pista (grama) se der, pausa e 16× no meio. Se quiser, termine com um crash (última coisa, depois de tudo gravado).

**Depois dos dois:** avise o Claude. Ele analisa (bugs vão para `docs/BACKLOG.md`) e tira dos dois voos os perfis das fases (TP-0/TP-1).

## 7. Voo de referência 1 (2026-12-06, C172 PR-DJJ, SDAM local, área de instrução N)
- Arquivos: `20261206-0914-C172SP_G1000_Passengers*` (REC em 5 partes por recarga do avião, `-input.jsonl.gz` 1,8 MB com 49 marcadores) e blackbox `flight_20261206_092203_SDAM_SDAM_PR-DJJ.csv`. Foi C172, não C152.
- Resultado: pago R$ 1.297,61 "BOM", 229 XP, 36,7 min, nota 87 %; sem inspeção nova (o tailstrike não voltou). Toques: TGL 1 com quique (137/126/33 fpm), TGL 2 220 fpm, final 103 fpm. Pneus 64,1 → 59,7 %. Bugs: B-2, B-5, B-6 do `BACKLOG.md`.
- **O que o addon recebe** (medido): `tel` (`SimTelemetry`), `fuel`, `weight` e `integrity` a **~1 Hz**. Faltaram no voo 1 (corrigido depois, REC-INPUT-2): `fast` (`SimFastFlightState`, a cada 2 frames: detector de toque e crash), `failure` (`SimFailureState`), `masked`/`observed` (comandos do piloto). O voo 2 já sai completo.

## 8. Notas para a spec da TP-0 (reprodução)
- O `FlightMonitor` mede o tempo pelo relógio do PC × `SimulationRate` (`SimTimeStep`). Reproduzir a k× = enviar os pacotes k× mais rápido **e** multiplicar `SimulationRate` por k; o toque usa `_fastClock` (relógio do PC) e a janela de quique na decolagem também, como no MSFS acelerado.
- `SimulationRate > 1,01` liga `_usedTimeAcceleration`: a reprodução acelerada não pode contar como abuso (marcar a reprodução e não setar a flag, ou aceitar e documentar).
- Hoje o modo Debug só injeta `SimTelemetry` (`SetDebugData`). Faltam injetar `CurrentFuelState`, `CurrentWeightState`/`HasWeightState`, `CurrentIntegrityState` e disparar `OnFastFlightReceived`, `OnFailureStateReceived`, `OnObservedEvent`/`OnMaskedEvent`, `OnCrashEvent`, `OnAircraftReloaded` — mexe em `SimConnectService` (arquivo quente): Gemini com spec passo a passo.
- No modo Debug, comandos para o sim (`SendEvent`, `SetFuelTanks`, falhas) devem só ser registrados, sem SimConnect.
- A missão aceita na reprodução precisa ter a mesma origem; a área/rota sorteada pode diferir do voo original (o pagamento pode mudar: o teste confere que o pipeline roda inteiro, sem erro, e grava voo, caixa, XP e desgaste).

## 9. TP-0 entregue (2026-12-06) e próximas etapas pedidas pelo usuário
**TP-0 pronto:** janela Debug › "Reproduzir voo gravado (REC)". Carrega um `-input.jsonl.gz`, escolhe o ponto de partida (início ou um marcador) e a velocidade (1–64×), Preparar (o avião fica parado nesse ponto, repetindo o estado a cada 1 s), aceitar a missão e Iniciar voo no app, Reproduzir; no fim, segura o último estado até Parar. Peças: `SimInputLogReader` (Infrastructure), `FlightReplayPlayer` (UI), `SimConnectService.InjectDebug*` (só no modo Debug), `DebugViewModel.Replay.cs`. Exige o MSFS fechado. **Não testado no app ainda.**

**Pedidos do usuário (2026-12-06), em ordem sugerida:**
| ID | Item |
|---|---|
| TP-5 | **Mutação da reprodução:** reproduzir um voo real com alterações (escala da VS no toque, sem flap, sem luzes, G ×k, velocidade no toque, corte do motor, banco). Arquivos de voos com bug ficam em `src/FlightCareer.Tests/Fixtures/Flights/` para repetir quantas vezes quiser. |
| TP-6 | **Caos (fuzzing):** combustível zera no cruzeiro; teletransporte (lat/lon salta 50 NM em 1 s) para testar a integridade; slew no ar; pausa longa; multipernas (pousa, 30 s com GS 0, muda o payload, decola para B); **corte abrupto da stream** no meio do voo (simula CTD do MSFS) e reabertura do app: o banco recupera a sessão sem corromper o saldo nem travar o avião. |
| TP-7 | **Auditoria automática (relatório de asserção):** ao fim de cada voo sintético, conferir invariantes e gravar o resultado: saldo final = saldo inicial + receitas − despesas lançadas; desgaste aumentou de forma proporcional às horas e aos toques; nenhuma missão presa em "em andamento" depois do pouso final; XP/nível coerentes; voo gravado em `Flights`. Saída em `logs/test-pilot/<data>.csv` e no blackbox. |
| TP-1–TP-3 | Gerador sintético a partir dos perfis por fase (§ 3b) e lote de N voos usam TP-5 a TP-7. |

## 10. Mudança de rumo (2026-12-06): piloto de teste **sem interface** (motor de voo em processo)
**Por que a reprodução pela interface (TP-0) não serve de base:** ela esbarra, uma a uma, nas travas feitas para o voo real (briefing confere combustível e carga do hangar/missão; início do voo confere o combustível pago; "combustível abastecido depois de iniciar o monitoramento" invalida o voo, porque a gravação traz o abastecimento que o piloto fez no sim). Exige cliques e tempo de relógio, e **não alimenta o desgaste das peças**: `PartFlightSession` calcula as regras a partir do `SensorFrame` (445 sensores do REC; as regras usam 73 deles), que o `-input.jsonl.gz` não tem. Decisão: a TP-0 fica só para **ver** um voo na tela; o caminho principal é o motor em processo abaixo. Viabilidade conferida: nenhuma peça do pipeline de voo (`FlightMonitor`, `ComponentFlightSession`, `PartFlightSession`, `PersistentFailureService`, `SensorFrameReader`, `FlightTelemetryLogger`) usa WPF ou Dispatcher.

**Arquitetura:**
1. **Relógio virtual.** `IClock` no Domain (`Now`, `UtcNow`, `Elapsed`), `SystemClock` por padrão e `VirtualClock` avançado pelo teste. Injetar em `FlightMonitor` (24 usos de `DateTime.Now`/`Stopwatch`, incluindo `_fastClock` do toque), `PersistentFailureService` (12), `PartFlightSession` (4) e `FlightTelemetryLogger` (9). Sem isso, alimentar o voo rápido dá tempo de voo ≈ 0. Com ele, 1 h de voo roda em segundos, igual a cada execução.
2. **Projeto `FlightCareer.TestPilot`** (console, `net10.0-windows`, referencia `FlightCareer.UI`), no estilo do `FlightCareer.Replay`. Monta o pipeline real sem janela: `SimConnectService` em modo Debug (sem SimConnect), `SensorFrameReader` (com um `InjectDebugFrame` para o `SensorFrame`), `FlightMonitor`, `FlightService` e `IDbContextFactory` sobre **uma cópia** do `flightcareer.db` em pasta temporária.
3. **Preparação direta no banco (sem briefing, sem travas de UI):** escolhe piloto e avião, põe o avião na origem, aceita a missão (do quadro gerado pelo `MissionGenerator` ou escolhida por tipo), acerta o combustível do hangar com o combustível inicial do cenário e chama `FlightMonitor.StartMonitoring`. O que as travas da UI conferem vira **asserção** do relatório, não bloqueio.
4. **Entradas:** (a) voo gravado: `-input.jsonl.gz` + CSV do REC, intercalados pelo horário UTC; (b) voo gravado com mutações (TP-5); (c) voo sintético (TP-1), que gera `tel`, `fast`, `fuel`, `weight`, `integrity` e o `SensorFrame` só com os 73 sensores das regras de desgaste.
5. **Execução:** entrega cada evento em ordem, avançando o relógio virtual até o horário dele; no fim, repete o último estado por 6 s virtuais (o "FINALIZANDO (5s)") e espera `OnFlightFinished`.
6. **Auditoria (TP-7), um relatório por voo:** saldo final = saldo inicial + lançamentos; linha em `Flights`; missão fechada (nenhuma presa como aceita depois do pouso final); saúde das peças só cai durante o voo; horas e ciclos sobem com o voo; XP e nível coerentes; blackbox gravado; nenhuma linha nova em `app-errors.log`. Saída: `test-pilot/<data-hora>/relatorio.csv` + `resumo.md` com as falhas no topo.
7. **Caos (TP-6):** corte da telemetria no meio do voo (descarta o `FlightMonitor`, cria outro a partir do banco e confere que nada ficou corrompido ou preso), combustível a zero, teletransporte de 50 NM, slew no ar, pausa longa, multipernas com troca de carga.

**Tarefas (specs para o Gemini; `FlightMonitor`/`PersistentFailureService` são quentes: spec passo a passo e revisão linha a linha):**
| ID | Escopo | Pronto quando |
|---|---|---|
| H-1 | `IClock` + injeção nos 4 serviços (padrão `SystemClock`, comportamento igual) | build e testes atuais passam; teste novo prova que o tempo de voo segue o relógio virtual |
| H-2 | `FlightCareer.TestPilot replay <input.jsonl.gz> --rec <csv> --db <cópia>` + preparação + auditoria | o voo 1 de 06/12 roda sem cliques, termina com voo gravado, pago e auditado; teste de integração com o voo curto de `Fixtures/Flights` |
| H-3 | Mutações e caos (`--mutate`, `--chaos`), semente gravada | cada cenário repetível pela semente; relatório lista invariantes quebradas |
| H-4 | Gerador sintético a partir dos perfis por fase (voo 1 e voo 2) e lote `fuzz --runs N` | N voos variados por comando, um relatório consolidado |

**H-1 e H-2 entregues (2026-12-06):** `IClock` no pipeline (`Domain/Utils/Clock.cs`); console `src/FlightCareer.TestPilot` (`replay <input.jsonl.gz> [--rec] [--db] [--pilot] [--aircraft] [--mission] [--start] [--seed] [--out] [--keep-db]`, comandos em `docs/agents/COMANDOS.md`) e testes em `src/FlightCareer.TestPilot.Tests`. Voo 1: 36,7 min virtuais em ~6 s, `[circuito_tgl]` pago R$ 664,66, 169 XP, auditoria 20 OK. Decisões de implementação:
- Início automático = 2 s depois do último abastecimento no solo antes da primeira decolagem (sem abastecimento: primeiro `tel` válido no solo); antes dele só o último estado de cada tipo é injetado.
- Contexto de sincronização de uma thread (`SingleThreadPump`): as continuações `async` do `FlightMonitor` rodam entre dois pacotes, como na thread da janela.
- Missão: a que a trajetória gravada cumpre (sobrevoo pelo `OverflyTracker`, toques pelo `TouchAndGoCounter`); sem nenhuma, o quadro da origem é regerado na cópia com semente (até 8 tentativas). Travas da UI (interdição, pane, peça quebrada, combustível) são destravadas na cópia e listadas em "Ajustes" do `resumo.md`.
- Saída em `<pasta do exe>/logs/test-pilot/<data-hora>/` (`relatorio.csv`, `resumo.md`, `execucao.log`); código 0 sem FALHA, 1 com FALHA, 2 erro de uso.
- Limites: a auditoria não compara os toques com o voo real; o voo 1 não tem a leitura rápida e cai no cálculo de 1 Hz (B-7 no `BACKLOG.md`).

**H-3 entregue (2026-12-07):** mutações (`--mutate`: `vs`, `g`, `bank`, `tdspeed`, `noflaps`, `nolights`, `engcut`) e caos (`--chaos`: `fuelzero`, `teleport`, `slewair`, `pause`, `ctd`) determinísticos via `IRandomSource(seed)` no `FlightCareer.TestPilot`. Decisões:
- A trajetória e o pouso final usados por `FlightPreparation` são extraídos antes de aplicar `teleport`/`mutate` para manter a mesma seleção de missão do voo base.
- No caos `ctd`, `FlightPipeline.DisposeAbruptly()` encerra sem chamar `StopMonitoring`, `CheckBlackbox` lê com `FileShare.ReadWrite`, e a recuperação reinjeta o estado inicial no solo antes de chamar `StartMonitoring` sobre o banco copiado.
- `FlightAuditor` classifica cada checagem em `Invariante` ou `Esperado` (nova coluna `classe` no `relatorio.csv`); em cenários com `--mutate`/`--chaos`, `Esperado` com falha vira `AVISO` (`"alterado pelo cenário"`) e `Invariante` segue `FALHA`.
- Achado do caos: `teleport` de 50 NM em 1 s não dispara `VOO INVALIDADO` (`SlewMonitor` só vigia flag de slew e congelamentos), levando a pouso fora de pista com `missao_fechada` ainda aceita; `Replay_ChaosTeleport_Invalidates` marcado com `Skip` documentado.
- Revisão (Claude, 2026-12-07): `missao_fechada` só é invariante em voo entregue (pouso fora de pista mantém contratos); janelas de toque ignoram a tela de carregamento (posição 0/90); reinício após `ctd` com só combustível divergente vira AVISO (o hangar já tem o consumo até o corte). Achados no BACKLOG: B-10 e B-11.
- **H-4a entregue (2026-12-08):** invariantes de carreira na auditoria (`saldo` com tolerância `< 0,005`, `horimetro_logbook` no lugar de `horas_aviao`, `pecas_limites`, `custo_manutencao`, `contrato_pago_uma_vez`, `contrato_falho`) + caos `refinish` (`RecordingFlightService` + `cenario_refinish`) repetindo `ProcessFlightFinishAsync` após o fim. Achado no replay curto e no voo real de 06/12 09h14: a 2ª finalização paga o contrato e grava voo/horas novamente no banco (em 09h14: `+1 pagamento, +1 voo, Δsaldo=+1.124,44, Δhorímetro=+0,616667 h, Δpiloto=+0,616667 h`); `Replay_ChaosRefinish_DoesNotPayTwice` marcado com `Skip` documentado e coberto por `Replay_ChaosRefinish_ReportsFinding`. **Corrigido no B-13 (2026-12-09):** `FlightService` guarda a chave (piloto, aeronave, início) dos voos finalizados e ignora a 2ª chamada; o teste saiu do Skip e o `ReportsFinding` foi apagado.
- Próximo: H-4 (gerador sintético e `fuzz --runs N`) usa estas mutações e caos.

**H-4c entregue (2026-12-08):** mutações de solo no `--mutate` (`taxispeed[=k]` 0 < k ≤ 5 / sorteado [0,5; 3,0] com teto 38 kt nos trechos `Taxi`; `steer[=k]` 0 < k ≤ 3 / sorteado [0,5; 2,0] com teto ±100 % em `gear-steer-angle-pct`; `brakes[=f]` 0 ≤ f ≤ 1 / sorteado [0; 1] nos `Rollouts` + 0–3 pulsos de 2–5 s em táxi > 5 kt; `skid[=s]` 0 < s ≤ 30 / sorteado [1; 8] s no último `Rollout` com GS > 12 kt e freio ≥ 0,5 × 32767) via `GroundSegments`, `MutationSpec` e `TimelineMutator`. Medição no C152 real (`20261207-0633`, `--seed 1`): todos os 3 replays fecharam com `20 OK | 0 AVISO | 0 FALHA`; `taxispeed=2.5;steer=1.8` acionou `taxi_high_speed_turn` (2× `NOSEWHEEL_STEERING_INSPECTION`, `gear.nosewheel_steering` 99,53→96,98 %, `tires.nose` 81,33→77,03 %) e `HIGH_ENERGY_BRAKING_INSPECTION`; `brakes=1;skid=6` acionou `HIGH_ENERGY_BRAKING_INSPECTION` (`brakes.pads_discs` 89,88→88,83 %) e `ground_tire_skid` na faixa de 3 s (`tires.main` 75,12→73,57 %, `tires.nose` 81,33→80,83 %).

**H-4d entregue (2026-12-08):** mutações de ambiente no `--mutate` (`lights[=PTBSN|0]`, `toflaps[=n]`, `ldgflaps[=n]`, `carbheat[=on|off|random|need]`, `carbice[=t]`, `weather[=claro|vento|chuva|neve|gelo|nevoeiro]`) via `WeatherPresets`, `FlightPhases`, `MutationSpec` e `TimelineMutator`, todas ignorando pacotes da tela de carregamento (posição inválida) e determinísticas pela semente. Medição no C152 real (`20261207-0633`, `--seed 1`): todos os 7 replays fecharam com `24 OK | 0 AVISO | 0 FALHA`; `carbice=-5;carbheat=off` disparou 4 alertas `GELO NO CARBURADOR` (sem apagar o motor porque cada descida em baixa potência durou 23–76 s < `StopSeconds = 90 s`); `carbice=-5;carbheat=need` evitou todos os alertas; `weather=claro` removeu o `+50 Condições IMC` (127→77 XP) que vinha do `AMBIENT IN CLOUD = 1` gravado; `weather=chuva` manteve `+50 Condições IMC` (127 XP); `toflaps=3` não disparou `flap_overspeed_vfe` porque a IAS até o recolhimento (`09:36:11Z`) atingiu no máximo 63,78 kt (< `vfe:3 = 85 kt`); `lights=0` aplicou penalidade `-0,10` em qualidade (127→116 XP).

**Decisões do usuário para o H-4 (2026-12-08):**
- Lote `fuzz`: começar com **100** voos (não 1.000); padrão `--runs 100`.
- Variar o solo: velocidade de táxi, força de freio e curvas mais ou menos fechadas, para testar pneus (H-4c).
- Variar luzes (táxi, pouso, beacon, strobe, nav), flap na decolagem (0 a 3), carb heat (aleatório ou por necessidade) e clima (nuvem, vento forte, chuva, pista molhada, neve, gelo, nevoeiro) (H-4d). Primer: nenhuma regra o lê, então fica sem mutação.
- Nos voos gravados de 06/12 e 07/12 **havia nuvens** (confirmado pelo usuário): `AMBIENT IN CLOUD` = 1 é dado real (B-15 virou conferência num voo de céu limpo).
- Variar pousos fora dos aeródromos do plano, escalas não previstas e abastecimento no caminho (H-4e: `divert`, `offfield`, `stopgo`, `groundfuel` e a invariante `combustivel_pago`).

**Sequência do H-4:** H-4a e H-4c entregues; H-4b (lote `fuzz`) e H-4d (luzes, flap, carb heat, clima) em paralelo; depois H-4e (rotas e abastecimento; mexe em `Engine/`, `Audit/` e `Fuzz/`). Pendente de spec: **H-4f**, uma cadeia de duas pernas num mesmo caso do `fuzz`: perna 1 desvia para X, abastecimento pago pelo caminhão do sim fora do monitoramento (`ProcessFuelTruckDelivery`), perna 2 de X ao destino do contrato. Checagens da cadeia: pago uma vez só no fim, horas somadas e despesa de combustível igual a galões × preço.

**Semente com pane (2026-12-08):** voo de 08/12 05h42 (C152, Triângulo VFR) tem 4 pernas que o `replay` roda com `--start` auto, 1240, 2440 e 3290; a perna 4 traz pane nativa do motor e pouso forçado fora de pista. O `fuzz` ainda só usa o início de cada gravação. Pendente de spec: **H-4g**, sementes por perna (`--flights <arquivo>@<início>`), com o desfecho esperado lido do blackbox original (fecha o B-12). A H-4g também deve recortar a linha do tempo no fim da perna (corte do motor depois do pouso): hoje `divert`, `offfield` e `groundfuel` (fim) se ancoram no último pouso da gravação inteira e ficam sem efeito numa gravação de várias pernas; recortada, a perna 1 do voo de 08/12 aceitou `divert` e `offfield` sem falso salto de posição (revisão da H-4e).

**H-4b entregue (2026-12-08):** lote `fuzz --runs N` e `--repro <caso.json>` no `FlightCareer.TestPilot`, mais `--state` (`wornparts[=n]`, `fullparts`, `balance[=v]`, `inspdue`, `tbo`) e `--mission-pick melhor|aleatoria` no `replay`. Medição inicial (`fuzz --runs 100 --seed 1`, 3 sementes fechadas de 06–07/12, 157,72 s totais / 1,47 s médio, `WorkingSet64` 799,8 MB): 0 exceções, 34 casos com ao menos uma invariante quebrada (`pecas_saude` 16×, `cenario_refinish` 8×, `missao_fechada` 6×, `xp` 5×, `cenario_pause` 4×, `cenario_ctd_reinicio` 1×). Decisões:
- Pesos e exclusões centralizados em `FuzzProfile` (`ExplicitAircraftProbability` 50 %, `RandomMissionProbability` 30 %, mutações 0–4 com pesos 20/30/25/15/10 % e reforço de solo em 1/3 dos casos mutados, caos 0–2 com pesos 50/35/15 % excluindo `ctd`+`refinish`, estado 0–2 com pesos 50/35/15 % excluindo `wornparts`+`fullparts`).
- Banco mestre em memória compartilhada (`Mode=Memory;Cache=Shared;Pooling=False`) com conexão guardiã aberta e clones descartáveis por iteração (`MemoryDatabaseMaster`/`MemoryDatabaseLease`), mantendo `--db-mode file` como alternativa.
- Execução sequencial porque `FlightTelemetryLogger` nomeia o blackbox pelo relógio virtual (`flight_{timestamp}_{orig}_{dest}_{aviao}.csv`), colidindo se paralelo.
- Na varredura automática da pasta de sementes, arquivos bloqueados por gravação ativa (`IOException`) são ignorados com aviso (na medição, `20261208-0542-Cessna_C152` estava aberto pelo app).

**H-4e entregue (2026-12-08):** mutações de rota e abastecimento em solo (`divert[=nm]`, `offfield`, `stopgo[=min][@n]`, `groundfuel[=gal]`) via `MutationContext`, `RouteMutations`, `MutationSpec`, `TimelineMutator`, `ReplayRunner` (carga sob demanda de aeroportos ±1,5°) e `FlightAuditor` (`combustivel_pago`, `cenario_divert`, `cenario_offfield`, `cenario_stopgo`), além da correção de `skid` na cadência do `tel`, atualização de flaps no pacote `failure`, coluna `rota` no `fuzz.csv`, combinações de rota em 25 % dos casos (`FuzzProfile.RouteCombos`) e restrição de avião compatível no sorteio do `fuzz`.
- Achado confirmado (hipótese do revisor): abastecimento no solo durante voo ativo (`groundfuel`) aumenta `FuelAmount` no hangar sem cobrança (`Replay_GroundFuel_IsCharged` em `Skip` documentado, coberto por `Replay_GroundFuel_ReportsFinding`; no C152 real com `stopgo=5@2;groundfuel=10`: `7,0 → 15,8 gal`, `+8,8 gal sem cobrança`).
- Medição no C152 (`20261207-0633`, `--seed 1`): `stopgo=5@2` atuou no TGL #2 com quique às `09:43:09` (`26 OK`, `Tempo=23 min`, `XP=172`, todos os 3 TGLs preservados); `stopgo=5@2;groundfuel=10` falhou apenas em `combustivel_pago` (`+8,8 gal sem cobrança`); `divert`, `offfield` e `groundfuel=10` isolado viraram `sem efeito` com aviso pelos limites de janela (`187 s` de perna final para rampa mínima de `120 s` com margem `20 s + 120 s`, e `11,0 s` com `GS < 5 kt` e motor ligado < `15 s`). No `fuzz --runs 20 --seed 1`: 0 exceções, 7/20 casos sortearam rota (4 efetivos na coluna `rota`), 5 falhas de invariante (`cenario_refinish` 2×, `combustivel_pago` 2×, `cenario_ctd_reinicio` 1×).

**H-4g entregue (2026-12-09):** recorte por perna (`FlightTimeline.FindLegEndUtc`/`Slice`, `--cut auto|off`), desfecho esperado lido do blackbox original (`OriginalBlackbox`, `--expect auto|concluido|forcado|perda`, `--blackbox-dir`), auditoria para `forcado` e `perda` (`desfecho`, `acidente` e ajuste de `fim`/`resultado`/`xp`, fechando o B-12) e sementes por perna no `fuzz` (`--flights <arquivo>@<início>`, `inicio`/`desfecho` no `caso.json` e `BuildReproCommand`). No `FindLegEndUtc`, o corte do motor no solo passou a exigir parada (`|GroundSpeed| < 5 kt`) para não recortar durante o quique de um pouso forçado com o motor já apagado em voo (`0542 --start 3290`). Medições reais: `0542 --start 3290` → `forcado` (`flight_20261208_063737_SIVE_SDAM_PR-NMS.csv`, `24 OK | 2 AVISO | 0 FALHA`); `2316` → `perda` (`flight_20261206_231812_SDAM_SDAM_PR-DJJ.csv`, `25 OK | 2 AVISO | 0 FALHA`); `0633` → `concluido` (`26 OK | 0 FALHA`); `0542 --start 1240` → `concluido` (`Perna: 09:03:19Z → 09:23:16Z`, `26 OK | 0 FALHA`); `0542` perna 1 `--mutate divert` (`cenario_divert` OK, `SDJA`) e `--mutate offfield` (`cenario_offfield` OK, `SSPZ`); `fuzz --runs 20 --seed 1` com `@auto`, `@3290` e `0633`: `20/20`, 0 exceções e 0 invariantes quebradas.


