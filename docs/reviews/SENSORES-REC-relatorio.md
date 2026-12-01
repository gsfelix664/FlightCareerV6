# SENSORES-REC — Sensores e regras de desgaste que não leem o que deveriam

**Branch:** fix/sensores-rec · **Commit:** `fix(sensores): solo, slew e ativação das regras de excedência (SENSORES-REC)` · **Data:** 2026-11-29

## Plano (antes de codar)
- Acrescentar `ctx-sim-on-ground` (`SIM ON GROUND`, `bool`) e `ctx-is-slew-active` (`IS SLEW ACTIVE`, `bool`) ao fim de `sensor_registry.json`, registrar `IS SLEW ACTIVE` em `docs/plans/sensor-inventory.md`, preencher `ctx-sim-on-ground` no `SyntheticFlightGenerator` e ajustar `SensorLayoutTests` (443 → 445) e `SensorRegistryTests` (compartilhamento intencional de `ctx-sim-on-ground` com `context_registry.json`).
- Ativar `JsonUnmappedMemberHandling.Disallow` em `WearRuleCatalog`, suportar `Direction` anulável para regras `Event` e introduzir `WearRuleActivation` (`sensors`, `minAbs`, `maxAbs`) em `WearRule.cs`, `WearRuleCatalog.cs` (com validação) e `PartWearEngine.cs` (gate só no caminho do sensor do addon, zerando duração/pico/faixa quando não satisfeito).
- Corrigir em `wear_rules.json` as 3 chaves erradas por substituição textual pura (`lossPctPerHour`, `minDurationSeconds`, `limitDirection`) e ajustar `sensors`/`activation`/`source` das 5 regras especificadas.
- Criar `SensoresRecTests.cs` com os 10 testes da spec + cobertura de validação/reset, validar build e suíte completa e atualizar `docs/sistemas/` e `docs/CHANGELOG.md`.

