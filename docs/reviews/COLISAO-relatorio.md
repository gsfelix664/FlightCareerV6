# COLISAO — Colisão por parada brusca com dano frontal proporcional

**Branch:** feat/colisao · **Commit:** `feat(voo): dano frontal em colisão com obstáculo (COLISAO)` · **Data:** 2026-12-03

## Plano (antes de codar)
- Adicionar os limites de detecção em `LandingSettings` (`ImpactSpeedLossKnots`, `ImpactWindowSec`, `ImpactConfirmSec`, `ImpactRearmSec`), a classe `ImpactSettings` e a seção `impact` em `component_catalog.json` / `ComponentCatalog.cs`.
- Adicionar `engineLayout` (`nose` | `wing` | `aft`) aos 22 blueprints de `blueprints.json` e expor `EngineLayout` e `KnownEngineLayouts` em `HangarBlueprints.cs`.
- Criar `ImpactDetector` (Domain puro) para detectar paradas bruscas em `FastFlightSample` sem perder a prioridade do `TouchdownDetector`.
- Criar `ImpactDamageModel` (Domain puro) e `PartFlightSession.ProcessImpact` para aplicar dano frontal proporcional às peças instaladas segundo o layout do motor.
- Cadastrar `COLLISION_INSPECTION` em `InspectionTexts`, revelar as peças do layout em `InspectionReveal.PartIdsFor` e integrar `HandleImpact` e `CONFIG_SIM` em `FlightMonitor.cs`.
- Criar `ImpactDetectorTests`, `ImpactDamageModelTests`, expandir `HangarBlueprintsTests`, `InspectionRevealTests` e `DefectTextTests`, atualizar docs e validar build e testes.

## O que foi feito
- `src/FlightCareer.Domain/Components/ComponentCatalog.cs` e `src/FlightCareer.Infrastructure/Data/component_catalog.json`: adicionados `impactSpeedLossKnots` (20,0), `impactWindowSec` (0,5), `impactConfirmSec` (1,0), `impactRearmSec` (5,0) em `landing` e a seção `impact` (`fullDamageKnots`: 60,0, `common`, `byLayout` para `nose`, `wing` e `aft`), com validação de `fullDamageKnots > 0` e valores não negativos.
- `src/FlightCareer.Infrastructure/Data/blueprints.json` e `src/FlightCareer.Domain/Parts/HangarBlueprints.cs`: incluído `engineLayout` em todos os 22 blueprints (`nose`, `wing`, `aft`), propriedade `AircraftBlueprint.EngineLayout` e conjunto `KnownEngineLayouts`.
- `src/FlightCareer.Domain/Components/ImpactDetector.cs`: detector puro de parada brusca por `GroundSpeed` (`MaxSampleGapSec = 0,25`), confirmação por 1,0 s sem recuperação acima de `(maior − limite/2)`, escala por `max(1, simRate)`, exigência de queda de `IndicatedKnots` no ar, descarte em `motionPaused` / salto > 0,25 s, ignore de NaN/infinito e rearme após 5 s sem perda brusca.
- `src/FlightCareer.Domain/Parts/ImpactDamageModel.cs` e `src/FlightCareer.UI/Services/PartFlightSession.cs`: cálculo proporcional (`clamp(perda / fullDamageKnots, 0, 1)`), dano em todas as peças instaladas (inclusive todos os motores para peças `perEngine`), marcação de quebra (`Health = 0`, `IsBroken = true`, `BrokenAtUtc`) quando saúde ≤ 0, ignorando peças já quebradas, e validação contra `parts_catalog.json`.
- `src/FlightCareer.Domain/Services/InspectionTexts.cs`, `src/FlightCareer.Domain/Parts/InspectionReveal.cs` e `src/FlightCareer.UI/ViewModels/HangarViewModel.cs`: entrada `COLLISION_INSPECTION` em `InspectionTexts`, revelação das peças da lista do layout em `InspectionReveal.PartIdsFor` e passagem do layout em `HangarViewModel.RevealInspectedParts`.
- `src/FlightCareer.UI/Services/FlightMonitor.cs`: instância/reset de `_impact` nos mesmos pontos de `_touchdown`, execução em `OnFastFlight` após `_touchdown` (com retorno se `_impactCrashHandled`), `motionPaused` cobrindo pausa/slew/freezes, `HandleImpact` sem acionar perda total (`COLISAO`, `COLISAO_TRACE`, `_parts.ProcessImpact`, `SyncComponents`, `SyncLegacyConditions`, `COLLISION_INSPECTION` grounding e alerta) e log `CONFIG_SIM` (`IsCrashDetectionOn`).
- `src/FlightCareer.Tests/Components/ImpactDetectorTests.cs`, `src/FlightCareer.Tests/Parts/ImpactDamageModelTests.cs`, `src/FlightCareer.Tests/Parts/HangarBlueprintsTests.cs`, `src/FlightCareer.Tests/Parts/InspectionRevealTests.cs`, `src/FlightCareer.Tests/Components/DefectTextTests.cs`: cobertura completa dos cenários da spec.
- `docs/sistemas/voo-integridade.md`, `docs/sistemas/simconnect.md` e `docs/CHANGELOG.md`: documentação atualizada.

## Critérios de aceite
- [x] Build 0 erros — `dotnet build src/FlightCareer.slnx -v q -nologo` encerrou com código 0 e 0 erros.
- [x] Testes 100% — `dotnet test src/FlightCareer.Tests` aprovou 1.744 de 1.744 testes (0 falhas, 0 pulados).
- [x] `missions_golden.json` igual — não modificado e `MissionCatalogEquivalenceTests` aprovado dentro da suíte completa.
- [x] Documentação e CHANGELOG — `docs/sistemas/voo-integridade.md`, `docs/sistemas/simconnect.md` e `docs/CHANGELOG.md` atualizados com `(COLISAO) (Gemini)`.
- [x] Commit único na branch `feat/colisao` — `feat(voo): dano frontal em colisão com obstáculo (COLISAO)`, sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos.
- `dotnet test src/FlightCareer.Tests`: 1.744 aprovados, 0 falhas, 0 pulados (novos: 13 casos em `ImpactDetectorTests`, 7 casos em `ImpactDamageModelTests`, +1 caso em `HangarBlueprintsTests`, +1 caso em `InspectionRevealTests` e asserções de `COLLISION_INSPECTION` em `DefectTextTests`).

## Não testado
- não testado no MSFS (integração ao vivo do `FlightMonitor.OnFastFlight` / `HandleImpact` com o simulador e exibição visual do alerta/inspeção no app WPF).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante.
- Nota: na inspeção paga (`HangarViewModel.RevealInspectedParts`), passamos o `engineLayout` do blueprint da aeronave para `InspectionReveal.PartIdsFor`; caso `PartIdsFor` seja chamado sem `engineLayout`, ele devolve a união das listas de `impact`.
