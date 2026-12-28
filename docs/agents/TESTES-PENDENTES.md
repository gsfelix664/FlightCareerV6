# Testes pendentes (app e MSFS)

Lido sob demanda, só quando houver teste ou voo. **Lista única das conferências**: a passagem de sessão só aponta para cá.
Cada linha traz o ID e o que deve ser visto; o detalhe técnico está na mesma linha do `docs/BACKLOG.md` ("Feito — conferir no voo").
Conferiu? Apague a linha aqui e no BACKLOG. Deu errado? Abra um `B-n` no BACKLOG. Roteiro de voo pronto: `ROTEIRO-VOO.md`.

## 1. Só no app (não precisa do MSFS)

**Hangar**
- HANGAR-UX (23/12): tela nova. Um veredito por avião ("Pode voar", "Pode voar, com ressalvas", "Não pode voar") igual no cartão da frota e no centro; "O que fazer" em ordem de prioridade, cada botão abre o serviço certo com o mesmo preço; seguro vencido impede o voo; "Revisões" sempre visível; `Esc` fecha a área; seguro e custos recolhem. Conferir também o HUD (selo do avião).
- UI-CICLOS (21/12): área Trem mostra "N pousos · passou da vida recomendada (N)" nas peças por ciclo que passaram dela.
- ANUAL-COBRE-OLEO (23/12): usado recém-comprado: "O que fazer" sugere a anual e não a troca de óleo (a não ser que o óleo esteja perto do prazo ou vencido).
- HORAS-USADO (23/12): PP-XIX › Cauda: nenhuma peça "Normal" com aviso de vida recomendada; saúde e estados iguais aos de antes.
- B-17: pane nativa ligada a peça quebrada: o botão da linha tem o mesmo valor do diálogo de cobrança.
- B-42: trocar o óleo; bomba e radiador de óleo mantêm saúde e horas.
- B-41: avião em SILL (Tier 4): preço por galão do Hangar igual ao do briefing (~US$ 8,28).
- B-45: vender um avião com pane aberta: `AircraftDefects` fica sem linhas dele; na 1ª abertura as 8 órfãs do banco real somem.

**Mercado**
- MERCADO-TIER (23/12): nos anúncios NPC novos, ~25 % em Tier 1, ~35 % em Tier 2 e ~40 % em Tier 3; os que já tinham aeroporto não mudam.
- MERCADO-REGIAO (23/12): na 1ª abertura os anúncios NPC são refeitos (~146, com base no Brasil ~40 % no Brasil, ~40 % na América do Sul e ~20 % no resto do mundo) e os do piloto ficam; filtro `REGIÃO` (todos, `SÓ BRASIL`, `MEU CONTINENTE`) junto com categoria e busca; mudar a posição atual do piloto não altera a preferência; CAP-4 continua só no Brasil.
- MERCADO-MUNDO (23/12): anúncios em vários países, com cidade no cartão e aeroporto e distância na ficha; busca por cidade, país ou ICAO e ordem "MAIS PRÓXIMAS"; o avião comprado fica no aeroporto do anúncio. Hangar › `Matrícula`: troca por uma sorteada do país onde o avião está; recusa se a atual já for de lá. O diálogo mostra a taxa (C152 US$ 560), que sai do saldo e aparece no extrato como "Certificação" (MATRICULA-TAXA).
- UI-MERCADO (23/12): imagem maior e ficha da aeronave inteiras também em janela estreita.
- B-36: fechar por algumas horas e abrir: anúncios mudam aos poucos, cerca de 80 a 115 ativos, saldo certo se o avião do piloto foi vendido.
- B-35/B-39: usados antigos bem mais baratos; venda com "Ano 1980" no C152, "Ano 2012" no King Air e "DESCONTO (20%)"; no Hangar, "Valor segurado" do King Air ≈ US$ 4,38 milhões.

**Quadro de missões**
- UI-MAPA (22/12): barra de ícones do mapa; lista e painel direito com os textos inteiros; na janela de 1400 px o painel direito não sai da tela.
- UI-ICAO (22/12): Cascavel aparece só como `SBCA`, sem "MSFS: SSKW", no quadro e no briefing.
- COTA-QUADRO: contratos por dia dentro da faixa do tier (3: 50 a 70; 2: 100 a 140); em 17/12 bateu (SBMT 106, SDLU 64); falta ver mudar no dia seguinte (18/12: SBMT 128, SDLU 57). Acima da cota, o quadro desce ~5 % por minuto. Cabeçalho sem os dois botões.
- QUADRO-FASES: em fase 1, todos os contratos aparecem, os bloqueados com "🔒 FASE n" e sem aceite; "Só da minha fase" os esconde. O rodízio VFR segue a semana da carreira.
- B-44: ordenar por "Maior XP": os "≈ XP" ficam em ordem decrescente.
- B-20/B-4: na 1ª abertura os tiers são recalculados; LPMA em Tier 1, SBJF em Tier 2, `SDNY` = "Aeroclube de Nova Iguaçu"; continuam assim depois de sincronizar com o MSFS.
- F-2: parado num aeroporto fora do simulador (ex.: KPBI), quadro vazio com o texto do translado; contrato aceito com aeroporto sumido mostra "Devolver contrato".
- B-3: quadro e briefing com "Via XXXX (N NM)", N ≤ 200; sem estação perto, "METAR indisponível".
- 17/12: SDLU → SBGP mostra "Bagagem: 15 lb" no quadro, no chip e no roteiro, e o nome do tipo só na etiqueta. Aceitar ou iniciar dois translados juntos abre "Contratos Incompatíveis (NO-GO)"; o par SBGP + SDAM já aceito exige descartar um.