## O que foi feito
- `src/FlightCareer.Infrastructure/Data/sensor_registry.json`: adicionados `ctx-sim-on-ground` (`SIM ON GROUND`, `bool`, `airframe`) e `ctx-is-slew-active` (`IS SLEW ACTIVE`, `bool`, `airframe`) ao fim da lista (443 → 445 sensores), mantendo `context_registry.json` intacto.
- `docs/plans/sensor-inventory.md`: adicionada a entrada `IS SLEW ACTIVE` na seção 1 para manter consistência com `SensorRegistryTests`.
- `src/FlightCareer.Domain/Replay/Synthetic/SyntheticFlightGenerator.cs`: preenchido `ctx-sim-on-ground` com `onGround ? 1.0 : 0.0` nos frames gerados para não mascarar o fallback por ponto de contato nos testes sintéticos.
- `src/FlightCareer.Tests/Sensors/SensorLayoutTests.cs`: atualizadas as contagens de registro e blocos de `443` para `445` sensores (426 slots regulares em 1 motor; 446 com calibração; 666 em 4 motores).
- `src/FlightCareer.Tests/Sensors/SensorRegistryTests.cs`: permitido compartilhamento explícito apenas de `ctx-sim-on-ground` entre `context_registry.json` e `sensor_registry.json`, validando igualdade de `SimVar` e `Unit`.
- `src/FlightCareer.Domain/Parts/WearRule.cs`: adicionado record `WearRuleActivation(Sensors, MinAbs, MaxAbs)` e propriedade/parâmetro opcional `Activation` em `WearRule`.
- `src/FlightCareer.Domain/Parts/WearRuleCatalog.cs`: habilitado `UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow`, ajustado `WearRuleDto.Direction` para `LimitDirection?`, adicionado `WearRuleActivationDto` e validação de `Activation` em `ValidateActivation`.
- `src/FlightCareer.Domain/Parts/PartWearEngine.cs`: extraídos `TryGetSensorValue` e `IsActivationGateSatisfied` (com fallback `chave:{motor}` → `chave`), aplicando o gate apenas no ramo do sensor do addon (preservando `nativeOverstressActive`) e zerando rastreamento quando o gate não é satisfeito.
- `src/FlightCareer.Infrastructure/Data/wear_rules.json`: substituídas `lossPctPerHour` → `lossPerHourPct` (15x), `minDurationSeconds` → `minSeconds` (26x) e `limitDirection` → `direction` (24x) preservando formatação; atualizadas `gear_extended_overspeed_vle`, `gear_operation_overspeed_vlo`, `coolant_overheat`, `control_surface_abrupt_above_va` e `speedbrake_airspeed_vno_overspeed` conforme contrato.
- `src/FlightCareer.Tests/Parts/SensoresRecTests.cs`: adicionados os 10 testes exigidos na spec e 4 testes extras (reset de duração ao desativar o gate e validações de `Activation`).
- `docs/sistemas/sensores.md`, `docs/sistemas/desgaste-falhas.md`, `docs/CHANGELOG.md`: atualizados com o estado dos sistemas e registro da tarefa.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100% — build com 0 erros (14 avisos pré-existentes da solução; 0 avisos em `Domain`/`Tests`) e 1.383/1.383 testes aprovados.
- [x] `missions_golden.json` intacto — confirmado via `git diff --name-only` (não listado).
- [x] Zero ocorrências de `lossPctPerHour|minDurationSeconds|limitDirection` em `wear_rules.json` — confirmado via `Select-String` (`0` ocorrências).
- [x] Relatório declara "não testado no MSFS".
- [x] `docs/CHANGELOG.md`, `docs/sistemas/sensores.md` e `docs/sistemas/desgaste-falhas.md` atualizados.
- [x] Commit único na branch `fix/sensores-rec` com a mensagem exata da spec (sem push).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 14 avisos pré-existentes (0 avisos em `FlightCareer.Domain` e `FlightCareer.Tests`).
- `dotnet test src/FlightCareer.Tests`: 1.383 aprovados, 0 falhas, 0 ignorados (novos em `SensoresRecTests`: `LoadFromJson_ChaveDesconhecida_Lanca`, `CatalogoPadrao_PerdasEMinSegundosLidos`, `Va_CruzeiroSemComando_SemExcedencia`, `Va_DeflexaoTotal_Excedencia`, `Va_NoSolo_Ignorada`, `Speedbrake_SoComSpoilerAberto`, `TremRecolhido_SemVle`, `TremEstendido_Vle`, `TremEmTransito_Vlo`, `Layout_IncluiSoloESlew`, `Va_GateInterrompido_ZeraDuracaoAcumulada`, `Validate_ActivationEmRegraDeEvento_Lanca`, `Validate_ActivationSensorForaDeSensors_Lanca`, `Validate_ActivationLimitesInvalidos_Lanca`).

## Não testado
- Não testado no MSFS (leitura real de `SIM ON GROUND` e `IS SLEW ACTIVE` via SimConnect em voo/solo/slew, bem como gravação ao vivo no REC).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. Decisões pontuais tomadas para manter a suíte 100% verde sem quebrar invariantes existentes:
  1. `docs/plans/sensor-inventory.md` recebeu `IS SLEW ACTIVE` na seção 1 porque `SensorRegistryTests.Registry_NoSimVarOutsideInventory` exige que toda SimVar de `sensor_registry.json` conste no inventário.
  2. `SensorRegistryTests.Registry_Keys_AreUniqueAcrossBothFiles` passou a permitir `ctx-sim-on-ground` como chave compartilhada entre `context_registry.json` e `sensor_registry.json` (validando igualdade de `SimVar` e `Unit`), atendendo à spec que manteve `context_registry.json` intacto.
  3. `SyntheticFlightGenerator` passou a preencher `ctx-sim-on-ground` com `onGround ? 1.0 : 0.0` (sem isso, a inclusão da chave no `sensor_registry.json` deixava o valor padrão `0.0` nos voos sintéticos, sobrescrevendo o fallback de solo por ponto de contato).
