# Plano — Iluminação no Hangar e panes por disjuntor/circuito

Criado em 2026-11-16 (Claude). **Estado (conferido em 2026-11-25):** parcial — lâmpadas como peças do grupo Iluminação e MEL noturna só com aviso (decisões 1–3 da § 7, 2026-11-17). Não implementado: panes por disjuntor/circuito e atuação no sim (§§ 3, 4 e F4), que dependem do mapa de circuitos por avião (ferramenta pronta na F-3a; falta rodar no MSFS). Decisões da § 7 todas tomadas (2026-12-13). Estado atual: `docs/sistemas/pecas.md`.
Origem: `docs/plans/sensor-research/variaveis-eletrica.md` (disjuntores, circuitos, linhas e relés graváveis no sistema elétrico v2) e a próxima fase do `AGENTS.md` › 7 ("Avaliar aviônicos: disjuntores por aeronave no MSFS 2024").

## 1. Objetivos
1. **Panes por sistema** usando o sistema elétrico do sim (disjuntor, circuito, linha), em vez de mascarar comandos do piloto: GPS, piloto automático, transponder, rádio, flap elétrico, aquecimento do pitot, barramento de aviônicos, alternador sem chegar ao barramento.
2. **Iluminação** como grupo de peças no Hangar (lâmpadas com vida útil), com pane de **lâmpada queimada** aplicada no sim e ligação com a MEL (NO-GO noturno).

## 2. O que dá e o que não dá
| Pane | Pelo sistema elétrico? | Observação |
|---|---|---|
| Magneto | **não** | O magneto não depende do sistema elétrico (nem no avião real). Continua por `RECIP ENG LEFT/RIGHT MAGNETO` (watchdog atual). |
| Flap elétrico | **sim** (pane elétrica) | Puxar o disjuntor/circuito do motor do flap: o flap para e o piloto vê o disjuntor saltado. É uma pane **diferente** da mecânica (travamento), que continua pelo método atual: ver § 2.1. |
| Alternador | sim (alternativa) | `ALTERNATOR CONNECTION ON`/`ALTERNATOR BREAKER PULLED` ou a linha alternador→barramento; hoje é `ELECTRICAL_BUS_TO_ALTERNATOR_CONNECTION_TOGGLE`. Usar ao menos como **confirmação**. |
| GPS, piloto automático, transponder, rádio, aviônicos | sim | `BREAKER GPS/AUTOPILOT/XPNDR/NAVCOM1..4/AVNBUS1..2` ou `CIRCUIT BREAKER PULLED:n`. Hoje só existe `TOGGLE_ELECTRICAL_FAILURE` (total). |
| Barramento parcial | sim | `BUS BREAKER PULLED:n` / `LINE BREAKER PULLED:<linha>`. |
| Luzes (pouso, táxi, navegação, strobe, beacon, painel) | sim | Disjuntor ou `CIRCUIT SWITCH ON:n` do circuito da luz, com watchdog. |
| Trem elétrico | talvez | `CIRCUIT GEAR MOTOR ON` / disjuntor do motor do trem → extensão de emergência. Provar num retrátil elétrico. |

## 2.1 Flap: pane elétrica × pane mecânica (decisão de 2026-11-16, a confirmar)
São duas panes diferentes, com causa, sintoma, procedimento e reparo diferentes. As duas coexistem.

| | **Elétrica** (disjuntor saltado / fusível queimado) | **Mecânica** (travamento) |
|---|---|---|
| Causas | sobrecarga do motor do flap (motor gasto, acionar o flap acima da Vfe com carga aerodinâmica alta), curto na fiação, relé/chave | voo acima da Vfe com flap baixado, pancada (pouso duro, bird strike, FOD), trilho/rolete/cabo gasto; `FLAP DAMAGE BY SPEED` nativo |
| Sintoma no cockpit | flap para; **disjuntor visivelmente saltado** no painel; indicador parado | flap para **na posição em que estava**; disjuntor normal; pode haver **assimetria** (um lado) |
| Efeito no sim | disjuntor/circuito do motor do flap (`BREAKER FLAP` / `CIRCUIT BREAKER PULLED:n`) | posição congelada (método atual do `SimFailureActuator`: força `FLAPS HANDLE INDEX` e `TRAILING EDGE FLAPS LEFT/RIGHT PERCENT`) |
| Procedimento do piloto | checklist: conferir o painel de disjuntores/fusíveis; **rearmar uma única vez** (regra real); se saltar de novo, deixar puxado e pousar sem flap | nada a fazer em voo; pouso com o flap travado (velocidade e pista maiores) |
| Resultado do rearme | sorteio pela causa: **transitória** (rearme resolve) × **persistente** (salta de novo em segundos). Rearmar várias vezes = risco (dano na fiação, cheiro de queimado, pane elétrica maior) | — |
| Fusível × disjuntor | **fusível** (aviões antigos): não rearma; o app trata como disjuntor que o watchdog sempre puxa (troca só no solo) | — |
| Registro | blackbox e nota de procedimento: conferiu o painel? rearmou uma vez? insistiu? | blackbox; dano nas peças do flap |
| Reparo no Hangar | barato: motor do flap, disjuntor/fusível, fiação | caro e com downtime: trilhos, roletes, atuador, inspeção estrutural da asa |

