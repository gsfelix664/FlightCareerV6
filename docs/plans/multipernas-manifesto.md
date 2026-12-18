# Multipernas e consolidação de contratos — análise e plano

> **Estado (2026-12-05): MP-1 a MP-7 feitas (todas).** Roteiro de testes no MSFS: `docs/plans/roteiro-msfs-multipernas.md` (cada MP acrescenta o seu bloco). Pedido do usuário: comparar a proposta dele (FlightManifest/FlightSession) com o projeto, planejar e implementar em sessão futura.
> Base comparada: `feat/component-health-system` com MISSAO-ORIGEM e BRIEF-PERNAS. CONTRATO-CICLO (cancelamento, fora de pista, resgate, raio), pré-requisito, integrado em seguida no mesmo dia.

## 1. Conclusão
A ideia central (contrato ≠ execução perna a perna) **já é o modelo do projeto**, sem esse nome:

| Proposta | Equivalente atual |
|---|---|
| `Contract` | `Mission` |
| `FlightManifest` + `FlightLegs` | `BriefingLegPlanner.Plan` → `BriefingLegPlan` com `Onboard` e `Delivered` (calculado, não gravado) |
| `FlightSession` | um voo monitorado por perna; entre pernas o estado fica em `Mission` (aceita, origem, `ProgressData`) e `PilotAircraft.CurrentLocationICAO` |
| Pouso = embarque/desembarque | `FlightService.ProcessFlightFinishAsync` avalia cada contrato pelo ICAO do pouso |

**Não criar tabelas `FlightManifest`/`FlightSession`**: duplicariam o estado (risco de divergência) para o mesmo resultado. O voo continua terminando a cada corte de motor; a "sessão" é o conjunto de contratos a bordo. O que falta são as lacunas do § 3.

## 2. Comparação item a item

| Item da proposta | Situação | Decisão recomendada |
|---|---|---|
| Exemplo A+B+C (SBMT→SBSJ ×2 + Taubaté) | **Funciona**: 2 pernas, pesos por perna, liquida A e B em SBSJ, C segue aceito | Corrigir dados do exemplo: Taubaté é **SBTA** (SDTK é Paraty); após SBSJ saem 170 kg e ficam 30 kg |
| Ordenar por Haversine | **Parcial**: só encadeia pela ordem da lista | Fazer (MP-3), com reordenação manual |
| `Soma(Pax) <= MaxSeats`, payload | **Parcial**: o aceite soma só o lote novo (ignora os já a bordo) e só avisa; o início do voo não bloqueia | Fazer por perna (MP-2) |
| `IsExclusiveCabin` | **Não existe** (só carga perigosa × passageiro em `DangerousGoodsRules`) | Fazer, como dado do catálogo (MP-2) |
| Status `InTransit` gravado | **Parcial**: aceita/não aceita; "já voada" deduzida pela origem | Substituir por vínculo com a aeronave (MP-1) |
| Fechar o simulador e retomar amanhã | **Funciona entre pernas**; no meio da perna o voo se perde | Manter; retomar em pleno ar não compensa |
| Instrução com 2-3 pernas | **Funciona** (`vfr_triangle`, com `StopMode` `full_stop`/`touch_and_go`) | Manter |
| TGL: solo e ar em < 30 s dentro da pista | **Melhor no projeto**: `TouchAndGoCounter` (≥ 1 s, > 20 kt, nunca < 5 kt) e distância ao aeródromo | Não trocar por tempo: uma parada total rápida contaria como TGL. Caixa da pista: só se houver coordenadas de cabeceira confiáveis |
| Nota por pouso e final | **Parcial**: só pior toque (fpm/G) e nota do voo | Fazer por perna (MP-6); alinhamento com o eixo depende das cabeceiras |
| Milk Run | **Funciona**: o quadro é do aeroporto atual e aceita com contratos a bordo | Só melhorar a interface: botão no fim da perna e filtro de capacidade restante (MP-5) |
| Trabalho aéreo com waypoints | **Funciona**, com rastreador próprio por tipo (varredura, setores, rota, órbita, sobrevoo) | **Não** virar "legs virtuais" genéricas: perderia as regras de cada tipo. No máximo listar as etapas como sub-itens na tela |
| Bate-volta com espera no solo | **Parcial**: `round_trip` (e `multi_stop`) com escala, sem espera | Fazer simples (MP-7) |
| Prazo do mais urgente | **Não existe**: `ExpirationTime` é a validade no quadro; contrato aceito não vence | Decisão do usuário (§ 5); exige relógio de carreira e penalidade |
| Combustível da rota + reserva | **Funciona** (`RouteFuelPlanner` + briefing: primeira parada, custo e `RequireNoRefuel`) | Manter informativo (MP-4) |
| Pagar no pouso do destino | **Funciona**, no corte de motor (não no toque) | Manter: evita pagar em quique ou arremetida |

## 3. Lacunas e erros achados
1. **Contrato não está ligado à aeronave** (`Mission` só tem `PilotId`). Ao trocar de avião, o voo do outro leva todas as missões aceitas (`StartMonitoring(..., ActiveMissions)`) e a carga "teleporta". É a lacuna mais séria.
2. O aviso de capacidade soma só `itemsToAccept` e usa `MaxPayloadLbs` do tipo; pode-se lotar o avião em duas levas.
3. O gate do briefing compara o simulador com `TotalManifestWeight` (todos os aceitos), não com o `Onboard` da perna atual.
4. ~~`ConfigureTrackers`: dois contratos multi-escala no mesmo voo dividem o `_multiStopTracker` (vale o último).~~ **Resolvido na MP-6 (2026-12-05).**
5. ~~Ponto de sobrevoo restaurado vale para outra missão com o mesmo identificador.~~ **Resolvido na MP-6 (2026-12-05).**

