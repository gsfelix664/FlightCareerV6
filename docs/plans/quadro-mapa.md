# Plano — Quadro de missões centrado no mapa (2026-11-29)

**Pedido do usuário (2026-11-29):** a tela do quadro passa a ser o mapa, como a carreira nativa do MSFS 2024. As missões aparecem no mapa para o piloto escolher; a caixa da direita mostra os dados da missão (o que hoje fica na tabela) e o pré-despacho operacional atual; a tabela atual abre numa janela à parte. Ao passar o mouse numa missão do mapa aparece um cartão com tipo de voo, texto de RP, avião ativo, tempo estimado, origem, destino e METAR. O piloto adiciona uma ou mais missões e segue para o briefing. No briefing, que já está bom, entra o texto de RP com avião ativo, origem, duração, passageiros + piloto e carga/bagagem (como o "Informação" da carreira nativa).

## 1. O que já existe (levantamento do Claude, 2026-11-29)

- `FlightMapControl` já desenha as missões do quadro (`MissionsSource`), agrupa pinos a menos de 45 px (bolha "[ n ]", clique aproxima) e seleciona a missão no clique (`SelectedMission` em duas vias). O pino mostra só o ICAO do destino; o tooltip é texto simples.
- O pino fica sempre no destino (`GetMissionCoords` → `DestLat/DestLon`). **Missões locais** (panorâmico, instrução, TGL, SAE, paraquedismo, trabalho aéreo) caem todas em cima da origem e somem num só grupo.
- Seleção em lote já existe (`IsSelectedForBatch`, `SelectedBatchCount`, `AcceptSelectedMissionsCommand`, texto "ACEITAR n CONTRATOS & INICIAR BRIEFING").
- Painel direito hoje: mapa pequeno, pré-despacho (origem → destino, ETE, consumo, distância, prazo, carga), situação operacional (chips de carga/pax, pista mínima, categoria, VFR/IFR, `Description`), METAR do destino e botão de aceitar.
- `Mission` tem `PassengerCount`, `LuggageWeightLbs`, `CargoWeightLbs`, `CargoName`, `Description` (o texto narrativo de `mission_texts.json`). O briefing já mostra `Description` por perna e o manifesto total; o avião ativo aparece em "AERONAVE DESIGNADA".
- Os textos de RP no estilo MSFS (pessoa, motivo, lugar) são o plano futuro de `missoes-locais-rp.md` § 6. **Este plano só cuida de onde o texto aparece**; até lá aparece o `Description` atual.

## 2. Proposta de layout (Claude; decisões do usuário na § 4)

```
┌──────────────────────────────────────────────┬──────────────────────┐
│ [Filtros ▾] [Raio] [Carga compatível] [LISTA]│  MISSÃO SELECIONADA  │
│                                              │  tipo · título       │
│                  MAPA (≈ 70 %)               │  texto de RP         │
│   pinos por tipo, cor por estado             │  destino, operação,  │
│   hover → cartão; clique → seleciona         │  carga/pax, dist,    │
│                                              │  rumo, ETE, pista,   │
│                                              │  METAR, prazo, XP, $ │
│                                              │  [+ ADICIONAR AO VOO]│
│                                              ├──────────────────────┤
│                                              │  PRÉ-DESPACHO (lote) │
│                                              │  missões adicionadas │
│                                              │  ETE/consumo/peso    │
│                                              │  [SEGUIR P/ BRIEFING]│
└──────────────────────────────────────────────┴──────────────────────┘
```

- **Mapa grande** à esquerda; filtros viram uma barra compacta sobre o mapa (como o painel "Filtros" nativo, recolhível).
- **Painel direito** (≈ 30 %, largura mínima ~380 px) em duas partes: (a) a missão selecionada, com todos os campos da tabela atual (destino, operação, carga/pax, distância, rumo, ETE, pista mínima, METAR, expiração, XP, pagamento) + o texto de RP + botão "Adicionar ao voo"/"Remover"; (b) o pré-despacho operacional atual, somando as missões adicionadas, com a lista delas (remover com ×) e o botão "Seguir para o briefing".
- **Botão LISTA** abre a tabela atual (o mesmo `DataGrid`, mesmas colunas e ordenação) numa gaveta sobre o mapa (decisão § 4), ligada às mesmas coleções do `MainViewModel`: selecionar na lista seleciona no mapa, e a caixa de lote é a mesma.
- **Pinos:** ícone por grupo de operação (instrução, turismo/panorâmico, táxi aéreo/pax, carga, trabalho aéreo/SAE, translado), cor por estado: disponível, selecionado, adicionado ao voo (bloqueadas não aparecem, § 4). O ICAO continua como rótulo.
- **Posição de missão local:** o pino vai para o ponto de interesse do contrato (1º waypoint do sobrevoo, centro da área de instrução/SAE/trabalho aéreo, zona de salto), extraído por `MissionCoordinates`/`ContractMarkerBuilder` que já existem; sem ponto, fica deslocado em leque ao redor da origem para não sumir no grupo.
- **Cartão de hover** (Popup do WPF, não ToolTip de texto): tipo de voo + título, dificuldade/fase, texto de RP (3 linhas, reticências), avião ativo (prefixo + modelo), ETE, origem → destino com hora de jogo prevista de saída/chegada, categoria METAR (VFR/MVFR/IFR) de origem e destino com vento. Hover numa bolha de grupo mostra a lista curta das missões dela.
- **Clique** seleciona e desenha a linha do contrato (já existe); **duplo clique** ou botão no cartão adiciona ao voo.

