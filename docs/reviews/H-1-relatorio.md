# H-1 — Relógio injetável (`IClock`) no pipeline de voo

**Branch:** refactor/h-1-relogio · **Commit:** (commit único desta entrega) · **Data:** 2026-12-06

## Plano (antes de codar)
- Criar `IClock`, `SystemClock` e `VirtualClock` (thread-safe, avanço monotônico) em `src/FlightCareer.Domain/Utils/Clock.cs`.
- Injetar `IClock? clock = null` (padrão `SystemClock.Instance`) em `FlightTelemetryLogger`, `PartFlightSession`, `PersistentFailureService` e `FlightMonitor` (mais `IRandomSource? random = null` em `FlightMonitor`), substituindo `DateTime.Now`, `DateTime.UtcNow` e `_fastClock` (`Stopwatch`).
- Criar os 5 testes unitários em `src/FlightCareer.Tests/Utils/ClockTests.cs` cobrindo `VirtualClock` e `SystemClock`.
- Validar grep vazio nos 4 serviços, `dotnet build src/FlightCareer.slnx`, `dotnet test src/FlightCareer.Tests`, atualizar `docs/CHANGELOG.md` e commitar.

## O que foi feito
- [src/FlightCareer.Domain/Utils/Clock.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.Domain/Utils/Clock.cs): criada interface `IClock` (`Now`, `UtcNow`, `Elapsed`), `SystemClock` (singleton `Instance` com `Stopwatch.StartNew()`) e `VirtualClock` (thread-safe com `lock`, conversão `Local`/`Unspecified`/`Utc` para UTC, `Advance` com validação `< 0` e `AdvanceTo` monotônico).
- [src/FlightCareer.UI/Services/FlightTelemetryLogger.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.UI/Services/FlightTelemetryLogger.cs): adicionado campo `_clock`, construtor `FlightTelemetryLogger(IClock? clock = null)` e trocadas as 9 ocorrências de `DateTime.Now` por `_clock.Now` (`_lastLogTime = DateTime.MinValue` mantido).
- [src/FlightCareer.UI/Services/PartFlightSession.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.UI/Services/PartFlightSession.cs): adicionado `IClock? clock = null` ao final do construtor, campo `_clock` e trocadas as 4 ocorrências de `DateTime.UtcNow` por `_clock.UtcNow`.
- [src/FlightCareer.UI/Services/PersistentFailureService.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.UI/Services/PersistentFailureService.cs): adicionado `IClock? clock = null` ao final do construtor (`_clock = clock ?? SystemClock.Instance;` na primeira linha) e trocadas as 11 ocorrências de `DateTime.Now` por `_clock.Now` e 1 de `DateTime.UtcNow` por `_clock.UtcNow` (inicializadores `DateTime.MinValue` mantidos).
- [src/FlightCareer.UI/Services/FlightMonitor.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.UI/Services/FlightMonitor.cs): adicionados parâmetros opcionais `IClock? clock = null, IRandomSource? random = null` ao final do construtor (`[ActivatorUtilitiesConstructor]` preservado); inicializados `_clock`, `_random` e `_telemetryLogger = new FlightTelemetryLogger(_clock)` nas 3 primeiras linhas; repassado `_clock` a `PartFlightSession` e `PersistentFailureService`; removido `_fastClock` (`Stopwatch.StartNew()`), usando `_clock.Elapsed.TotalSeconds` em `OnFastFlight`; trocadas as 22 ocorrências de `DateTime.Now` (incluindo as 2 da linha 1570) por `_clock.Now` e as 2 de `DateTime.UtcNow` por `_clock.UtcNow` (`DateTime.MinValue` mantidos).
- [src/FlightCareer.Tests/Utils/ClockTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/src/FlightCareer.Tests/Utils/ClockTests.cs): adicionados os 5 testes unitários da spec.
- [docs/CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini-h/docs/CHANGELOG.md): entrada adicionada ao final (`## 2026-12-06 - Relógio injetável no pipeline de voo (H-1) (Gemini)`).

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100 % — build com saída 0 (0 erros, 0 avisos nos arquivos da tarefa); testes `1963/1963` aprovados.
- [x] Grep do passo 5.4.9 vazio — `git grep -nE "DateTime\.(Now|UtcNow)|Stopwatch\.|_fastClock" -- src/FlightCareer.UI/Services/FlightMonitor.cs src/FlightCareer.UI/Services/PersistentFailureService.cs src/FlightCareer.UI/Services/PartFlightSession.cs src/FlightCareer.UI/Services/FlightTelemetryLogger.cs` retornou saída vazia (`GREP_EXIT=1`):
```text
(saída vazia — nenhuma ocorrência encontrada)
```
- [x] `git diff --stat` restrito aos arquivos da § 3 (+ `docs/reviews/H-1-relatorio.md`); `missions_golden.json` e `docs/sistemas/` intactos.
- [x] Observação explícita sobre o simulador incluída na seção "Não testado".
- [x] Entrada no `docs/CHANGELOG.md` no título pedido; nenhuma mudança em `docs/sistemas/`.
- [x] Commit único `refactor(voo): relógio injetável IClock no pipeline de voo (H-1)` na branch `refactor/h-1-relogio`, sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx`: 0 erros, 0 avisos novos nos arquivos da tarefa (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: `Passed!  - Failed:     0, Passed:  1963, Skipped:     0, Total:  1963, Duration: 44 s - FlightCareer.Tests.dll (net10.0)`
  - Novos em `FlightCareer.Tests.Utils.ClockTests`:
    - `VirtualClock_Advance_MovesUtcNowNowAndElapsed`
    - `VirtualClock_AdvanceTo_Earlier_DoesNotGoBack`
    - `VirtualClock_Advance_Negative_Throws`
    - `VirtualClock_LocalStart_IsConvertedToUtc`
    - `SystemClock_ElapsedIsMonotonic_AndNowIsTheMachineClock`

## Não testado
- Não testado no MSFS (só troca de relógio; com o relógio padrão o comportamento é o mesmo).

## Dúvidas e decisões para o revisor
- Nenhuma.
