# Plano — Briefing no estilo EFB (2026-11-29)

**Pedido do usuário (2026-11-29):** refazer a tela de briefing seguindo o protótipo `flightcareer_efb_briefing_despacho_pr_voo.html` (Área de Trabalho do PC de casa; não está no repositório), com as alterações da § 2. A próxima sessão escreve a spec (ID sugerido **BRIEF-EFB**, dividida em partes se passar de ~300 linhas de diff) a partir deste plano; o Gemini implementa. `BriefingViewModel.cs` é arquivo quente (spec com passo a passo e revisão linha a linha).

## 1. O protótipo (seções, para a spec citar)
Layout em 3 colunas assimétricas (25 % | 45 % | 30 %) + rodapé fixo. Funções JS de referência entre parênteses.
- **Esquerda:** (A) *Contratos Aceitos (n)* em cartões (`renderContractsList`): linha 1 `#id` + selo do tipo + "Descartar ✕"; linha 2, caixa com `ORIGEM ➔ DESTINO` (origem em âmbar, destino em branco) e o peso em lbs à direita; linha 3, descrição da carga e o pagamento em verde. (B) *Roteiro Multi-Leg* (`renderMultiLegTimeline`): total de NM no cabeçalho; por perna, selo `LEG n` (ciano quando selecionada), rota, `NM • ~ETE`, caixa com "↓ Desembarque …", "↑ Embarque …" e "Payload na etapa: X lbs (n PAX)"; nó final "Destino final" com a descarga. Clicar na perna a seleciona (`selectLeg`).
- **Centro:** *Mapa tático* (`renderTacticalMap`) com as pernas e rotas planejadas, perna selecionada em destaque, HUD da perna no canto e anel de alcance; abaixo, *Meteorologia & pista* (`renderMetarAndRunways`), cartões de origem e destino da perna selecionada lado a lado (METAR cru, decodificado, QNH, análise de pista e vento cruzado).
- **Direita:** *Weight & Balance* (`renderWeightAndBalance`): selo do status do MTOW, peso de decolagem com %, barra empilhada OEW / payload / combustível com legenda, alerta de excesso de MTOW; *Telemetria / checagem* (`renderGatekeeper`): contador "n / 4 OK" e uma linha por item com ícone ✓ verde, ! âmbar ou ✕ vermelho, título e detalhe.
- **Rodapé:** bruto, despesas, líquido e XP (`renderFooter`) e o botão "Iniciar monitoramento de voo", bloqueado com o motivo enquanto falta algum item.
- **Topo:** perfil do piloto, aeronave designada com specs e uma faixa "sandbox" para simular os estados do SimConnect (só demonstração).

## 2. Decisões do usuário (2026-11-29)
1. **Contratos aceitos:** usar o layout de cartão do protótipo, com o **tipo de voo, origem e destino (no layout proposto), peso e pagamento**.
2. **Painel multi-leg** de baixo: como no protótipo ("está muito bom").
3. **Mapa menor**, mostrando as pernas e as rotas planejadas: como no protótipo.
4. **Meteorologia e pista:** pode ser **menor na vertical**, deixando o quadro do mapa mais "quadrado".
5. **Weight & Balance:** usar o layout novo, **sem** a parte de abastecer com o slider e os atalhos de combustível (o abastecimento continua na tela do Hangar).
6. **Telemetria com os "✓" verdes:** manter o estilo do protótipo. Itens que o usuário quer: **SimConnect ligado** (já existe na tela principal); **modelo do avião** (se o carregado no simulador é o selecionado); **gate / pátio com o nome do aeródromo** (verde quando ok); **peso em amarelo quando divergente**.
7. **Não usar o termo "sandbox MSFS"** e não ter a faixa de simulação de estados; as informações vêm do SimConnect real.
8. **Botões:** sem "Sincronizar peso e combustível" e sem "Voltar ao quadro". Fica **só "Iniciar monitoramento de voo"**.

## 3. O que já existe no briefing (`BriefingView.xaml`, 552 linhas; `BriefingViewModel.cs`, 976 linhas)
- Cabeçalho tático: indicador do voo e rota multi-leg, resumo de distância e ETE totais, botão "Novo voo".
- 3 colunas 30 % | 45 % | 25 %: (1) painel único "plano de voo & manifesto" com pernas e contratos (botão de excluir por perna, texto do contrato, cartão "Informação" da QUADRO-MAPA-3, coordenadas dos pontos, carga e ação na escala) e bloco de W&B (barra de MTOW, assentos, carga e combustível); (2) mapa tático (`FlightMapControl` com pernas e contratos); (3) card da aeronave ativa, *gatekeeper* com comparação plano × simulador em 2 colunas e o botão mestre de liberação.
- Planejamento das pernas: `Domain/Missions/BriefingLegPlanner.cs`; contratos no mapa: `ContractMarkerBuilder`; coordenadas: `MissionCoordinates`; cartão: `MissionInfoCardBuilder`.