- **Ligação com as regras de desgaste:** acionar o flap acima da Vfe sobrecarrega o motor → chance de **pane elétrica** (disjuntor salta); voar acima da Vfe com flap baixado ou pancada → chance de **pane mecânica**. Motor do flap gasto → pane elétrica por taxa por hora.
- **Detectar o check do piloto:** `CIRCUIT BREAKER PULLED:n` do circuito do flap mudando de 1 para 0 sem o app ter mandado = rearme do piloto (provar no sim que a SimVar acompanha o disjuntor do cockpit 3D).
- **Flap hidráulico** (jatos): a pane "elétrica" vira perda de pressão/válvula; a mecânica é igual.
- Novos efeitos: `FlapCircuitOpen` (elétrica), `FlapJammed` (mecânica, o atual), `FlapAsymmetry` (mecânica de um lado).

## 3. Mapa elétrico por aeronave (pré-requisito)
- Índices e nomes de circuitos, linhas e relés **mudam por avião**. Novo bloco no perfil `Data/aircraft/<modelo>.json`, no padrão do `elecAvionicsCircuitIndex` já existente:
  ```json
  "electricalMap": {
    "circuits": { "flapMotor": 7, "pitotHeat": 9, "gps": 12, "autopilot": 13, "transponder": 14,
                  "landingLight": 20, "taxiLight": 21, "navLight": 22, "strobe": 23, "beacon": 24 },
    "lines":    { "alternatorToMainBus": "line_alt_main" },
    "source":   "Electrical System Debug (Developer Mode) — C152 2026-11-xx"
  }
  ```
- **Como os índices funcionam (SDK 2024, conferido em 2026-12-13):**
  - `ELECTRICAL CIRCUIT EXISTS:t`: `t` é o **tipo** do circuito (tabela Circuit Types do SDK: 3 = flap, 5 = piloto automático, 7 = pitot, 45 = GPS...), não o número do circuito.
  - `CIRCUIT BREAKER PULLED:n`, `CIRCUIT CONNECTION ON:n` e `CIRCUIT SWITCH ON:n`: `n` é o índice **global** (`circuit.N` do `systems.cfg`). São graváveis pela documentação e, no sistema v2+, dispensam o barramento: não é preciso evento de toggle (a provar no sim).
  - `CIRCUIT <TIPO> ON:k`: `k` é o índice **local ao tipo** (0 = todos do tipo).
- Levantamento: `SimVarProbe circuits` (F-3a, 2026-12-13; uso em `tools/simvar_probe/README.md`): puxa cada disjuntor, vê qual tipo caiu e rearma. Conferência: Developer Mode › Electrical System Debug. Começar pelo C152, C172 G1000, Baron, TBM.
- Aeronave sem o mapa: a pane cai no efeito atual (ou só no app, `effect: None`). Nunca chutar índice.

