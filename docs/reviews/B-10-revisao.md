# B-10 — Revisão (Claude, 2026-12-08)

**Veredito: APROVADO** (commit `4d15727`).

- `PositionJumpDetector` segue o contrato da spec; o filtro da tela de carregamento corrige a spec (lat 0 com lon 0 ou ±90, igual a `TouchdownWindows`) e soma `|lat| >= 89,9`.
- `FlightMonitor.cs` revisado linha a linha: só campo, dois `Reset()` (início do monitoramento e `ActivateFlight`) e a chamada após o `simDt`, no caminho do voo ativo. `dt` é o tempo real entre pacotes do `_clock`.
- 9 testes de Domain com valores esperados; `Replay_ChaosTeleport_Invalidates` sem Skip.
- Não testado no MSFS ao vivo (teleporte pelo mapa, aceleração real, retomada após CTD).
