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

## 4. Tarefas (cada uma com spec para o Gemini; arquivos quentes com revisão linha a linha)
| ID | Escopo | Arquivos |
|---|---|---|
| TP-1 | `TestFlightScenario` + `ScriptedFlightGenerator` (Domain) + testes (perfil coerente: VS no toque, tempo, distância, fases) | Domain, Tests |
| TP-2 | Painel "Piloto de teste" na janela de Debug: cenário, aceleração, "Voar contrato aceito", parar | `DebugViewModel`, `DebugWindow.xaml` |
| TP-3 | Lote de N voos + resumo CSV + resposta automática dos diálogos no modo de teste | `MainViewModel`/`BriefingViewModel` (quentes) |
| TP-4 | Modo de teste + botão SLEW (evento no SDK) sem invalidar | `FlightMonitor`, `SimConnectService` (quentes), HUD |

Ordem: TP-1 → TP-2 (já dá para clicar e voar um contrato) → TP-4 → TP-3.

## 5. Decisão aberta (usuário)
- Voos de teste na **carreira principal** ou num **piloto separado** (recomendação: piloto "TESTE" separado ou cópia do `flightcareer.db`, para não sujar caixa, XP e histórico da carreira real).
