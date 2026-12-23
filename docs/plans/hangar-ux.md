# Plano — UX do Hangar (HANGAR-UX)

**Pedido do usuário (2026-12-21):** spec de melhoria de UX da tela do Hangar, com padrões modernos e elegantes; analisar as funções e definir o layout mais intuitivo e fácil de entender para o usuário final.
**Estado:** opção A escolhida pelo usuário em 2026-12-22 (§ 6); spec em `docs/reviews/HANGAR-UX-spec.md`. **Implementada em 2026-12-23** (HANGAR-UX-1 a 3; revisões em `docs/reviews/`); falta conferir no app.
Imagem da tela atual: `referencias/hangar-ux/tela-atual-20261221.png` (só no PC de casa, fora do git).

## 1. O que a tela faz hoje (`HangarView.xaml`, 3 colunas)

| Área | Funções |
|---|---|
| Esquerda: frota | Escolher avião; chips Prontas, Manut./AOG e Saldo; pátio, horas, combustível e seguro no cartão; atalho do Mercado |
| Centro: cartão técnico | Dados do avião; Translado; Definir para despacho; status; última checagem; reparar tudo; panes abertas (reparar ou inspecionar cada uma) |
| Centro: diagrama | 6 zonas clicáveis (Asas, Cauda, Fuselagem, Cabine, Trem, Motor) com contagem ou "?" |
| Centro: ao lado do diagrama | Revisões (walkaround grátis, óleo, anual, ignição, TBO) **ou** peças da zona: inspecionar, trocar, reparar a zona, peças boas recolhidas |
| Direita | Abastecimento, seguro (3 planos), custo por hora, configuração da cabine (só conversível) |
| Sobreposições | Perda total (acionar seguro ou descartar); hangar vazio |

Código: `HangarViewModel` (comandos), `PilotAircraftWrapper` (textos e preços), `HangarZoneViewModel`, `ComponentRowViewModel`, `Controls/AircraftDiagram`, `Controls/HangarZonePanel`, `Domain/Parts/PartHangarView`, `PartInspectionScope`.

## 2. Regras que o layout precisa respeitar

- A saúde real da peça é oculta até uma inspeção; a tela nunca pode revelá-la antes (`KnownHealth`, não `Health`).
- Quem revela o quê (`PartInspectionScope`): walkaround = peças visíveis por fora; troca de óleo = motor e óleo; anual = avião inteiro.
- Só a anual vencida e itens NO-GO impedem o voo. Vida vencida da peça é informativa.
- Avisos, confirmações e fontes: `AGENTS.md` § 5. Preço final (com dificuldade) no botão.
- Decisões anteriores a ler antes de propor mudança: `hangar-efb.md` §§ 2, 3, 5, 6 e 8 (o usuário aprovou o estilo EFB, o diagrama e as peças ao lado do avião; se a proposta mexer nisso, perguntar).

## 3. Problemas encontrados

1. **Status contraditório (visto na tela):** "PRONTA PARA VOO · Todos os componentes dentro dos limites" acima de "Incerta — faça uma inspeção", com zonas em "?", um pneu em Atenção e peças vencidas. O primeiro texto é fixo (`ComponentMaintenance`).
2. **Botão "Inspecionar" engana (dúvida do usuário):** fica na linha da peça, mas abre walkaround, troca de óleo ou a anual do avião inteiro (a partir de US$ 625). Só a dica do mouse avisa. O usuário ainda não decidiu se quer trocar o rótulo isoladamente.
3. **Duas escalas na mesma linha (dúvida do usuário):** os ciclos foram corrigidos (UI-CICLOS: "125 pousos · limite 60 (vencido)"), mas a vida em horas, o óleo, a ignição e o TBO ainda misturam "vida real" com horas do jogo (`PartInspectionFlags.LifeNote`, `PartHangarView.GroupLifeInfo`).
4. **"Vencido" sem consequência explicada:** o texto não diz se impede o voo ou qual é o risco.
5. **Revisões somem ao abrir uma zona:** os dois painéis dividem o mesmo espaço, e o serviço que resolve o "?" fica escondido.
6. **"?" em quase todas as zonas** não diz o que fazer nem qual serviço resolve mais por menos.
7. **Muita coisa com o mesmo peso:** manutenção, combustível, seguro e custos na mesma tela, com siglas (AOG, FOB, TTAF, DOC, MRO, TBO, ATA) sem explicação.

## 4. Ponto de partida para a spec (hipóteses do Claude, a validar)

A tela deve responder, nesta ordem: **posso voar? o que precisa de atenção? o que faço agora e quanto custa?**
- Um status só, com motivo e uma ação principal recomendada.
- Lista única "O que fazer", por prioridade (impede o voo, recomendado, pode esperar), somando panes, peças e revisões.
- Botão com o nome do serviço, o alcance e o preço (ex.: "Inspeção anual · avião inteiro · US$ 625").
- Detalhe sob demanda: dados técnicos e peças boas recolhidos; siglas por extenso ou com dica.
- Diagrama como navegação, sem esconder as revisões.
- Combustível, seguro e custos em abas ou seções secundárias.

## 5. O que a sessão da spec entrega

1. Avaliar a tela inteira (não só a imagem) nos estados: tudo certo, incerta, com pane NO-GO, perda total, sem peças (modo clássico), bimotor/jato e hangar vazio.
2. Pesquisar referências de UX (EFBs, painéis de manutenção, jogos de gestão) e propor 2 opções de layout com uma recomendada, em protótipo visual para o usuário escolher.
3. Após a escolha: spec em `docs/agents/MODELO-SPEC.md`, dividida em tarefas pequenas para o Gemini, com textos exatos, estados, tamanhos (1140 a 2560 px de largura), o que não tocar e critérios de aceite.
4. Não implementar, nem mudar regras de desgaste, preço ou inspeção.

## 6. Decisões
- **2026-12-22 (usuário): layout A, "uma tela só"**, entre dois protótipos (o B separava tudo em abas por tarefa). Mantém as 3 colunas, o diagrama e as peças ao lado do avião. No topo, um status único (pode voar, com ressalvas, não pode voar), o motivo e a ação recomendada com preço; depois a lista "O que fazer" por prioridade; revisões sempre visíveis numa faixa abaixo do diagrama; seguro e custos recolhíveis à direita.
- **2026-12-22 (usuário): só horas do jogo** nas revisões e na vida das peças; o equivalente da vida real fica na dica do mouse (mesmo critério dos pousos, UI-CICLOS).
- Consequências na spec (Claude, a confirmar no uso):
  - seguro vencido entra em "não pode voar" (o voo já era bloqueado, mas o status não dizia);
  - peça importante sem inspeção recente gera "com ressalvas"; a certeza ("45 de 59 peças com estado conhecido") aparece separada da situação;
  - o botão "Inspecionar" da peça sai: a área mostra um botão por serviço, com nome, alcance e preço;
  - "Prontas" e "Manut./AOG" viram "Podem voar" e "Paradas".
