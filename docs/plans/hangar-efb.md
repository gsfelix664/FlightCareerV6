# Plano — Hangar no estilo EFB (2026-11-29)

**Pedido do usuário (2026-11-29):** refazer a tela do Hangar seguindo o protótipo `flightcareer_efb_hangar_frota_manuten_o.html` (Área de Trabalho do PC de casa; fora do repositório). O usuário disse que o layout "está perfeito". Spec: spec HANGAR-EFB (histórico no git) (2 partes). O Gemini implementa.

## 1. O protótipo (seções, para a spec citar)
- **Topo:** perfil do piloto e base; chips "Frota própria (n)", "Prontas voo | Manut./AOG" e "Saldo da companhia".
- **Grade 3 | 5 | 4 de 12 colunas (~26 % | 44 % | 30 %):**
  - **Esquerda, "Frota própria (n)"** (`renderFleetList`): cartão por avião. Linha 1: matrícula, selo ATIVA e selo do status. Linha 2: modelo. Linha 3: caixa "Pátio ICAO · TTAF h". Linha 4: FOB em lbs, selo do seguro (ALL-RISK / CASCO+RETA / RETA BÁSICO / SEG. VENCIDO em vermelho) e barra de combustível (vermelha abaixo de 25 %). Embaixo, o botão "+ Adquirir aeronave (mercado de usados)".
  - **Centro, cartão técnico** (`renderCenterInspection`): matrícula, modelo, subtítulo "Pátio · Célula (TTAF) · motor" e o botão "Definir para despacho" / "✓ Ativa no despacho". **Diagrama MRO** (SVG 320×170, silhueta vista de cima com grade, pontos coloridos por categoria, clicáveis). Ao lado, barras "Próx. insp. 100h/anual" e "Óleo & filtros", e 3 botões de serviço (walkaround grátis, óleo, anual) com o aviso "n componentes não inspecionados".
  - **Centro, "Subsistemas & componentes (MRO)"**: legenda de 5 cores (íntegro, desgaste leve, atenção, crítico/AOG, não inspecionado), "Expandir / Recolher todas" e uma sanfona por categoria (ponto da pior cor, pontinhos por peça). Linha por peça (`renderPartRow`): 4 segmentos coloridos, nome, "h / TBO h" e botões "Reparar" e "Overhaul". Peça oculta: "?" cinza e "Não inspecionado".
  - **Direita, "Abastecimento no pátio (FOB)"**: aeródromo, preço local, selo do combustível, tanques LH/RH, total planejado / máximo, controle deslizante, atalhos (+100 lbs, 50 %, cheio, drenar), custo e "Confirmar abastecimento".
  - **Direita, "Seguro aeronáutico & casco"**: valor segurado, selo "ATIVA (n dias)" ou "SEM COBERTURA / VENCIDO", 3 planos selecionáveis (nome, descrição, cobertura do casco, R$/h e R$/mês, selo ATUAL), botão "Alterar / renovar 30 dias ($)" e cartão "Custo operacional estimado / hora" (combustível + MRO + seguro).
  - **Modal do mercado de usados**: classificados com o botão "Comprar".

## 2. Decisões do usuário (2026-11-29)
1. O layout do protótipo "está perfeito"; o desenho do avião com as partes em verde, amarelo e vermelho ficou ótimo; o seguro melhorou.
2. **RETA obrigatório:** sem apólice ativa (nem a básica), o avião **não voa**.
3. **RETA vem ativo na compra da aeronave** (30 dias).
4. **Sem renovação automática** (o usuário mudou de ideia na mesma conversa): o piloto renova quando quiser. Estratégia esperada: o avião com o seguro vencido fica no chão, e o piloto voa com outro avião da frota para juntar dinheiro e pagar o seguro.
5. O usuário pediu **recomendação dos valores** (§ 4).

