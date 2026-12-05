# Revisão MP-6 — APROVADO (2026-12-05, Claude)

Rodada 1: CORRIGIR — sem `RestoreVisited`, o HUD ("Pontos x/y") mostrava como pendentes os pontos visitados em pernas anteriores; `BuildVisitedByMission` refazia o parse a cada pacote.
Rodada 2: `OverflyRestore.UniqueIdents` restaura no rastreador do HUD só idents de uma única missão; idents em cache por missão. FlightMonitor revisado linha a linha (passos 1-8 da spec). FlightService, MissionProgress, MissionCompletion e NextWaypointResolver OK.
Não testado no MSFS: dois multi-escala no mesmo voo, HUD retomado após escala, mensagens de nota.
