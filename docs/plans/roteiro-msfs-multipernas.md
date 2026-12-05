# Roteiro de testes no MSFS — multipernas e manifesto (MP-1 a MP-7)

> Para o usuário rodar no PC com MSFS 2024. Cada sessão que entregar uma MP acrescenta o bloco dela aqui.
> Situação: **MP-1, MP-2, MP-2B, INSTR-DIST e VISUAL-REF prontas**; MP-3 a MP-7 ainda não implementadas.
> Anote em cada passo **OK / FALHOU + o que viu**. Em falha, mande `logs/app-errors.log` e um print (pasta do app: `src/FlightCareer.UI/bin/Debug/net10.0-windows/`).

## 0. Preparação (uma vez)
1. Atualize e compile a base (`iniciar.bat`). Faça backup do `flightcareer.db` antes de começar.
2. Tenha no Hangar, em **SBMT**: um **C172** (3 PAX, 878 lbs de payload) e, se possível, um **C152** (1 PAX, 530 lbs).
   Para o teste de cabine conversível (MP-2, passo 2.6): um **King Air** (qualquer versão).
3. MSFS 2024 aberto, avião no pátio de SBMT, motor desligado.

## 1. MP-1 — o voo leva só os contratos do aeródromo do avião
| # | Passo | Esperado |
|---|---|---|
| 1.1 | Com o C172 ativo em SBMT, aceite 1 contrato que sai de SBMT. | Briefing abre já com o contrato no roteiro (sem precisar reabrir). |
| 1.2 | No Hangar, ative um avião que está **em outro aeródromo**. Abra o briefing. | Aviso amarelo "1 contrato aceito está em outro aeródromo…" com título e SBMT; o contrato **não** aparece no roteiro. |
| 1.3 | Volte a ativar o C172 de SBMT. | O contrato volta ao roteiro; o aviso some. |
| 1.4 | Voe o contrato até o destino e corte o motor. | Liquidado no destino; nada "teleporta" para outro avião. |

## 2. MP-2 — avisos de capacidade por perna (só avisa; exceção: instrução, § 2B)
| # | Passo | Esperado |
|---|---|---|
| 2.1 | C172 em SBMT, sem contratos. Aceite 1 contrato com **2 PAX**. | Sem aviso de capacidade. |
| 2.2 | Aceite outro contrato com **2 PAX** saindo de SBMT para o **mesmo destino**. | Aviso "Perna 1 (SBMT ➔ XXXX): 4 PAX para 3 assentos." com Sim/Não. **Não** → nada aceito. **Sim** → aceita. (Antes da MP-2 não avisava: só somava o lote novo.) |
| 2.3 | No briefing, com os dois aceitos. | Banner amarelo de capacidade com o mesmo texto, abaixo do aviso de "outro aeródromo" (se houver). |
| 2.4 | Clique em iniciar o voo. | Pergunta "Deseja iniciar o voo mesmo assim?". **Não** → não inicia. **Sim** → segue normalmente. |
| 2.5 | Descarte um dos contratos no briefing. | Banner some. |
| 2.6 | **Cabine exclusiva:** aceite um contrato de **instrução** (ex.: circuito de toques) e um de **carga/pax** para outro destino, os dois em SBMT. | Sem aviso de cabine exclusiva (a instrução é uma perna local separada). |
| 2.7 | Aceite um **VIP/executivo** e outro contrato para o **mesmo destino**. | Aviso "'<título>' exige cabine exclusiva e não pode dividir o voo com outros contratos." |
| 2.8 | **MTOW:** C152 com tanque cheio + contrato que leve o peso de decolagem acima do MTOW. | Banner com "decolagem com N lbs para MTOW de M lbs." na perna. |
| 2.9 | **Cabine conversível:** King Air em configuração **Carga** (Hangar), aceite carga entre o payload de fábrica e +30 %. | **Sem** aviso de payload (sem assentos, o payload útil é maior). Com PAX nessa configuração, o bloqueio antigo continua. |
| 2.10 | **Gate pré-voo por perna:** em SBMT, aceite uma **instrução local** (perna 1, 1 aluno) e uma **carga** para outro destino (perna 2). No EFB do MSFS carregue **só** o aluno (perna 1). | Item "Payload e PAX" do gate fica **verde** com o peso da perna 1 (antes exigia instrução + carga). A instrução é voada sem a carga (regra confirmada). |
| 2.11 | Bloqueios antigos continuam: carga perigosa só cargueiro + PAX; contrato de fase acima da sua. | Continuam **bloqueando** (não viraram aviso). |

## 2B. MP-2B — instrução não divide voo; panorâmico na fase 2
| # | Passo | Esperado |
|---|---|---|
| 2B.1 | Em SBMT, aceite uma **navegação VFR** (triângulo) e depois uma carga ou pax de SBMT para a **1ª escala** do triângulo. | Ao aceitar o segundo: janela vermelha **"Voo de Instrução (NO-GO)"** "'<título>' é voo de instrução/cheque e não pode levar passageiros nem carga…"; o contrato **não** é aceito. |
| 2B.2 | Mesmo teste com **circuito de TGL** + pax/carga para outro destino. | Sem bloqueio (a TGL é perna local separada, voada antes). |
| 2B.3 | Se já tiver no manifesto (de antes da MP-2B) instrução + contrato na mesma perna, clique em iniciar o voo. | Bloqueia com a mesma janela; descartar um dos dois libera. |
| 2B.4 | Piloto na **fase 1**: abra o quadro em SBMT (renove o quadro se precisar). | Sem voo **panorâmico** liberado; só instrução, TGL, navegação, cheque e translados. Na fase 2 o panorâmico aparece. |
| 2B.5 | VIP + outro contrato na mesma perna. | Continua **só aviso** (Sim/Não), não bloqueio. |