## 3. Decisões da sessão da spec (recomendações do Claude, confirmadas pelo usuário em 2026-11-29: "pode ficar assim")
1. **3 planos, cobertura só na perda total** (como hoje): Básico (só RETA, 0 % do casco), Padrão (RETA + casco 80 %), Total (RETA + casco 95 %, franquia menor). O "resgate AOG" do protótipo fica fora (não há mecânica de resgate). Dano parcial (pouso duro, excursão de pista) exigiria outra spec.
2. **Prêmio só mensal** (30 dias de carreira). Sem cobrança por hora voada. O cartão "Custo operacional" mostra combustível/h (consumo do `AircraftType` × preço) + retífica/h (custo da retífica ÷ TBO) e o seguro **por mês** ao lado (não inventa horas de referência).
3. **Só "Trocar"** por peça, como hoje (sem "Reparar" parcial, que seria regra nova).
4. **Sem drenagem** de combustível: o combustível pago não volta (o slider continua sem descer abaixo do que há nos tanques). Um tanque só (o app guarda o total, não LH/RH). Atalhos "+10 %", "50 %" e "Cheio".
5. **Sem a faixa do perfil do piloto** (o menu lateral basta, como no briefing). Os chips da frota e o saldo ficam no cabeçalho da coluna da frota.
6. **"+ Adquirir aeronave"** abre a tela do Mercado que já existe (`ShowMarketCommand`), não um modal.
7. **Nada some** (regra do quadro). O que existe e não está no protótipo ganha lugar (tabela na spec § 4.2): panes em aberto, translado, revisão de ignição, retífica (TBO), filtros de peças, "Reparar tudo", cabine conversível, perda total, data da carreira, ficha técnica.
8. **Diagrama:** uma silhueta genérica (a do protótipo) para todos os modelos, com um ponto por grupo da oficina (`HangarComponentGroups`), cor da pior peça. "Não inspecionado" em cinza, como na legenda do protótipo (o ícone do grupo de hoje usa âmbar).
9. **Carreiras salvas:** aeronave sem apólice ativa recebe RETA de 30 dias a partir do relógio de carreira na 1ª abertura (para ninguém ficar com o avião preso sem aviso). O avião inicial do piloto novo também.
10. **Trocar de plano** com a apólice ativa começa 30 dias novos agora, pagando o plano novo inteiro, sem reembolso. Renovar o mesmo plano soma 30 dias à validade (regra de hoje).

## 4. Valores (recomendados pelo Claude e aprovados pelo usuário em 2026-11-29; dólar do jogo, em `insurance_plans.json`)
- **RETA por mês, pela classe econômica** (`AircraftEconomyClass`, A–J; responsabilidade civil não acompanha o preço do avião): A 35 · B 55 · C 65 · D 55 · E 110 · F 220 · G 600 · H 1.200 · I 6.000 · J 12.000. Ordem de grandeza: seguro de responsabilidade real nos EUA (cerca de US$ 400–700/ano num monomotor leve; dezenas de milhares num jato de linha), dividido por 12.
- **Base do casco mudou (usuário, 2026-12-16):** valor de tabela por ano de fabricação, não o preço de catálogo; ver `valor-mercado-seguro.md` (implementado em 2026-12-16).
- **Casco, somado ao RETA:** Padrão 1,5 %/ano do preço de catálogo (÷ 12), cobre 80 %, franquia 5 %. Total 2,5 %/ano (a taxa de hoje), cobre 95 %, franquia 2 %. Mínimo do casco: 50/mês (o `MIN_PREMIUM` de hoje).
- Exemplo (C172SP, classe B, US$ 400 mil): Básico 55 · Padrão 55 + 500 = 555 · Total 55 + 833 = 888 por mês.
- **Rever depois:** `career-stab` / simulador de carreira (o revisor roda) para ver se o custo fixo mensal não quebra a classe A no início.

## 5. Decisões do usuário (2026-11-30) — HANGAR-EFB-3
1. **Cartão da frota com uma barra só:** removida a barra fina de aeronavegabilidade; permanece apenas a barra de combustível (como no protótipo).
2. **Barras de revisão clicáveis (substituindo "Serviços no pátio"):** coluna à direita do diagrama traz o botão Walkaround (grátis), o aviso de peças não inspecionadas e as 4 barras clicáveis (`ÓLEO & FILTROS (CICLO 12H)` com barra crescente de uso em ciano, `INSPEÇÃO ANUAL (CICLO 25H)`, `IGNIÇÃO (CICLO 125H)` só para pistão e `RETÍFICA / TBO ({tbo}H)`), com título + selo (`OK`/`EM DIA`/`ATENÇÃO`/`VENCIDO`), valor + preço em âmbar, barra arredondada e os rótulos longos no ToolTip.
3. **Slider de abastecimento amarelo:** estilo próprio em `HangarView.xaml` com trilho escuro arredondado, preenchimento âmbar (`HgAmber`) e polegar redondo âmbar, mantendo binding, `IsEnabled`, clique no trilho e teclado.
4. **Categorias detalhadas na exibição da oficina (17 categorias, `hangar_categories.json`):** agrupamento apenas visual no Hangar (sem alterar `ComponentKind`, catálogo de peças, desgaste, inspeções nem preços), com exceções por `partId` vencendo o grupo e etiqueta `ATA` quando houver. *(Nota: a destinação de hidráulico, pneumático, pressurização, oxigênio, emergência, fogo, hélice e antenas foi proposta do revisor, a confirmar com o usuário.)*

