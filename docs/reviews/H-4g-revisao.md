# Revisão H-4g — Pernas e desfecho do blackbox original

**Veredito: APROVADO** (Claude, 2026-12-09)

- Escopo: só Infrastructure/Replay (`FlightTimeline.FindLegEndUtc`/`Slice`), TestPilot e testes; app intacto.
- `FindLegEndUtc`: regra da spec + exigência de GS < 5 kt para marcar o corte (pane com pouso forçado e quique; perna 4 de 08/12). Decisão aceita, coberta por teste.
- Recorte preserva os últimos estados (fuel/weight/integrity/failure/frame) anteriores à perna: correto, o 1º pacote da perna não perde contexto.
- Auditoria: `fim`/`resultado`/`xp` por desfecho; `desfecho` e `acidente` conforme a spec; `CareerSnapshot.Transactions` já é só das transações novas.
- Fuzz: `FuzzCaseSampler` não muda o consumo do RNG; `inicio`/`desfecho` com padrão `auto` para casos antigos.
- Conferido pelo revisor: build 0 erros; TestPilot.Tests 160/160; replays 06/12 23h16 (perda, 0 FALHA), 08/12 `--start 3290` (forçado, 0 FALHA) e `--start 2440` (concluído, 26 OK).
- Nota: `catch { }` só na limpeza de pastas temporárias dos testes (aceito). Rótulo do log "corte do motor em" mostrava o fim da perna: corrigido pelo revisor para "fim após corte do motor".
