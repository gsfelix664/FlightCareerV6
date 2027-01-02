# Testes no simulador (MSFS 2024)

Lista única do que precisa do simulador, criada em 2026-12-28 (juntou `TESTES-PENDENTES.md` § 2 a 4, `BACKLOG.md` e os roteiros). Conferências só no app: `TESTES-PENDENTES.md` § 1.

**Como usar:** diga ao Claude o número e o resultado, por exemplo: "A5 ok", "C2 falhou: alerta de torque no táxi às 14h20".
- **Passou:** o Claude marca ✅ com a data aqui e apaga a linha do ID no `BACKLOG.md` (só quando todos os testes daquele ID passaram).
- **Falhou:** o Claude marca ❌, lê o blackbox e o REC do voo e abre um `B-n` com prioridade no `BACKLOG.md`. O primeiro P1 aberto vira a próxima tarefa.
- **Não deu para testar:** fica ⬜, com o motivo.

**Antes de cada voo:** no HUD, ligue o **⏺ REC** antes do motor e desligue no fim. Use **Marcar** no momento estranho. Sem combustível ilimitado.

**Ordem sugerida:** A, B, C, D. Os grupos E a I podem vir em qualquer ordem.

## A. Voo normal: C152 ou C172, instrução local com toques (~40 min)
Passo a passo do voo em `ROTEIRO-VOO.md`.

| Nº | St | O que fazer | Passa se | ID |
|---|---|---|---|---|
| A1 | ✅ 28/12 | Iniciar o voo com um contrato de instrução local (SDCO, SBKP ou SBMT) | O cartão de objetivo abre sozinho (desde 02/01, só com o HUD fechado ou desafixado) sem tirar o foco do MSFS; arrasta, ✕ esconde, 🎯 e Ctrl+Alt+O reabrem sem acionar comando do MSFS | OBJ-CARD-1 |
| A2 | ✅ 28/12 | Olhar o HUD antes de decolar | Linha "CONTRATO" legível, mini-mapa com a área e o ponto de partida, texto "1.500 a 3.000 ft" | 26/11 |
| A3 | ✅ 28/12 | No pátio, ajustar a posição com slew (pouco: menos de 0,54 NM e 100 ft) | O voo não é invalidado | SLEW |
| A4 | ✅ 28/12 | Já com "VOO ATIVO", parar com o freio de estacionamento solto e ficar ~30 s em marcha lenta | O app não entende como pausa | — |
| A5 | ⬜ repetir (B-52 corrigido) | Voar na área abaixo, dentro e acima da faixa | O ponto só conta dentro da área e a no máximo 100 ft da faixa; o item do cartão fica verde | 26/11 |
| A6 | ⬜ falta só o repique no pouso final (B-54) | Fazer os toques e arremetidas, um deles com quique | O HUD conta um por toque; quique na decolagem não conta; pouso que quica e rola conta 1 | TGL |
| A7 | ✅ | Usar 4x em parte do voo | O voo não é invalidado; a duração na tela de logs é igual à do logbook | B-10, B-34 |
| A8 | ✅ 30/12 | Descida com motor reduzido, sem carb heat, tempo bom e mais de 25 °C | Não forma gelo no carburador | B-14 |
| A9 | ✅ 30/12 | C152: passar de ~2.754 RPM por menos de 10 s (em 1x) | Sem inspeção de excesso de RPM | B-22 |
| A10 | ✅ | Flare normal, nariz a 10–12° | Sem "Inspecionar cauda" | B-1 |
| A11 | ⬜ simulado a 9° e 10° sem inspeção (02/01); falta no MSFS, opcional | Tocar com 8–10° de inclinação lateral (asa baixa, não nariz), perto da velocidade normal de pouso | Sem "Inspeção da ponta da asa" | B-8 |
| A12 | ✅ 02/01 | Pouso suave com freio leve | Sem evento de derrapagem | B-2 |
| A13 | ⬜ falta só ver a dica na tela de logs | Um toque de ~300 fpm e um pouso final suave | O de 300 fpm não diz "manteiga"; resumo e tela de logs mostram o pouso final, e o pior toque na dica do cartão TOUCHDOWN | B-38, B-6 |
| A14 | ✅ 02/01 | Encerrar o voo e fechar o app | Contrato pago, XP detalhado, nada de combustível cobrado a mais, diário certo, avião no aeroporto certo e processo encerrado | 22/11 |