**Briefing, carreira e telas gerais**
- DADOS-AVIOES (23/12): King Air no briefing com MAX FUEL 3.611 lbs e 670 lbs/h; o peso planejado do combustível sobe ~12 % nos aviões a querosene.
- UI-CARREIRA: cartão lateral com anel de nível e requisitos da próxima fase; clicar na fase abre o painel em modal (fecha com X, Esc ou clique fora); homologar cobra a taxa uma vez e passa à fase seguinte; o cartão segue certo depois de alguns minutos no quadro (recarga de 60 s).
- TRANSLADO-ORIGEM (23/12): no Hangar, selecionar um avião não ativo em outro país e clicar em "Translado": a origem é o pátio dele; voar o torna ativo e o imediato não move o piloto. Botão "Tornar ativa" / "✓ Ativa".
- UI-AVISOS (21/12): descartar contrato pede uma confirmação e mostra aviso no canto que some sozinho; idem Hangar, Mercado e translado.
- TRANSLADO-BOTOES (23/12): no translado, botões apagados sem destino e acesos com destino válido; as três parcelas da Opção 2 somam o total.
- TRANSLADO-ALCANCE (28/12): destino distante mostra "Além do alcance" com o número de escalas e os botões seguem acesos; destino perto não mostra nada; a Opção 2 mostra as três linhas finais.
- Layout (18/12): Seleção de Piloto com a lixeira inteira; Novo Piloto com INICIAR CARREIRA visível e lista de dificuldade escura; lista de ordenação do quadro igual a antes.
- B-43: circuito em menos de 13,5 min sem "Prazo Cumprido" no resumo do XP.

## 2. No MSFS

**Precisa de roteiro próprio**
- F-3c: C152 com `SimVarProbe circuits --pull 5` (o flap para?) e circuito do pitot; roteiro da pane na linha F-3c do BACKLOG.
- PESO-DICA-2 (20/12): tabela "COMO DISTRIBUIR O PESO" no briefing com contrato (total, composição, faltam/sobram), abaixo da conferência; some em voo. O envio automático foi recusado pelo usuário (`plans/simconnect-wb-deteccao-aeronave.md`).
- INSPEÇÃO DE LINHAS (18/12): contrato novo de `inspecao_linhas` com L1..Ln sobre a ferrovia, linha de transmissão ou duto que aparece no cenário, e teto que dê para voar no trecho todo. O "desvio" do HUD é da reta entre os pontos (informativo). Contratos gerados antes seguem com traçado sorteado. Regerar os dados: `tools/places/build_lines.py` (`plans/linhas-reais-osm.md`).

**King Air e outros bimotores ou turboélices**
- B-49/B-50: King Air sem alerta de torque no táxi e com alerta de trem baixado acima da Vle (detalhe no BACKLOG).
- B-32: pane no motor 2: cai só o 2; fogo no 2 apaga cortando o combustível do 2; reparo no Hangar libera o 2. Os comandos dos motores 2 a 4 nunca foram vistos agindo no simulador.
- B-30: ave ou bronzina: só um motor cai no Hangar. B-29: DA62, partida dos dois motores: velas dos motores 1 e 2 com a mesma perda.
- B-9: turboélice (C208, TBM...) tocando com ~8–10° de inclinação não gera inspeção de ponta de asa.

**Motor, pneus e peças**
- B-31: peça gasta que quebrar em voo: o alerta fala da própria peça; aviônico ou porta quebrada não derruba o elétrico nem vira trinca.
- B-27: SR22/Bonanza em voo normal sem inspeção de RPM ou CHT; gravar com o REC para medir `nw-overstress-rate-39` (os degraus vieram só do C152).
- B-28: pneu que furar ou murchar aparece sozinho como quebrado no Hangar; os outros mantêm a saúde.
- B-22/B-23: C152, menos de 10 s simulados acima de ~2754 RPM não gera inspeção; pneu abaixo de 10 % fura em poucos pousos.
- B-14: com tempo bom e mais de 25 °C, motor reduzido em descida sem carb heat não forma gelo no carburador.
- B-16: comprar um usado e voar; nenhuma peça sobe ao ativar o monitoramento.

