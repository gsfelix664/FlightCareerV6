# Panes persistentes

> Estado atual do sistema. Lido sob demanda (índice em AGENTS.md › 7). Atualize este arquivo quando o estado do sistema mudar.

- **O que faz:** Mantém e gerencia discrepâncias e panes mecânicas não resolvidas entre voos consecutivos.
- **Onde está:** `Domain/Entities/AircraftDefect`, `Domain/Services/DefectCatalog`, `Domain/Services/DefectText`, `Domain/Services/InspectionTexts`, `UI/Services/PersistentFailureService`, tabela `AircraftDefects`.
- **Avião fora da frota (B-45, 2026-12-18):** a tabela não tem chave estrangeira; `AppDbContext.SaveChanges` apaga as panes de todo `PilotAircraft` removido, e `EnsureSchemaUpdatedAsync` apaga as órfãs antigas.
- **Regras e integridade:**
  - Textos de exibição (`DefectText.CleanTitle`, `Friendly`, `Technical`) traduzem os 37 códigos `*_INSPECTION` via `InspectionTexts`, preservam `Cause` crua no banco (usada por `DefectPartLink`) e filtram identificadores internos/SimVars na interface e tooltips.
  - Panes com efeito no simulador ou críticas sem efeito geram discrepância (`DefectCatalog.CodeFor`), gravadas pelo `FlightMonitor` antes do alerta. Panes nativas do MSFS são detectadas por borda em `SimFailureState` (motor 1) e no `SensorFrame` (motores 2..4, com primeira leitura de referência zerada ao recarregar/perder quadro).
  - Panes por motor (`DefectCatalog.IsPerEngine`) guardam `AircraftDefect.EngineIndex` (`1..4`, `0` = legado/sem motor), permitem uma pane aberta por código + motor e usam `TitleFor` e `TOGGLE_ENGINE{n}_FAILURE` / alternador / magneto do motor correspondente.
  - Gravidade: NO-GO (`IsGrounding`, bloqueia `StartMonitoring` com status "GROUNDED (PANE)") ou DIFERIDA (permite voar com restrição).
  - Atuação contínua e reaplicação: `Watchdog` e `NativeToggle` reaplicam efeitos ao recarregar a aeronave (para motores 2..4 a decisão usa `dmg-eng-failed:n` do `SensorFrame`, ou aplica uma vez por carregamento se ausente). Comandos do piloto para flaps e alternador não são mascarados.
  - Modo vigia (`FlightMonitor.WatchAircraft`): mantém falhas ativas fora do voo e monitora reparos no banco a cada 3 s para liberar no simulador.
  - Reparo no card "Panes em aberto" no Hangar (`RepairDefect`/`RepairAllDefects`) e no fluxo unificado de "Reparar tudo": orçado via `DefectPartLink`. Panes associadas a peças quebradas são resolvidas com a substituição física da peça (custo zero na pane); trocar a peça no Hangar resolve as panes vinculadas; panes sem peça cobram seu `RepairCost`. Peças quebradas que bloqueiam voo interditam a aeronave antes mesmo das panes NO-GO. Não testado no MSFS após integração com peças.