## B. Voo de abusos: C152 ou C172 (~40 min, pode ser em partes)
| Nº | St | O que fazer | Passa se | ID |
|---|---|---|---|---|
| B1 | ⬜ | Abastecer pelo menu do MSFS antes de soltar o freio | "COMBUSTÍVEL ALTERADO" e monitoramento cancelado | B-19 |
| B2 | ⬜ | Abastecer pelo menu numa escala, motor ligado | "COMBUSTÍVEL NÃO PAGO" e "VOO INVALIDADO", cancelado | B-19 |
| B3 | ⬜ | Abastecer pelo menu em voo | Mesmos avisos e o voo segue; no fim, Hangar = a bordo − não pago | B-19 |
| B4 | ⬜ | Numa escala com o monitoramento desligado, chamar o caminhão do MSFS | Despesa "Combustível (caminhão do sim)" = galões × preço do dia; a perna seguinte inicia sem "COMBUSTÍVEL DIVERGENTE" | H-4f |
| B5 | ⬜ | Teleportar pelo mapa do MSFS em voo | Voo invalidado | B-10 |
| B6 | ⬜ | Slew em voo ou longe do aeródromo | "VOO INVALIDADO" com o motivo; evento `SLEW` no blackbox | SLEW |
| B7 | ⬜ | Pouso duro (mais de 400 fpm) com quique leve depois | "Inspecionar" no Hangar; o quique leve não soma dano nem inspeção | B-5 |
| B8 | ⬜ | Frenagem forte com roda travada | Gera evento de derrapagem | B-2 |
| B9 | ⬜ | Táxi rápido em curva, derrapagem, estol, partida com os faróis ligados | Cada abuso aparece no blackbox e o desgaste é plausível | 22/11 |
| B10 | ⬜ | Terminar com um toque e arremetida a menos | Contrato não cumprido, com o motivo na tela | 22/11 |
| B11 | ⬜ falta a batida leve | Bater o avião (use um avião que possa perder) | Perda total, voo no diário, contratos de volta ao mercado; batida leve gera dano frontal | 22/11 |
| B12 | ⬜ | Pouso normal corrigindo a direção com pulsos de pedal entre 40 e 15 kt; depois, no táxi, uma curva de 90° acima de 22 kt | O pouso não gera "Inspeção da direção do trem dianteiro"; a curva gera | B-56 |

## C. Bimotores e turboélices
| Nº | St | O que fazer | Passa se | ID |
|---|---|---|---|---|
| C1 | ⬜ | King Air em SBMT, 2 PAX + 22 lb: abrir o briefing | Tabela "COMO DISTRIBUIR O PESO": Piloto 170, Copiloto 22, Passageiros 340; a coluna do simulador muda ao carregar; troca com o avião; some em voo | PESO-DICA-2 |
| C2 | ⬜ | King Air ou TBM: táxi e voo normal, com REC | Sem alerta de torque; `turb-max-torque-percent` bate com o painel | B-49 |
| C3 | ⬜ | King Air: baixar o trem acima de 182 kt | Excedência e inspeção do trem; `gear-position` vai de 0 a 100 | B-50 |
| C4 | ⬜ | Turboélice (C208, TBM, King Air): tocar com 8–10° de inclinação | Sem inspeção da ponta da asa | B-9 |
| C5 | ⬜ | DA62: partir os dois motores | As velas dos motores 1 e 2 perdem o mesmo tanto no Hangar | B-29 |
| C6 | ⬜ | SR22 ou Bonanza: voo normal, com REC | Sem inspeção de RPM nem de CHT | B-27 |
| C7 | ⬜ | Turbina: partida normal e uso elétrico com o motor desligado | Sem alerta falso na partida; bateria cai de forma plausível | 22/11 |

## D. Pane do flap por disjuntor (F-3c, nunca vista no simulador)
| Nº | St | O que fazer | Passa se | ID |
|---|---|---|---|---|
| D1 | ⬜ | C152 no solo, motor ligado: rodar o comando abaixo e mover o flap | O flap para | F-3c |
| D2 | ⬜ | C152: com `circuits --read-only`, rodar antes e depois de ligar o pitot | Só um circuito muda: é o do pitot (mande a saída) | F-3 |
| D3 | ⬜ | C172 G1000 com a pane do flap | O disjuntor salta e o flap para; rearmar resolve ou ele salta de novo em 2 a 8 s | F-3c |
| D4 | ⬜ | Com a pane ativa, recarregar o avião | O disjuntor abre de novo e não conta como rearme | F-3c |
| D5 | ⬜ | Reparar no Hangar | O disjuntor fecha e o flap volta | F-3c |

```powershell
dotnet run --project src/FlightCareer.SimVarProbe -- circuits --pull 5
```