## 2C. Instrução: distâncias (INSTR-DIST) e referência visual (VISUAL-REF)
> Use o cheat de caixa (Debug › Caixa) se precisar; renove o quadro (Debug › Resetar e regerar missões) para ver contratos gerados com as regras novas.
| # | Passo | Esperado |
|---|---|---|
| 2C.1 | Quadro de SBMT, regere algumas vezes. Olhe **cheques**. | Metade com área de instrução; metade "Cheque Prático: Navegação Curta SBMT → XXXX" com destino a 15–30 NM (ex.: **SDTB Atibaia**, SDNI, SBJD). |
| 2C.2 | Olhe **navegações VFR só ida** e **triângulos**. | **Nunca** SDTB nem destino a menos de 28 NM. Triângulo: pernas de 28–75 NM e total de 150–200 NM; aparece tier 4 com pista ≥ 2.500 ft. |
| 2C.3 | Fase 1: procure "triângulo longo". | Aparece bloqueado (exige fase 2), com 300–400 NM. |
| 2C.4 | Instrução local em SBMT. | Continua indo para a área real **SBR458 "INSTRUÇÃO 1"** (perto de Atibaia) e volta a SBMT. |
| 2C.5 | Leve o avião (traslado/pular) a **SDCO Sorocaba** e veja a instrução local. | Setor com nome de referência visual quando houver, ex.: "Setor SO (Represa de Itupararanga)", a 8–20 NM; nunca pico/serra. Sem referência na faixa: "Setor NE" simples. |
| 2C.6 | Voe um cheque com destino (2C.1) no MSFS. | Pouso completo no destino conta a escala; volta e pouso em SBMT conclui o contrato e paga. |

## 3. MP-3 — ordem da rota (ótima + manual)
| # | Passo | Esperado |
|---|---|---|
| 3.1 | Em SBMT, aceite 3–4 contratos simples para destinos em direções diferentes, **na ordem errada** (o mais longe primeiro). | Briefing ordena do mais perto ao mais longe (menor distância total); HUD no voo aponta para o 1º destino da lista. |
| 3.2 | Na perna final de um destino, use ▲/▼. | Ordem troca, "Rota automática" aparece; fechar e reabrir o app mantém a ordem. "Rota automática" volta à ótima. |
| 3.3 | Multi-escala (não instrução) com escala de parada completa em X + carga de SBMT para X. | Uma só perna até X entregando a carga (sem SBMT→X→SBMT→X); corte do motor em X liquida a carga e conta a escala. |

## 4. MP-4 — combustível da rota
| # | Passo | Esperado |
|---|---|---|
| 4.1 | Rota de 3+ pernas com pouco combustível a bordo. | Bloco "Combustível da rota": total + reserva 45 min, "Abastecer em XXXX antes da perna N: ≈ G gal (US$)". |
| 4.2 | Multi-escala que proíbe reabastecer, com o ponto de abastecimento numa escala dele. | Aviso vermelho "O contrato … proíbe reabastecer em XXXX: decole com mais ≈ G gal" (ou "o tanque não basta"). |
| 4.3 | Tanque cheio e rota curta. | "Combustível a bordo cobre a rota com reserva". |

## 5. MP-5 — fim da perna e quadro
| # | Passo | Esperado |
|---|---|---|
| 5.1 | Termine uma perna com outro contrato ainda a bordo. | Overlay "ESCALA/VOO CONCLUÍDO" com botões **Quadro local** e **Próxima perna**; cada um traz o app à frente na tela certa (testar com o MSFS em tela cheia e em janela). |
| 5.2 | Termine o último contrato. | Só **Quadro local**. |
| 5.3 | Quadro com contratos a bordo. | Linha "A bordo: N pax · L lb — livre: …" (ou "Cabine exclusiva a bordo"); filtro **Cabe a bordo** esconde o que estouraria assentos/peso; duas levas acima da capacidade: a 2ª some. |

## 6. MP-6 — rastreador por contrato e nota por pouso
| # | Passo | Esperado |
|---|---|---|
| 6.1 | Dois contratos multi-escala no mesmo voo (ex.: dois triângulos ou multi_stop) com escalas diferentes. | Cada um conta as próprias escalas; o HUD mostra o primeiro ainda incompleto. |
| 6.2 | Triângulo com ponto de reporte: passe pelo ponto, pouse na 1ª escala, feche e reabra o app, decole. | HUD "Pontos 1/1" (restaurado); outro contrato com o mesmo ponto **não** ganha o crédito. |
| 6.3 | Complete um triângulo. | Perna parcial mostra "Pouso: NN"; na conclusão, "Nota dos pousos: NN (n pousos)". Pagamento e XP iguais ao de antes. |

## 7. MP-7 — espera no solo do bate-volta
| # | Passo | Esperado |
|---|---|---|
| 7.1 | Aceite "Ronda Médica e Vacinação" (fase 3) e pouse na escala. | Mensagem "Espera mínima no solo: 90 min (botão Aguardar no briefing)". |
| 7.2 | Briefing logo depois. | Aviso "a equipe precisa de mais N min no solo" e botão **Aguardar** (avança o relógio de carreira, sem espera real). |
| 7.3 | Tente iniciar o voo sem aguardar. | Pergunta Sim/Não; Sim avança o relógio e inicia; Não cancela. |

## 8. Teste final integrado (plano § 4)
- Exemplo A+B+C completo: aceite → perna 1 → liquidação → fechar e reabrir o app → perna 2; troca de avião com carga a bordo; milk run; cancelar com outro contrato a bordo.