| id | nome | ata | icon | grupos | partIds (exceções) |
|---|---|---|---|---|---|
| oil | Óleo e filtros | | Oil | Óleo | |
| fuel | Combustível e indução | | Engine | Combustível | engine.carburetor, engine.fuel_injectors, engine.turbocharger, engine.air_intake_filter |
| core | Grupo motopropulsor / núcleo do motor | | Engine | Motor, Hélice | |
| hotsection | Seção quente | | HotSection | Seção quente | |
| ignition | Sistema de ignição | ATA 74 | Ignition | Ignição | hotsection.igniters, hotsection.ignition_exciters |
| electrical | Geração e distribuição elétrica | ATA 24 | Electrical | Elétrico | |
| lights | Iluminação interna e externa | ATA 33 | Electrical | Iluminação | |
| instruments | Instrumentos de voo e pitot-estático / vácuo | | Instruments | Instrumentos | avionics.analog_flight_instruments, avionics.ahrs_irs, avionics.adc, avionics.standby_instruments, emergency.ice_detector |
| avionics | Aviônicos, comunicação e navegação | | Electrical | Aviônicos | fuselage.antennas |
| tires | Pneus e rodas | | Tires | Pneus | gear.wheels_bearings |
| brakes | Sistema de freios | | Brakes | Freios | gear.antiskid_system |
| gear | Amortecedores, direção e estrutura do trem | | LandingGear | Trem | |
| fuselage | Estrutura da fuselagem | ATA 53 | Airframe | Fuselagem | |
| wings | Estrutura das asas e empenagem | ATA 55 / 57 | Airframe | Asa | empennage.stabilizers, empennage.hinges_counterweights |
| controls | Superfícies de comando e acionamento | ATA 27 | Airframe | Empenagem, Hidráulico | airframe.flaps, wing.ailerons, wing.slats, wing.spoilers |
| doors | Portas, janelas e transparências | ATA 52 / 56 | Airframe | | fuselage.doors_seals, fuselage.windshield_windows, fuselage.cargo_doors_latches, emergency.windshield_wipers |
| equipment | Equipamentos de cabine e segurança | ATA 25 / 26 | Airframe | Cabine, Proteção contra Fogo, Emergência, Oxigênio, Pressurização, Pneumático | |

## 6. Decisões do usuário (2026-11-30) — HANGAR-BLUEPRINT
- **Blueprints vetoriais próprios por silhueta:** o diagrama MRO deixa a silhueta única genérica e passa a exibir **20 silhuetas vetoriais próprias** geradas para o repositório (`Infrastructure/Data/blueprints.json`, canvas 360×300 em fundo blueprint azul com grade 10/50 e âncoras por categoria para cada aeronave); **imagens de terceiros não entram no repositório**.
- **Fallback por classe do motor:** modelos fora do mapa `models` caem na silhueta padrão da classe (`mono_asa_alta` para pistão, `turbo_mono_alta` para turboélice e `jato_corredor_unico` para jato).

- **2026-11-30:** um desenho vetorial exclusivo para cada modelo do catálogo, o mais fiel possível às referências do usuário (próxima tarefa, sessão nova). Referências em `referencias/blueprints/` (local, fora do git).

## 7. Decisão do usuário (2026-11-30) — a fazer em alguma oportunidade
- **Tirar os chips amarelos de peças sinalizadas** no cabeçalho de cada categoria da oficina (`HangarView.xaml` ~1003, `ItemsSource="{Binding FlaggedParts}"`, com "!" e o nome da peça): são redundantes, porque as linhas das peças já mostram as barras de condição. Manter a linha do TBO e os contadores (⚠ n / ✓ n) do cabeçalho. Conferir com grep se `FlaggedParts` tem outro uso antes de removê-la do VM.

## 8. Decisão do usuário (2026-12-03) — HANGAR-ZONAS
O usuário não gostou do clique nos pontos do diagrama (rola até a sanfona e o avião sai da tela) e aprovou o protótipo: **peças ao lado do avião, por zona**. Spec: spec HANGAR-ZONAS (histórico no git), em 2 tarefas.
- **6 zonas com etiqueta** (Motor, Cabine, Asas, Trem, Fuselagem, Cauda) no lugar dos 17 pontos; problemas primeiro, boas recolhidas, uma ação por peça; lista completa recolhida embaixo, com busca; panes no topo. As 17 categorias (§ 5.4) continuam como subtítulos.
- Propostas do Claude na spec, confirmadas pelo usuário em 2026-12-03: luzes e hidráulico na Fuselagem; elétrica e equipamentos de segurança na Cabine; todo o grupo Combustível no Motor; bimotores e jatos com uma etiqueta "Motores" só (o nome da peça diz o motor), em vez de um marcador por motor; a troca preventiva de peça boa fica no menu "⋯".
- O § 7 (tirar os chips) entra na HANGAR-ZONAS-2.
- **2026-12-03:** etiqueta Trem aponta para o trem na vista lateral; Motor aponta para o(s) motor(es) na vista frontal.
- **2026-12-03:** lista "Todas as peças" removida (as zonas cobrem tudo); "⋯" das peças boas vira ícone de troca direta.