## E. Peças gastas (depende de uma peça abaixo de 10 %)
O app não tem botão para gastar peças. Espere acontecer num avião velho ou peça ao Claude para preparar um avião de teste (altera o banco: app fechado, backup e a sua autorização).

| Nº | St | O que fazer | Passa se | ID |
|---|---|---|---|---|
| E1 | ⬜ | Pousar algumas vezes com pneu abaixo de 10 % | Em poucos pousos vem "PNEU MURCHO" ou "ESTOURO DE PNEU" e o avião fica interditado | B-23 |
| E2 | ⬜ | Ver o Hangar depois do E1 | Só o pneu que furou está quebrado | B-28 |
| E3 | ⬜ | Voar até uma peça gasta quebrar | O alerta fala daquela peça; aviônico ou porta não derruba o elétrico | B-31 |
| E4 | ⬜ | Bimotor: pane no motor 2 | Só o motor 2 cai; o reparo no Hangar o libera | B-32 |
| E5 | ⬜ | Bimotor: fogo no motor 2 | Apaga ao cortar o combustível do 2 | B-32 |
| E6 | ⬜ | Bimotor: ave ou bronzina | Só as peças de um motor caem; o alerta diz "motor N" | B-30 |
| E7 | ⬜ | Pane nativa ligada a peça quebrada: ver o Hangar | O botão da linha tem o mesmo valor do diálogo de cobrança | B-17 |

## F. Situações específicas
| Nº | St | O que fazer | Passa se | ID |
|---|---|---|---|---|
| F1 | ⬜ | C152 com menos de 18 °C: potência alta logo após a partida | Sem desgaste por "óleo frio"; no C172 continua havendo | B-33 |
| F2 | ⬜ | Comprar um usado e voar | Nenhuma peça sobe ao ativar o monitoramento | B-16 |
| F3 | ⬜ | C172 no MSFS com o C152 ativo no Hangar | O peso mostra MTOW 1.670 e nenhum aviso de sobrepeso | W&B |
| F4 | ⬜ | Translado além do alcance: pousar numa escala, abastecer e seguir | O contrato continua aceito na escala e conclui no destino | TRANSLADO-ALCANCE |
| F5 | ⬜ | Sincronizar aeroportos com o MSFS | LPMA segue Tier 1 e SBJF Tier 2; `SDNY` segue "Aeroclube de Nova Iguaçu" | B-20, B-4 |
| F6 | ⬜ | Se aparecer `TOQUE_1HZ` no blackbox (não dá para forçar) | Inclinação, nariz e fpm plausíveis, sem quique falso | B-7, B-11 |
| F7 | ⬜ repetir com céu limpo (em 02/01 havia nuvem) | Pouso com tempo bom, sem chuva nem nuvem | O XP não traz "Condições IMC" (suspeita aberta, adiada em 16/12) | IMC |
| F8 | ⬜ repetir o clique no ✕ (B-58 corrigido) | Iniciar um voo com o HUD aberto e fixado (📌) | Avisos e lista de objetivos aparecem dentro do HUD, sem janelas separadas; clicar no ✕ de um aviso não tira o foco do MSFS | HUD-UNICO |
| F9 | ⬜ falta repetir com um aviso na tela | Em voo, fechar, desafixar (📌) ou minimizar o HUD e depois reabrir | O cartão de objetivo e os avisos voltam às janelas separadas e somem delas quando o HUD reabre; nenhum aviso se perde | HUD-UNICO |

## G. Missões
| Nº | St | O que fazer | Passa se | ID |
|---|---|---|---|---|
| G1 | ⬜ | Inspeção de linhas, contrato novo | L1..Ln ficam sobre a ferrovia, linha ou duto do cenário; o teto permite o trecho todo | 18/12 |
| G2 | ⬜ | A mesma, a 16x, abaixo do teto e a menos de 0,5 NM dos pontos | Todos contam, na ordem; acima do teto o HUD diz "acima" e não conta | B-48 |
| G3 | ⬜ | Triângulo VFR com toque e arremetida, e escalas com motor ligado | Escalas e pontos contados; paga no fim | 26/11 |
| G4 | ⬜ | STOL, cheque e translado de manutenção | Conclui, ou falha com motivo claro (pedem fase 2 ou 3) | 26/11 |
| G5 | ⬜ | SAR, patrulha e os outros tipos de busca | HUD certo em cada modo; mapa do SAR sem o alvo; teto medido pela elevação da origem | E2C-2 |
| G6 | ⬜ | Fotografia e paraquedistas (Boituva) | Pernas e lançamento contados; locais reais no briefing | 22/11 |
| G7 | ⬜ | Panorâmico sem passar por todos os pontos | Contrato incompleto, com os pontos que faltaram | 22/11 |