**Pouso, posição e combustível**
- B-6: voo com toque e arremetida: resumo do blackbox e tela de logs com o pouso final; pior toque na dica do cartão TOUCHDOWN.
- B-11: voo com a leitura rápida parada: a linha `TOQUE_1HZ` do blackbox traz "inclinação X°, nariz Y°" plausíveis.
- SLEW (18/12): no pátio, antes de decolar e depois de pousar, ajustar a posição com slew (menos de 0,54 NM e 100 ft) sem invalidar; acima disso, fora do aeródromo ou em voo, "VOO INVALIDADO" com o motivo. Evento `SLEW` no blackbox.
- Com C172 no MSFS e C152 no Hangar, o W&B mostra MTOW 1.670 e nenhum aviso de sobrepeso.
- B-19: pelo menu do MSFS, abastecer antes de soltar o freio (cancela), numa escala de motor ligado (invalida e cancela) e em voo (invalida e segue); conferir o Hangar = a bordo − não pago.
- H-4f: numa escala com o monitoramento desligado, chamar o caminhão pelo menu do MSFS; conferir a despesa "Combustível (caminhão do sim)" = galões × preço do dia e a perna seguinte iniciando sem "COMBUSTÍVEL DIVERGENTE".
- B-33, B-34, B-38 e B-48: ver a coluna "Como conferir" do BACKLOG.

## 3. Itens de 22 a 26/11 (missões e cartão de objetivo)
- Correções de 26/11 (SDCO), ainda sem confirmação: ponto só marca a ±100 ft da faixa; mini-mapa do HUD com a área antes de iniciar o voo; texto "1.500 a 3.000 ft". Toque e arremetida, contagem de pousos e área de Tatuí conferidos no voo de 26/11.
- Mapa do quadro de missões: ao selecionar uma instrução local (ou SAR, levantamento, paraquedismo), a área/pontos/faixa aparecem como no briefing e o zoom inclui a área.
- Cartão de objetivo (OBJ-CARD-1): abre sozinho ao iniciar o voo, sem tirar o foco do MSFS; arrasta; ✕ esconde; 🎯 no HUD e Ctrl+Alt+O reabrem; itens ficam verdes ao cumprir; some ao terminar o voo. Ver se Ctrl+Alt+O colide com algum comando do MSFS.
- Quadro de linha aérea (hub tier 1–2): destinos que são rota real aparecem com mais frequência e trazem a nota "Rota regular com demanda consolidada.". Se tiver a base do Little Navmap, regerar com `python tools/places/build_routes.py --cache <pasta> --lnm <base>`.
- Quadro de origem agro/fazenda: nota "Época de plantio/colheita da safra." ou "Entressafra: ..." na descrição de `insumos_agro`, coerente com a data do relógio de carreira (sul: set–dez plantio, jan–abr colheita, mai–ago entressafra).
- Quadro: linha "Prazo: ..." acima da carga (vermelha em missão médica/urgente; some em voo local) e se o limite bate com o bônus no fim do voo. Linha "Carga: ..." no pré-despacho (âmbar se perigosa), títulos longos de carga, mensagem "Carga Perigosa" ao aceitar `carga_dgr`/`combustivel_tambor` junto com contrato de passageiros.
- Instrução local saindo de SDCO/SBKP/SBMT com a área real do DECEA (nome no texto, ponto e faixa); coluna `nav-heading-true` e vento no CSV do REC; contrato cumprido passando na faixa; linha "CONTRATO" do HUD (texto, quebra de linha, atualização); distâncias sorteadas do cheque e do paraquedismo.
- Tipos novos da E2C-2: linha do HUD de cada modo, marcadores no mapa (SAR sem o alvo), conclusão e motivo de falha. Atenção ao teto "acima do solo" em terreno mais alto que a origem (é relativo à elevação da origem).
- Do teste anterior (C152, SBJS): triângulo VFR com toque e arremetida, escalas com motor ligado, STOL, cheque e translado (fase 2) e o quadro de SDCO/SBTF/PABE × SBFI/SBPS ainda não testados. Pneus caindo 4 % num pouso de 41 fpm com través real: conferir a calibração se repetir.
- Para STOL, cheque, translado e os tipos da E2C-2 (fase 2–3), o usuário decide se libera a fase no banco; cheque e translado pedem ainda um aeroporto tier 1–3. Falta medir o percentual do destino preferido de saúde com peso 100.

## 4. Testes de 22/11 sem registro de conferência
Do roteiro `TESTES-PC-2026-11-22.md` (apagado; completo no git). Não se sabe quais já foram vistos.
- Telas: fase/nível, quadro com "≈ XP" e fases bloqueadas, ícones de peça no Hangar sem %, serviço Normal/Expresso com "Na oficina" (fechando o app no meio), combustível no briefing, mapinha do HUD com a partida, processo encerra ao fechar.
- Voo normal: "TOQUE" do blackbox × REC, sem combustível cobrado no fim, detalhamento do XP, diário.
- Abusos: TGL a menos, pouso > 400 fpm, partida com faróis ligados, táxi rápido em curva, frenagem forte, derrapagem, estol, pausa e aceleração de tempo, crash no diário.
- Fase 2 (fotografia, paraquedistas), panorâmico incompleto, partida de turbina e regras elétricas; locais reais no briefing, área de instrução e Boituva.