## 3. Briefing — cartão "Informação" por missão

No topo de cada missão do briefing (ou num cartão fixo quando houver uma missão só): tipo + título, texto de RP completo e "Detalhes": avião ativo (prefixo, modelo), origem (ICAO + nome), destino, duração estimada, **passageiros + piloto** (ex.: "2 passageiros + piloto"), carga e bagagem em lb (com o nome da carga quando houver) e prazo. O resto do briefing não muda.

## 4. Decisões do usuário (2026-11-29)

**Regra geral: só reorganizar o design.** Nenhuma informação que o quadro mostra hoje pode sumir (cabeçalho, contadores, filtros, raio, carga compatível, translado/ferry, todas as colunas da tabela, todo o pré-despacho e a situação operacional, METAR, avisos de sobrepeso, prazo e carga perigosa). A única exceção são as missões bloqueadas, que deixam de aparecer. A spec de cada etapa traz o inventário dos campos atuais e o revisor confere um por um.

1. **Tabela numa gaveta** deslizante sobre o mapa (não janela separada), aberta pelo botão LISTA.
2. **Um ícone de pino por grupo de operação** (os 6 grupos da § 2).
3. **Missão bloqueada não aparece** (nem no mapa nem na gaveta), como na carreira nativa, que só mostra o que o nível do piloto libera. A spec confere quais critérios o quadro usa hoje para bloquear.
4. **Duplo clique no pino adiciona ao voo**; o botão no painel continua.
5. **Missão local sem ponto próprio** fica em leque ao redor da origem (recomendação do Claude aceita).
7. **Leque radial no clique (2026-11-29, após teste na tela):** a lista em menu ficou feia; missões no mesmo ponto (locais na origem) abrem em leque radial ao clicar na bolha do aeroporto, com tipo e título em cada pino; o centro (×) ou um clique no mapa fecha. Substitui o leque fixo da decisão 5. Já implementado (`MissionPinFan`, fix `81efcdd`); a QUADRO-MAPA-2 mantém e aplica o visual de grupo/estado.
6. **Texto de RP:** usar o `Description` atual no novo design; depois só se troca o texto (`missoes-locais-rp.md` § 6).
8. **Mapa limpo (2026-11-29, novo pedido com protótipo HTML de referência, "não precisa ficar igual"):** um marcador por aeródromo de destino, só com o ICAO e o número de missões para ele; sem hover no aeródromo; o clique abre o anel radial com no máximo 6 missões, as demais paginadas; hover só no pino da missão (tipo, pagamento, distância); sem linha tracejada de missão local. Substitui, no mapa, o visual de pinos/leque/hover/modal da QUADRO-MAPA-2 e as decisões 5 e 7.
9. **Escolhas do Claude na spec QUADRO-MAPA-4 (o usuário confere na tela):** agrupar pelo `DestinationICAO` literal (missões locais e de ida e volta no marcador da origem, em âmbar; a área do contrato só aparece ao selecionar); pino só com ícone da fonte do Windows e uma cor por significado (ciano destino, âmbar sai e volta, verde no voo, borda branca selecionada); clique na missão só seleciona (o modal sai, o painel direito basta); foco com os outros marcadores a 35 %; nome do aeródromo acima do anel; sem raios tracejados; ordem por pagamento; paginação "‹ n/N ›" com a roda do mouse em vez de popover.
   *Itens 8 e 9 abandonados pelo usuário no mesmo dia (QUADRO-MAPA-4 parada antes de terminar); valem os itens 10 e 11.*