## H. Multipernas (roteiro próprio)
Passo a passo em `docs/plans/roteiro-msfs-multipernas.md`. As MP-3 a MP-7 já foram entregues em 05/12. Informe como "H 2.7 ok".

| Nº | St | Bloco | ID |
|---|---|---|---|
| H1 | ⬜ | § 1: o voo leva só os contratos do aeródromo do avião | MP-1 |
| H2 | ⬜ | § 2 e 2B: capacidade por perna e instrução sem passageiros | MP-2, MP-2B |
| H2C | ⬜ | § 2C: distâncias da instrução e referência visual | INSTR-DIST, VISUAL-REF |
| H3 | ⬜ | § 3: ordem da rota | MP-3 |
| H4 | ⬜ | § 4: combustível da rota | MP-4 |
| H5 | ⬜ | § 5: fim da perna e quadro | MP-5 |
| H6 | ⬜ | § 6: progresso por contrato | MP-6, MP-6B |
| H7 | ⬜ | § 7: espera no solo | MP-7 |
| H8 | ⬜ | § 8: teste final integrado | todas |

## I. Medições para funcionalidade nova (não é conferência)
| Nº | St | O que fazer | Para quê | ID |
|---|---|---|---|---|
| I1 | ⬜ | SimVar Watcher, passos 1 a 5 de `docs/plans/perda-desempenho-amarelo.md` § 3 | Saber se dá para reduzir a potência de um motor gasto | F-4 |