## 4. Para a sessão da spec levantar ou perguntar
- Como cada item da § 2.6 é medido hoje no gatekeeper (SimVars e tolerâncias de peso); conferir no SDK, não inventar.
- O que acontece com o que existe e não está no pedido: botão "Novo voo", exclusão por perna × "Descartar ✕" por contrato, coordenadas, cartão "Informação" e texto do contrato (regra geral do quadro: não sumir informação sem o usuário decidir).
- **Perguntar ao usuário:** o rodapé com bruto, despesas, líquido e XP entra? (O pedido só fala do botão.) O topo com perfil e aeronave entra, ou o menu lateral basta?
- Dados do protótipo que podem não existir (OEW por modelo, alcance pelo combustível a bordo, vento cruzado por pista): usar o que o app tem (`AircraftType`, `AircraftWeightSpecs`, pistas do `Airport`) ou deixar de fora, dizendo isso na spec.
- Reaproveitar o padrão visual do quadro novo (QUADRO-MAPA-5A a 5D: cores, cartões, barra de rolagem fina, divisores).

## 5. Decisões da sessão da spec (2026-11-29) — spec em `docs/agents/specs/spec-BRIEF-EFB.md`
1. **Rodapé entra:** bruto, despesas (taxas aeroportuárias; combustível não, pago no Hangar), líquido e XP.
2. **XP no rodapé:** "≈ N XP" (voo normal, mesma conta do quadro) e, menor, "até ≈ M XP" (pouso suave, realismo máximo e no prazo, `XpCalculator.EstimateBest`), com dica sobre o que muda o valor.
3. **Sem a faixa do topo** (perfil e aeronave): o menu lateral basta.
4. **Checagem em 4 itens:** SimConnect, modelo, aeródromo e peso + combustível num só item. O item do peso fica **amarelo quando diverge e bloqueia** o botão.
5. **Só o aeródromo, sem vaga:** o SDK 2024 só tem `ATC ON PARKING SPOT` (sim/não); o nome da vaga exigiria `TAXI_PARKING` (pendência AIRSIM).
6. Seguiram a recomendação do Claude (o usuário não se opôs): o cartão "Informação" e as coordenadas ficam dentro do cartão do contrato; o "✕" por perna sai (era o mesmo comando do "Descartar ✕"); o "Novo voo" sai.
7. **Vento cruzado fica fora:** `Runway` não tem rumo nem designador; a tela mostra o vento do METAR e a pista mais longa.

## 6. Coluna direita no visual da imagem do usuário (2026-11-29, 2º pedido)
**Pedido:** a coluna direita do briefing segue a captura enviada pelo usuário ("Weight & Balance" + "Telemetry gatekeeper", tema escuro azulado, cartões arredondados, barra de acento à esquerda do título, números em mono). Muda o visual e o conteúdo desses dois painéis; estrutura e lógica do resto da spec ficam. Entra na spec BRIEF-EFB (ainda não implementada): § 3.1 itens 1 e 4, § 3.2 item 7 e § 4.1 "Direita".
1. **Sem a faixa superior** da imagem (SimConnect ON / modelo / gate / peso): redundante com o status do SimConnect da tela principal.
2. **W&B só da perna selecionada:** subtítulo "Cálculo para LEG n (ORIG ➔ DEST)"; peso de decolagem, % do MTOW e barra usam os valores da `SelectedLeg`.
3. **Selo do envelope informativo:** verde "DENTRO DO ENVELOPE" / vermelho "ACIMA DO MTOW". **Não bloqueia** o voo (o piloto pode decolar acima do peso; consequência fica com a física e o desgaste).
4. **Barra segmentada** OEW (cinza) | Payload (ciano) | Combustível (âmbar), com a legenda em lbs embaixo.
5. **Bloco de combustível só leitura** (sem slider e sem os botões "Mínimo + 45m / 50 % / Full"; o abastecimento continua no Hangar, § 2.5): combustível **da aeronave ativa no Hangar** em lbs e gal, barra do nível do tanque e 3 números: **autonomia** (galões a bordo ÷ consumo), **alcance estimado** (autonomia × cruzeiro) e **custo do combustível** (ver item 9). Aviso âmbar quando a perna não cabe no alcance com a reserva de 45 min.
6. **Botão de atalho "Hangar"** no bloco de combustível ("Abastecer ou trocar aeronave"), que abre a tela do Hangar (`ShowHangarCommand`).
7. **Checagem em 4 itens** no estilo da imagem (✓ verde, ! âmbar, ✕ vermelho; borda tingida; contador "n / 4 OK"). **O SimConnect não é item** (correção do usuário, 2026-11-29): fica só no status do topo da tela principal; desconectado, os 4 itens ficam pendentes.
   - **Aeronave carregada:** verde quando o modelo do sim bate com o do Hangar, **vermelho** quando diverge; detalhe com o título do sim.
   - **Posição no pátio:** detalhe **só com o ICAO** atual (sem nome do aeródromo).
   - **Payload e PAX:** detalhe separado em **PAX + piloto + carga/bagagem** (planejado) e o total lido do sim; amarelo quando diverge.
   - **Combustível:** item próprio (substitui a junção peso + combustível da § 5.4), planejado × sim; amarelo quando diverge.
8. **Os 4 itens verdes liberam "Iniciar monitoramento"** (payload e combustível amarelos bloqueiam, como na § 5.4).
9. **"Custo comb." = combustível gasto na perna selecionada** × preço na origem (decisão do usuário, 2026-11-29; o combustível a bordo já foi pago no Hangar).
10. Observação: o peso do combustível usa 6,0 lbs/gal fixo (`BriefingViewModel`, ~linha 459), também para Jet-A (≈ 6,7). Fica fora desta tarefa; anotado como pendência.
