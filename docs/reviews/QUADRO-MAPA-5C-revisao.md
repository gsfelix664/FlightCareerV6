# Revisão QUADRO-MAPA-5C — Mapa radar no quadro com filtro por destino, escala e bate e volta

**Veredito: APROVADO com um ajuste feito pelo revisor** (Claude, 2026-11-29) · commit `19a445a` no `feat/quadro-mapa-5c` (saiu de `e2e7651`).
Aprovação de código; a aprovação final é do usuário na tela (checklist do relatório), junto com a 5A e a 5B. Este branch contém a 2, a 5A, a 5B e a 5C: é o único a integrar na base.

## Checklist (`docs/agents/ORQUESTRACAO.md`)
1. **Escopo:** `MissionRadarLayout.cs` e testes, `MainViewModel.cs`, `MissionsView.xaml`, `FlightMapControl.xaml`/`.xaml.cs` e docs.
2. **Critérios de aceite, conferidos:**
   - `MainViewModel.cs` (arquivo quente): só a § 4.2 — `MapMissions`, filtro do mapa com `AirportsOf(destino, escalas)`, filtro inválido se desfaz no fim, lote e aceite sobre `MapMissions`, `ToggleSelectAllBatch` continua nos visíveis, `ResetFilters` limpa o filtro do mapa.
   - `FlightMapControl.xaml.cs`: o trecho depois da região do quadro (arco geodésico, aeroportos, trajetória gravada, provedores) está **idêntico** ao anterior; fora da região só mudaram campos, DPs, `FrameSelectedMission` e callbacks, e toda mudança em callback compartilhado está protegida por `MissionsSource != null` (briefing, histórico e janelas de depuração não ligam missões, então não mudam).
   - Desvio aceito: além do pedido, `OnAircraftPosChanged` e `OnOriginChanged` redesenham o radar e o lote (com a mesma proteção) — necessário para as linhas e o círculo de alcance acompanharem a origem.
   - Região nova: círculo de alcance, linhas finas por aeródromo, rótulos com ocultação por prioridade, halo/anel de METAR/ponto/área de clique, clique no `MouseLeftButtonDown` com `e.Handled` e `_suppressNextMapClick` alternando o filtro, lote em verde contínuo sem loop de missão local. Pinos, leque, popups, prévias e o modal saíram; `grep` da § 6.4 sem resultado.
   - Clima: `WeatherCategory` começa "---" (sem anel) e o rebuild por METAR é agrupado pelo `Dispatcher`.
   - View: chip "Filtro do mapa: XXXX ✕" com `ClearMapAirportFilterCommand`, `MapMissions`, `FilterAirportIcao` em duas vias, `RangeRingNm`, ELEV DEST e QNH/vento da origem.
3. **Regras do `AGENTS.md`:** lógica pura no Domain; sem `catch {}` novo (o de `GetMissionCoords` já existia); sem banco, SimConnect ou aleatoriedade.
4. **Testes:** 16 novos com valores esperados (escala vira ponto, missão conta uma vez por aeroporto, pior categoria, prioridade, colisão e borda).
5. **Build e testes (revisor, `review-pack.sh`):** build sem erros; 1.530 aprovados, 0 falhas. Depois do ajuste abaixo, build de novo: 0 erros.
6. **Docs:** CHANGELOG e `missoes-quadro.md` atualizados; relatório declara "visual não conferido" e "não testado no MSFS".
7. **Auditoria `agy-audit.sh`:** 60 ações, nenhuma para conferir.

## Ajuste feito pelo revisor
- O rótulo do ICAO tinha `IsHitTestVisible = false`: clicar no texto arrastava o mapa em vez de filtrar. Agora o rótulo tem fundo transparente e o clique sobe até o marcador, como no ponto.

## Pendências para depois (não bloqueiam)
- QUADRO-LIMPEZA: `MissionPinFan`, a parte sem uso de `MissionPinLayout` e testes; `MissionsDataGrid_PreviewKeyDown` morto em `MainWindow.xaml.cs`.