- **F-3b entregue (2026-12-16):** `Domain/Components/CircuitBreakerFault.cs` (falha transitória ou persistente, salto em segundos, dano no chicote por rearme insistente) e bloco `circuitBreakers` em `component_catalog.json`. Só lógica pura: nada chama a classe ainda. Valores **estimados**, a confirmar pelo usuário: 50 % transitória, salta em 2 a 8 s, 25 % de dano por rearme além do 1º. Falta o `electricalMap` para a F-3c.
- **Levantamento do C152 padrão (MSFS 2024, 2026-12-17):** 33 circuitos; `CIRCUIT BREAKER PULLED:n` gravável em 18 e `CIRCUIT CONNECTION ON:n` nos 33; tudo restaurado. Mapa: generalPanel 1, flapMotor 5, navLight 6, beacon 7, landingLight 8, taxiLight 9, strobe 10, panelLight 11, cabinLight 15, transponder 18, markerBeacon 19, nav 20, com 21, nav2 24, com2 25, adfDme 28, autopilot 30. Pendentes: 17, 22 e 23 (ambíguos) e o pitot (não identificado). Dados em `%LocalAppData%\FlightCareer\probe-logs\20261217-0631-circuits-Cessna_C152`.
- **Disjuntor do cockpit no C152:** com `--pull 5` a SimVar ficou em 1, mas o usuário não viu o disjuntor saltado nem conseguiu mexer nele. A provar ainda: se o flap para mesmo com o circuito 5 aberto.
- **Levantamento do C172 G1000 (`C172SP G1000 Passengers`, 2026-12-17):** 44 circuitos; breaker gravável em 15, connection nos 44; tudo restaurado. Mapa: gearMotor 1 (o C172 tem trem fixo: não usar), generalPanel 7, flapMotor 10, navLight 13/14/15, beacon 16, landingLight 17, taxiLight 18, strobe 19/20, cabinLight 27/28, pedestalLight 29, avionics 30/31, transponder 32, markerBeacon 33, nav 34, nav2 35, com 36, com2 37, autopilot 39. Breaker gravável: 3, 4, 6, 8, 10, 11, 16, 17, 32, 35, 36, 37, 38, 39, 41 (nos outros, só connection). Pendentes: PFD, MFD, ADC/AHRS (pitot e bomba: abaixo). **O usuário viu os disjuntores do cockpit saltarem** durante a varredura; rearme por clique provado (abaixo). Dados em `%LocalAppData%\FlightCareer\probe-logs\20261217-0643-circuits-C172SP_G1000_Passengers`.
- **Rearme provado no C172 G1000 (`--pull 10`, 2026-12-17):** com o disjuntor saltado o flap não se moveu; o clique do usuário no cockpit levou `CIRCUIT BREAKER PULLED:10` de 1 a 0 e o flap voltou (~5,9 A). Logo, a SimVar serve para detectar o rearme do piloto. No C152 o corte do flap pelo circuito 5 continua sem teste.
- **C172 G1000, circuitos achados pelas chaves (só leitura, 2026-12-17):** pitotHeat 11, fuelPump 8 (ordem das chaves confirmada pelo usuário: pitot primeiro). Na varredura o 8 estava ligado e o 11 desligado, ou seja, bomba ligada e pitot desligado; por isso o pitot não foi achado. Uma chave AVIONICS BUS (pelo conjunto, a BUS 2) corta 3, 31, 32, 33, 35, 37, 38, 39 e 40; a outra não foi registrada. O `elecAvionicsCircuitIndex` 3 do perfil fica nesse barramento: serve como sensor de "aviônicos ligados", mas não é o circuito do tipo AVIONICS (30 e 31); não usar o 3 como alvo de pane.
- **Limite da sonda:** a varredura só identifica o pitot com a chave ligada (conferir a chave antes) e não identifica bomba, PFD, MFD e ADC/AHRS (sem SimVar de evidência no `CircuitTypeCatalog`). Alternativa que funcionou: `--read-only` repetido, mexendo em uma chave por vez. Fazer isso no C152 para o pitot.

- **F-3c entregue (2026-12-21, sem teste no MSFS):** `electricalMap` no C152 e no C172 G1000 e pane do flap (`FLAP_CIRCUIT`), sorteada quando `electrical.circuit_breakers_relays` quebra. Dono do disjuntor: `PersistentFailureService` (não o `SimFailureActuator`), para a pane valer entre voos e recargas. O mapa vem do título do avião carregado no simulador, não do Hangar. Causa gravada em `AircraftDefect.Parameter`. **Estimativas a confirmar pelo usuário:** reparo com base US$ 300, peso 60 no sorteio (~37 % das panes do painel) e 20 % de dano no grupo Elétrico ao danificar o chicote.

## 4. Atuação no sim (UI/Services)
- Novos valores em `FailureEffect` (ex.: `CircuitOff`, `BreakerPulled`, `LineOpen`) com o alvo (chave do `electricalMap`). Tratamento no `SimFailureActuator`; persistência pelo `PersistentFailureService` (discrepância entre voos, modo vigia).
- **Watchdog:** se o piloto rearmar o disjuntor (`CIRCUIT BREAKER PULLED:n` volta a 0) ou religar a chave, reaplicar no tick seguinte, como no magneto. Registrar no blackbox ("disjuntor rearmado pelo piloto; pane persiste").
- **Reparo:** reparar a discrepância no Hangar libera o circuito (mesmo fluxo de hoje).
- Arquivos quentes (`SimFailureActuator.cs`, `SimConnectService.cs`): spec passo a passo e revisão linha a linha (`CLAUDE.md`).

## 5. Iluminação no Hangar (Domain + catálogos)
- Novo grupo `PartGroup.Iluminacao = "Iluminação"` e peças em `parts_catalog.json`:

