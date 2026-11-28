# Revisão EXCEDENCIAS — APROVADO (1ª rodada, 2026-11-28, Gemini Neon)

Commit revisado: `e543156` (`fix/excedencias`).

- Escopo conforme `docs/plans/correcoes-voo-forcado-sdco.md` (D7, D8, D9) e achados SDCO (pneus, combustível, pausa); `missions_golden.json` inalterado.
- Arquivos quentes lidos linha a linha:
  - `SimConnectService.cs`: assinatura apenas do evento de sistema `Pause_EX1` (`EVENTS.PauseEx1Event` e `IsSimPaused`), sem alterar `SimTelemetry` nem `AddToDef`.
  - `FlightMonitor.cs`: integração de `SimPauseDetector` com `IsSimPaused` e `slewActive` (`motionPaused`), mantendo a atualização de `_lastWearUpdate` fora do bloco `if (!motionPaused)`.
- Ajustes cirúrgicos aplicados na revisão antes do commit:
  - `src/FlightCareer.Infrastructure/Data/wear_rules.json`: removida chave duplicada `"limitKey": "vno"` na regra `speedbrake_airspeed_vno_overspeed`.
  - `src/FlightCareer.Domain/Fuel/FuelUsageAccumulator.cs`: removido campo morto `_pendingZeroByEngine` mantendo o tratamento de queda transitória para `0.0`.
- Demais arquivos (`PartWearEngine.cs`, `WearRule.cs`, `WearRuleCatalog.cs`, `InspectionDefectPolicy.cs`, `PartEventDeriver.cs`, `cessna-c152.json` v9, `SimPauseDetector.cs`) conferidos com cobertura de testes unitários.
- Build 0 erros; **1.343/1.343** testes aprovados (`dotnet test src/FlightCareer.Tests`).
- Docs atualizados (`CHANGELOG.md`, `limites-aeronave.md`, `pecas.md`, `voo-integridade.md`, `correcoes-voo-forcado-sdco.md`).
- **Não testado no MSFS.**