10. **Quadro em 3 colunas (2026-11-29, protótipo "AeroDispatch EFB" como referência, "não precisa ficar igual"):** lista de contratos em cartões | mapa radar | missão selecionada e lote. O menu principal do app continua à esquerda; o mapa no centro é a coluna mais larga. Mapa limpo (pontos com ICAO, linhas finas, rota selecionada em destaque) e clique no aeródromo filtra a lista. Substitui a decisão 1 (gaveta LISTA) e o mapa como área principal do pedido original; a regra geral de não perder informação continua.
11. **Escolhas do Claude nas specs QUADRO-MAPA-5A/5B (o usuário confere na tela):** colunas laterais fixas (lista 320 px, painel 380 px) e mapa com o resto; números do banner no cabeçalho da lista; "Ordenar por" no lugar da ordenação por coluna (padrão: maior pagamento); barra da missão selecionada sobre o mapa; o mapa e o lote usam todos os filtros menos o do aeródromo (clicar num aeródromo não tira missões do lote); rótulos sobrepostos escondidos por prioridade; uma linha por destino; lote em verde contínuo.
12. **Mapa e dados do protótipo (2026-11-29, complemento do usuário):** sem o radial (spiderfy); os pontos de destino continuam com o ICAO; clicar num ponto mostra só as missões **com destino, escala ou bate e volta** naquele aeródromo (escala também vira ponto no mapa); manter todas as informações atuais e incluir as que o protótipo tem e o quadro não. Escolhas do Claude: entram alcance da aeronave (círculo), QNH e vento da origem, anel de METAR IFR/MVFR nos destinos (no lugar das "células de tempo"), código do contrato, cartões de origem/destino com elevação e pista, METAR bruto, aeronave ativa com capacidade/alcance, peso e balanceamento, combustível com reserva de 45 min, demonstrativo estimado (manutenção não estimada, vem do desgaste) e avisos de despacho que **não bloqueiam** o aceite. Ficam de fora (sem dado ou não se aplica): contratante, reputação, seletor de aeronave no quadro, saldo/XP (já no menu lateral), manifesto/OFP, "atualizar quadro", "saindo de <base>", waypoint com nome.
13. **Ajustes depois da conferência na tela (2026-11-29):** o usuário aprovou o visual ("ficou bom"); colunas laterais mais largas (lista 380 → 460 px, painel 440 px, mapa com mínimo de 260 px); barra de rolagem fina e escura no quadro; divisores arrastáveis entre as colunas; zoom e centralização automáticos **só ao abrir o quadro**, centrados na origem e mostrando os destinos (clique em aeródromo, seleção e filtro não mexem na câmera). Spec QUADRO-MAPA-5D.

## 5. Execução

| ID | Escopo | Quem |
|---|---|---|
| QUADRO-MAPA-1 | `MissionsView` em mapa + painel direito + gaveta LISTA reaproveitando o `DataGrid`; lote no painel | Gemini (spec detalhada; `MainViewModel` é arquivo quente) |
| QUADRO-MAPA-2 | `FlightMapControl`: ponto da missão local, ícone/cor por estado, cartão de hover, hover de grupo; lógica de posição/grupo em classe testável fora da UI | Gemini |
| QUADRO-MAPA-3 | Briefing: cartão "Informação" (`BriefingView`/`BriefingViewModel`, arquivo quente) | Gemini |
| ~~QUADRO-MAPA-4~~ | Abandonada (2026-11-29): marcador por aeródromo com anel paginado (decisões 8 e 9) | — |
| QUADRO-MAPA-5A | 3 colunas: lista de cartões, ordenação, sem gaveta (decisões 10 e 11); spec `docs/agents/specs/spec-QUADRO-MAPA-5A.md`, branch `feat/quadro-mapa-5a` saindo do `feat/quadro-mapa-2` | Gemini |
| QUADRO-MAPA-5B | Dados de despacho do protótipo (decisão 12); spec `docs/agents/specs/spec-QUADRO-MAPA-5B.md`, branch `feat/quadro-mapa-5b` saindo do `feat/quadro-mapa-5a` | Gemini |
| QUADRO-MAPA-5C | Mapa radar, filtro por destino/escala/bate e volta, alcance, QNH, anel de METAR; spec `docs/agents/specs/spec-QUADRO-MAPA-5C.md`, branch `feat/quadro-mapa-5c` saindo do `feat/quadro-mapa-5b` | Gemini |
| QUADRO-MAPA-5D | Rolagem, divisores, lista 460 px e enquadramento inicial na origem (decisão 13); spec `docs/agents/specs/spec-QUADRO-MAPA-5D.md`, branch `feat/quadro-mapa-5d` saindo do `feat/quadro-mapa-5c` | Gemini |
| QUADRO-LIMPEZA | Depois de o visual ser aprovado: apagar `MissionPinLayout` (o que ficou sem uso), `MissionPinFan` e testes | Gemini |
| — | Textos de RP no estilo MSFS | `missoes-locais-rp.md` § 6 (independente) |

**Specs escritas (Claude, 2026-11-29):** `docs/agents/specs/spec-QUADRO-MAPA-1.md`, `-2.md`, `-3.md`. Ordem: 1 antes de 2 (a 2 usa dados e o comando de lote que a 1 cria); a 3 é independente. Escolhas do Claude nas specs: "bloqueada" = fase exigida acima da do piloto (único critério do quadro hoje; sobrepeso e carga perigosa continuam visíveis); lote continua sendo o marcado dentro dos filtros; grupos de pino por `SubId`/`board` (médica conta como passageiros); o cartão mostra o METAR da origem (já buscado, não era guardado) e a hora da carreira.

Critério comum: build e testes passando; nada de regra de negócio no code-behind; teste da posição de missão local e do texto "n passageiros + piloto". Visual só se confere na tela (usuário).