| Peça | Vida (h acesas) | Ciclos | Ao quebrar | MEL (proposta) |
|---|---|---|---|---|
| `lights.landing` farol de pouso | halógena ~300 h / LED ~5.000 h | sim | farol apagado | diferível; voo só diurno |
| `lights.taxi` farol de táxi | idem | sim | apagado | diferível |
| `lights.nav` navegação | ~1.000 h / LED longa | não | apagada | NO-GO noturno |
| `lights.strobe` anticolisão | ~1.000 h | sim (flash) | apagada | NO-GO noturno (anticolisão) |
| `lights.beacon` beacon | ~1.000 h | sim | apagado | NO-GO noturno se for a única anticolisão |
| `lights.panel` painel/instrumentos | longa | não | painel escuro | NO-GO noturno |

- **Desgaste:** horas com a luz acesa (`LIGHT LANDING`, `LIGHT TAXI`… — página Aircraft Lights Variables, a analisar) e ciclos de liga/desliga; LED ou halógena por aeronave (campo no perfil). Sem estresse térmico na fase 1.
- **Falha:** pela taxa por hora do `FailureEngine` (`p = 1 − e^(−λ·dt)`), não por pacote.
- **Custo:** peça barata, mão de obra curta, sem downtime longo: a pane "barata" que dá realismo sem parar a carreira.
- **Walkaround:** lâmpada queimada é visível no walkaround (`visibleOnWalkaround: true`).

## 6. Fases
1. **F1 — Levantamento (sem código):** analisar a página Aircraft Lights Variables; mapear circuitos/linhas do C152, C172, Baron e TBM no Developer Mode; teste de escrita no MSFS (puxar e rearmar disjuntor, desligar circuito, abrir linha) com o modo de panes do SimVarProbe (`validacao-simvars.md` › 1b). **Usuário no simulador.**
2. **F2 — Domínio:** grupo e peças de iluminação, `electricalMap` no perfil, novos `FailureEffect`, códigos no `DefectCatalog`; testes de lógica pura.
3. **F3 — Atuação:** `SimFailureActuator` + watchdog + `PersistentFailureService`; replay com fixtures; teste no MSFS.
4. **F4 — Flap elétrico × mecânico:** pane elétrica por disjuntor/fusível com rearme único (aviões mapeados) ao lado da pane mecânica atual (travamento e assimetria); ligação com as regras de Vfe e pancada.
5. **F5 — MEL:** NO-GO noturno de luzes e itens diferíveis (junto com a fase MEL do `AGENTS.md`).

## 7. Decisões do usuário
1. Iluminação como **grupo de peças** (dentro do componente Elétrico na barra antiga) ou componente próprio no Hangar?
2. Vida útil e preço das lâmpadas (halógena × LED) e se o perfil da aeronave diz qual ela usa.
3. Regras de MEL: quais luzes são NO-GO à noite e se o app bloqueia o voo noturno ou só avisa.
4. Flap: confirmar as duas panes (elétrica por disjuntor/fusível e mecânica por travamento), o rearme único e o sorteio transitória × persistente (§ 2.1).
5. O piloto pode "rearmar" um disjuntor em pane uma vez (como na vida real, com risco) ou o watchdog sempre puxa de novo?

**Decididas pelo usuário (2026-11-17):** 1. Iluminação = peças dentro do Elétrico. 2. Tudo halógena (sem campo LED). 3. MEL noturna só avisa por ora. 4 e 5: decididas em 2026-12-13 (abaixo).

**Decididas pelo usuário (2026-12-13):**
- **4. Flap com duas panes** (§ 2.1 confirmada): elétrica (o disjuntor do motor do flap salta; reparo barato; só em avião com o circuito mapeado) e mecânica (travamento atual; reparo caro).
- **5. Rearme conforme a causa:** sorteio; transitória = o rearme resolve; persistente = salta de novo em segundos; insistir depois disso traz risco de dano maior na fiação. Confirma a decisão de 2026-11-16 (`sensor-research/eventos-eletricos.md` § 4.1).

**Decidida pelo usuário (2026-12-17):**
- **6. Avião sem disjuntor clicável no cockpit (ex.: C152 padrão): sem rearme.** Nada de botão no HUD; a pane elétrica dura até o reparo no Hangar, sem o sorteio transitória × persistente. A decisão 5 vale só onde o disjuntor do cockpit funciona; o perfil da aeronave precisa dizer qual é o caso.

## 8. Testes previstos
- `ElectricalMap_SemMapa_UsaEfeitoAtual`.
- `Watchdog_DisjuntorRearmado_Reaplica` (lógica pura do estado desejado × lido).
- `Lampada_HorasAcesas_DesgastaPorTempoSimulado`.
- `Lampada_Falha_PorTaxaPorHora` (`IRandomSource` determinístico).
- `Mel_NavQueimada_NoGoNoturno`.
