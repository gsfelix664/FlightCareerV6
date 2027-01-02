# Testes pendentes (só no app)

Lido sob demanda, só quando houver teste. Tudo que precisa do simulador está em `TESTES-MSFS.md`.
Cada linha traz o ID e o que deve ser visto; o detalhe técnico está na mesma linha do `docs/BACKLOG.md` ("Feito — conferir no voo").
Conferiu? Apague a linha aqui e no BACKLOG. Deu errado? Abra um `B-n` no BACKLOG.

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
- SEGURO-FRAUDE (30/12): Seguro mostra "Histórico: 3 acidentes nas últimas 100 h voadas (+150 % no prêmio, +30 pontos na franquia)", os 3 planos já com o agravo e franquia de 35 % no Padrão e 32 % no Total; "Valor segurado" do PP-XIX ≈ US$ 171.983 (preço pago). Avião destruído não aparece na aba de venda do Mercado.

**Mercado**
- MERCADO-TIER (23/12): nos anúncios NPC novos, ~25 % em Tier 1, ~35 % em Tier 2 e ~40 % em Tier 3; os que já tinham aeroporto não mudam.
- MERCADO-REGIAO (23/12): na 1ª abertura os anúncios NPC são refeitos (~146, com base no Brasil ~40 % no Brasil, ~40 % na América do Sul e ~20 % no resto do mundo) e os do piloto ficam; filtro `REGIÃO` (todos, `SÓ BRASIL`, `MEU CONTINENTE`) junto com categoria e busca; mudar a posição atual do piloto não altera a preferência; CAP-4 continua só no Brasil.
- MERCADO-MUNDO (23/12): anúncios em vários países, com cidade no cartão e aeroporto e distância na ficha; busca por cidade, país ou ICAO e ordem "MAIS PRÓXIMAS"; o avião comprado fica no aeroporto do anúncio. Hangar › `Matrícula`: troca por uma sorteada do país onde o avião está; recusa se a atual já for de lá. O diálogo mostra a taxa (C152 US$ 560), que sai do saldo e aparece no extrato como "Certificação" (MATRICULA-TAXA).
- UI-MERCADO (23/12): imagem maior e ficha da aeronave inteiras também em janela estreita.
- B-36: fechar por algumas horas e abrir: anúncios mudam aos poucos, cerca de 80 a 115 ativos, saldo certo se o avião do piloto foi vendido.
- B-35/B-39: usados antigos bem mais baratos; venda com "Ano 1980" no C152, "Ano 2012" no King Air e "DESCONTO (20%)"; no Hangar, "Valor segurado" do King Air ≈ US$ 3,83 milhões (valor no estado atual, desde 30/12).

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
- HUD-UNICO (02/01): fechar o HUD no modo Tablet e reabrir (também depois de fechar o app): volta no Tablet. Clicar duas vezes em abrir o HUD não cria uma segunda janela.
- DADOS-AVIOES (23/12): King Air no briefing com MAX FUEL 3.611 lbs e 670 lbs/h; o peso planejado do combustível sobe ~12 % nos aviões a querosene.
- UI-CARREIRA: cartão lateral com anel de nível e requisitos da próxima fase; clicar na fase abre o painel em modal (fecha com X, Esc ou clique fora); homologar cobra a taxa uma vez e passa à fase seguinte; o cartão segue certo depois de alguns minutos no quadro (recarga de 60 s).
- TRANSLADO-ORIGEM (23/12): no Hangar, selecionar um avião não ativo em outro país e clicar em "Translado": a origem é o pátio dele; voar o torna ativo e o imediato não move o piloto. Botão "Tornar ativa" / "✓ Ativa".
- UI-AVISOS (21/12): descartar contrato pede uma confirmação e mostra aviso no canto que some sozinho; idem Hangar, Mercado e translado.
- TRANSLADO-BOTOES (23/12): no translado, botões apagados sem destino e acesos com destino válido; as três parcelas da Opção 2 somam o total.
- TRANSLADO-ALCANCE (28/12): destino distante mostra "Além do alcance" com o número de escalas e os botões seguem acesos; destino perto não mostra nada; a Opção 2 mostra as três linhas finais.
- Layout (18/12): Seleção de Piloto com a lixeira inteira; Novo Piloto com INICIAR CARREIRA visível e lista de dificuldade escura; lista de ordenação do quadro igual a antes.
- B-43: circuito em menos de 13,5 min sem "Prazo Cumprido" no resumo do XP.

**Itens de 22 a 26/11, sem registro de conferência**
- Mapa do quadro: ao selecionar instrução local, SAR, levantamento ou paraquedismo, a área, os pontos e a faixa aparecem como no briefing e o zoom inclui a área.
- Linha aérea (hub tier 1–2): destinos de rota real aparecem mais e trazem "Rota regular com demanda consolidada.". Com a base do Little Navmap, regerar: `python tools/places/build_routes.py --cache <pasta> --lnm <base>` (ver B-51 antes).
- Origem agro: `insumos_agro` com "Época de plantio/colheita da safra." ou "Entressafra: ...", coerente com o relógio de carreira (sul: set–dez plantio, jan–abr colheita, mai–ago entressafra).
- Quadro: "Prazo: ..." acima da carga (vermelha em missão médica ou urgente; some em voo local) e igual ao bônus no fim do voo; "Carga: ..." no pré-despacho (âmbar se perigosa); títulos longos; "Carga Perigosa" ao aceitar `carga_dgr` ou `combustivel_tambor` junto com passageiros.
- Quadros de SDCO, SBTF e PABE comparados com SBFI e SBPS; falta medir o percentual do destino preferido de saúde com peso 100.
- STOL, cheque, translado e os tipos da E2C-2 são de fase 2 ou 3: o usuário decide se libera a fase no banco; cheque e translado pedem ainda um aeroporto tier 1–3.
- Telas: fase e nível, quadro com "≈ XP" e fases bloqueadas, ícones de peça no Hangar sem %, serviço Normal/Expresso com "Na oficina" (fechando o app no meio), combustível no briefing.
- Diálogos: Enter = Sim, Esc = Não. Anual feita libera o NO-GO. "Reparar tudo", áreas Trem e Motor em bimotor, A320 e 747.
- Mercado, mapa e briefing: filtros JATO e TURBOÉLICE, "Destino final", linha magenta, tracejada não presa.
