# H-1 — Relógio injetável (IClock): revisão

**Veredito: APROVADO** (Claude, 2026-12-06)

- Arquivos quentes (`FlightMonitor.cs`, `PersistentFailureService.cs`) revisados linha a linha: só as trocas da spec (`DateTime.Now/UtcNow` → `_clock`, `_fastClock` → `_clock.Elapsed`, parâmetros opcionais no fim dos construtores). `App.xaml.cs` intocado: o app segue no `SystemClock`.
- `VirtualClock` monotônico, com lock; `IRandomSource` opcional no `FlightMonitor` (semente do piloto de teste).
- Build 0 erros; 1.963 testes (5 novos). `agy-audit`: 45 ações, 0 para conferir.
- A prova de que o tempo de voo segue o relógio virtual fica no teste de integração do H-2.