## 4. Plano (uma tarefa por branch; Domain puro com testes; specs no Opus)
| ID | Entrega | Arquivos principais | Depende |
|---|---|---|---|
| **MP-1** | **Feito (2026-12-04)**: contratos a bordo = `OriginICAO` igual ao local da aeronave (`ManifestScope`); sem `CarrierAircraftId`, sem bloqueio de venda | `ManifestScope`, `MainViewModel`, `BriefingViewModel`, `BriefingView.xaml` | CICLO |
| **MP-2** | **Feito (2026-12-04)**: `Domain/Missions/ManifestRules`: por perna, pax ≤ assentos, peso ≤ payload/MTOW (cabine conversível), carga perigosa e `exclusiveCabin` do `mission_catalog.json` (VIP, aeromédico, instrução, paraquedismo...). Aceite e início do voo **só avisam** (§ 5.2). Inclui § 3.2 e § 3.3 | catálogo, `MainViewModel`, `BriefingViewModel` | MP-1 |
| **MP-3** | **Feito (2026-12-05)**: ordem da rota por `RouteOrderPlanner` (permutação ótima até 7 unidades, vizinho mais próximo acima, escalas `full_stop` absorvem simples), reordenação manual ▲/▼ + "Rota automática" gravada em `Mission.RouteOrder` e `StartMonitoring` na ordem da rota | `RouteOrderPlanner`, `BriefingLegPlanner`, briefing, `MainViewModel` | MP-2 |
| **MP-4** | **Feito (2026-12-05)**: `RouteFuelPlanner` (rota inteira + reserva 45 min, primeira perna/ICAO a abastecer, custo via `FuelPriceService`, aviso de `RequireNoRefuel` com extra na origem e `RouteExceedsTank`) e bloco no briefing | `RouteFuelPlanner`, `BriefingViewModel`, `BriefingView.xaml` | MP-3 |
| **MP-5** | **Feito (2026-12-05)**: fim da perna com botões `"Quadro local"` e `"Próxima perna"` (`AlertAction` em `AlertOverlayService`/`AlertOverlayWindow`); quadro com `RemainingCapacityText` (`ManifestFit`) e filtro `"Cabe a bordo"` (`FilterOnlyFitsOnboard`) | `ManifestFit`, overlay, quadro | MP-2 |
| **MP-6** | **Feito (2026-12-05)**: um rastreador por contrato multi-escala (§ 3.4, § 3.5); nota por pouso removida em 2026-12-05 por decisão do usuário (MP-6B) — só XP por perna | `FlightMonitor` (quente), `MissionProgress`, `FlightService` | MP-1 |
| **MP-7** | **Feito (2026-12-05)**: espera no solo do bate-volta (`MinGroundMinutes` 90 em `saude_familia`, `LastStopArrivalUtc`, `GroundWait`), botão "Aguardar" no briefing e confirmação em `StartFlight` | gerador, `FlightService`, `GroundWait`, briefing, `MainViewModel` | CICLO |

Ordem sugerida: MP-1 → MP-2 → MP-3 → MP-4/MP-5 → MP-6 → MP-7. Golden de missões muda só em MP-2 (flag) e MP-7.

**Testes obrigatórios:** exemplo A+B+C completo (aceite → perna 1 → liquidação → fechar e reabrir → perna 2); troca de avião com carga a bordo; duas levas acima da capacidade; VIP + carga recusado; rota de 4 destinos; milk run; cancelar com outro contrato a bordo.

## 5. Decisões em aberto (usuário)
1. **Prazo de entrega** do contrato aceito: hoje não vence (combina com "voar em outro dia"). Recomendação: não criar por ora; se criar, relógio de carreira e multa, só em urgentes.
2. ~~Excesso de capacidade~~ **decidido (2026-12-04): só avisar** (aceite e início do voo pedem confirmação).
3. ~~Espera no solo~~ **decidido (2026-12-05):** relógio de carreira com botão "Aguardar" (MP-7); confirmado pelo usuário: 90 min só na Ronda Médica (`saude_familia`).
4. ~~Cabine exclusiva~~ **decidido (2026-12-04):** VIP/executivo, aeromédico (UTI e órgãos), instrução e cheque (inclui `check_flight`), paraquedismo; `exclusiveCabin` no `mission_catalog.json`.

## 6. Decisões já tomadas (2026-12-03) — ciclo do contrato
- Pouso em outro aeródromo: voo encerra com XP; contrato continua, perna atualizada. Fora de pista: contratos mantidos, XP 50 %, resgate $300 + $10/NM × dificuldade e taxas do aeródromo. Raio do aeródromo: 1,5 NM (3 NM com pista ≥ 8.000 ft).
- Cancelar: volta à origem original, zerado; o avião fica onde está. Vale para carga, pax e escalas.
- Batida no solo: dano frontal proporcional à velocidade; perda total só com crash do simulador ou impacto violento (mantido).
- Interface: botão único de reparo/inspeção no Hangar; fonte mínima 12; filtro de mapa discreto e lista do quadro mais larga.
- **MP-1 (2026-12-04) — sem coluna nova (`CarrierAircraftId`):** `Mission.OriginICAO` de um contrato aceito já representa a posição atual da carga (atualizada em `FlightService.ProcessFlightFinishAsync` e `FlightMonitor`; o traslado "pular" em `FerryFlightViewModel` move só o avião). Regra: a bordo = aceito e `OriginICAO` igual (sem diferenciar maiúsculas, com `Trim`) a `PilotAircraft.CurrentLocationICAO` (local nulo/vazio mantém todos a bordo por compatibilidade legado); contratos em outro aeródromo ficam lá e podem ser levados por qualquer avião do piloto no mesmo local (transbordo livre).