## Resultados
| Data | Nº | Resultado | O que foi feito |
|---|---|---|---|
| 28/12 | A1, A2 | Passou | Informado pelo usuário (C152 PR-SVD, SDCO) |
| 28/12 | A3 | Passou | REC: slew de 0,01 NM e 1,1 ft no pátio; o voo ativou sem invalidar |
| 28/12 | A4 | Parcial | REC: em 2,5 min de marcha lenta (0,0625x a 128x) a regra de pausa não dispara em nenhuma leitura. Falta com o voo ativo: antes de soltar o freio o app nem avalia a pausa. O evento nativo de pausa não é gravado no REC |
| 28/12 | A5 | A confirmar | Usuário informou ok, mas o avião ainda taxiava às 07:28 e não há outro voo gravado no dia |
| 28/12 | A4 | Passou | Voo ativo, 58 s parado com o freio solto, ~10 s deles a 16x: a regra de pausa não dispara em nenhuma leitura. No fim do voo, conferir no blackbox "Duração Total" ≈ "Tempo Real" + ~2,5 min |
| 28/12 | A5 | Falhou (altitude) | "máx. 5.300 ft: acima" com o altímetro em ~5.280 ft. Altitude real no HUD 5.610 ft. Aberto o B-52; repetir depois da correção |
| 28/12 | A6 | Parcial | Toque e arremetida em SBWM às 07:50 (360 fpm, 1,27 G, 25 s no solo, mínimo 32 kt), sem quique: pela regra conta 1. O contrato do dia (triângulo VFR) não pede TGL, então o HUD não mostra o contador: conferir a contagem num contrato de circuito, e falta o toque com quique |
| 28/12 | A6 | Quique ok na regra; falta o HUD | SBWM às 07:55: tocou (207 fpm), rolou ~3 s, voltou ao ar por ~7 s, tocou de novo (408 fpm, ~1,5 s) e arremeteu. A regra repetida sobre as leituras de 1 s do REC conta 1 pelo conjunto (total 2 no voo). Falta ver o número no HUD (contrato de circuito) e um quique na decolagem. A inspeção de trem por toque de lado no 2º toque é coerente: deriva de ~8,5° a 47 kt |
| 28/12 | A6 | Falhou (repique) | Pouso final em SBWM às 07:57: contato de 0,5 s, repique e rolagem até parar. A regra repetida sobre o REC conta mais um TGL (3 no voo; o certo é 2). Aberto o B-54 |
| 28/12 | A7 | Passou | 2x a 16x no ar, voo não invalidado; blackbox 67,0 min = diário 1,116 h. Bate com o REC descontando as pausas do piloto |
| 28/12 | A4 | Confirmado | Duração do blackbox coerente com o tempo simulado: o aviso "conferir no fim" está resolvido |
| 28/12 | A10 | Passou | Flare de 11–13°, toque com 10,4°: sem inspeção de cauda |
| 28/12 | — | Falhou (mapa) | Contrato retomado em SBWM: o ponto de reporte já cumprido continuou no mapa. Aberto o B-53. Escala 1/2, ponto e combustível (7,7 gal) foram gravados certo |
| 30/12 | A8 | Passou | C152, SBWM: descidas em marcha lenta sem carb heat, ar de 16 a 26 °C (185 s simulados acima de 25 °C), carburador entre 7 e 12 °C; sem aviso de gelo nem perda de motor |
| 30/12 | A9 | Passou | 9 s acima de 2.754 RPM em 1x, pico 2.846: sem inspeção (o corte é 10 s) |
| 30/12 | A11 | Não avaliado | 1ª tentativa: estol a 35 kt com nariz a 12°, queda a 1.655 fpm e perda total. 2ª (07:30), já sem monitoramento: 712 fpm, nariz 14,6° e inclinação lateral de só 6,6° no contato. O teste é de inclinação lateral |
| 30/12 | B11 | Parcial | Perda total aplicada, voo no diário (1,193 h = 71,6 min do blackbox), contrato voltou ao quadro zerado (188 NM, sem progresso). Falta a batida leve. O motivo na tela citou nariz 16° para baixo no contato, mas o nariz estava 1,5° para cima: aberto o B-55 |
| 02/01 | A6 | Quase completo | C172 PP-XIX, SBMT, contrato de 1 TGL: o quique na decolagem (0,6 s no ar) não contou; o pouso com quique de 0,6 s e 32 s de rolagem contou 1; contrato pago. Regra repetida no REC: 1 TGL. Não houve repique no pouso final |
| 02/01 | A11 | Não avaliado | Toque com 21,9° de inclinação: a inspeção da ponta da asa é correta (limites do C172: 18/21/24°). O 2º contato, com 5,4°, não gerou inspeção. B-55 confirmado: blackbox 21,9 / 5,4 / 1,4° e REC 21,8 / 5,4 / 1,2° |
| 02/01 | A12 | Passou | Pouso a 88 fpm; freio em pulsos a partir de 61 kt, com picos de 100 %. Nenhuma roda travou e não houve evento de derrapagem |
| 02/01 | A13 | Passou nos dados | Toques de 249 e 88 fpm: nota "EXCELENTE", sem "manteiga"; o resumo traz 88 fpm no pouso final e "Pior Toque: 249 fpm". Falta olhar a dica do cartão TOUCHDOWN |
| 02/01 | A14 | Passou | Contrato pago uma vez (US$ 632), 173 XP detalhados, 15,3 min no diário e no blackbox, avião em SBMT, nenhuma cobrança de combustível, 51,1 gal no Hangar (48,1 utilizáveis + 3). App fechado às 07:40: o processo encerrou |
| 02/01 | F7 | Não avaliado (havia nuvem, segundo o usuário) | O XP trouxe "+50 Condições IMC". Visibilidade de 7,9 a 8,8 km e sem chuva; veio do `AMBIENT IN CLOUD`, ligado em 87 % do tempo no ar e por 50 s com o avião no solo |
| 02/01 | — | Falhou (bequilha) | "Inspeção da direção do trem dianteiro" sem curva, só na rolagem do pouso final. Aberto o B-56 |
| 02/01 | F8 | Parcial | Voo das 07:58 (C172, SBMT), lido com o voo ainda ativo: HUD visível e fixado, cartão escondido, e a janela separada de avisos nem chegou a ser criada nesta execução do app. Falta saber se o clique no ✕ tira o foco |
| 02/01 | F9 | Parcial | O cartão separado foi criado e está escondido com o HUD aberto, como esperado depois de fechar e reabrir o HUD (ou de usar o 🎯). Nenhum aviso passou para a janela separada |
| 02/01 | B12 | Não avaliado | Abaixo de 40 kt o pedal chegou só a 9 % (a regra antiga também não dispararia); os pulsos de 36 a 46 % foram entre 50 e 63 kt. Sem curva de táxi na gravação |
| 02/01 | A11 | Não avaliado | Único toque do voo: 336 fpm com 1,0° de inclinação lateral |
| 02/01 | F8 | Falhou (foco) | O usuário clicou no ✕ e o MSFS perdeu o foco. Reproduzido fora do simulador e corrigido (B-58) |
| 02/01 | — | Falhou (HUD) | Voo das 07:58 encerrado às 08:03: o HUD continuou em "FINALIZANDO (5s)". Corrigido (B-57) |
| 02/01 | A11 | Simulado, não testado no MSFS | Replay do voo das 07:14 com a inclinação do 1º toque (249 fpm) reduzida: 9,0° e 10,0° sem inspeção; 19,1° com inspeção da ponta da asa (controle) |
