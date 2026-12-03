# CONTRATO-CICLO — Ciclo único do contrato aceito (carga, passageiros e escalas)

**Branch:** feat/contrato-ciclo · **Commit:** `feat(missoes): ciclo único do contrato aceito (CONTRATO-CICLO)` · **Data:** 2026-12-03

## Plano (antes de codar)
- Adicionar `OriginalOriginICAO`, `OriginalDistanceNM` e `OriginalExperienceGain` em `Mission` e no schema SQLite idempotente (`EnsureSchemaUpdatedAsync`).
- Criar `ContractLifecycle` no domínio puro (`CaptureOriginalSnapshot`, `ResolveOriginalOrigin`, `ResolveOriginalDistance`, `ReturnToBoard`, `HasMoved`, `CanCompleteOffFieldByGround`) e aplicar na aceitação (`MainViewModel`, `CareerSimulator`) e na devolução (`RemoveMission`, `returnToMarket`, `ProcessTotalLossAsync`).
- Parametrizar resgate/entrega terrestre em `airport_fees.json` (`recovery`) e `GroundServiceCalculator.CalculateRecoveryFee`, e parametrizar o raio do aeródromo (`airportRadiusNm: 1.5`, `largeAirportRadiusNm: 3.0`, `largeAirportRunwayFt: 8000`) em `component_catalog.json` + `AirportLandingResolver` + `ObjectiveCardBuilder`.
- Unificar o pouso fora de pista em `FlightService` mantendo contratos (entrega simples sem exigência junto ao destino a 50%), cobrando resgate (`"Transporte da aeronave"`) + taxas normais do aeródromo, preservando `FlightOutcome` e progresso anterior.
- Avaliar e atualizar `FlightMonitor` nos dois trechos (~1004 e ~1925) e em `FinalizeFlightAsync`, unificar `MainViewModel.RemoveMission`, adicionar testes completos da seção 4 e atualizar docs de sistema e CHANGELOG.

## O que foi feito
- `src/FlightCareer.Domain/Entities/Mission.cs` e `src/FlightCareer.Infrastructure/Persistence/AppDbContext.cs`: adicionadas as colunas `OriginalOriginICAO`, `OriginalDistanceNM` e `OriginalExperienceGain` e os respectivos `ALTER TABLE` idempotentes em `EnsureSchemaUpdatedAsync`.
- `src/FlightCareer.Domain/Missions/ContractLifecycle.cs`: criada classe estática pura para snapshot original na aceitação, resolução com fallback (`Original*` → `MultiLegContract.ResolveOriginalOrigin` → `OriginICAO` atual), devolução única via `ReturnToBoard` (reaproveitando `MultiLegContract.ApplyCancellation`, restaurando `OriginICAO`/`DistanceNM`/`ExperienceGain` originais, limpando `Original*` e preservando `RewardMoney`), `HasMoved` e `CanCompleteOffFieldByGround`.
- `src/FlightCareer.Infrastructure/Data/airport_fees.json`, `src/FlightCareer.Domain/Economy/AirportFeeCatalog.cs` e `src/FlightCareer.Domain/Economy/GroundServiceCalculator.cs`: adicionada seção `recovery` (`baseUsd: 300`, `perNmUsd: 10`, `offFieldDeliveryPayFactor: 0.5`), `RecoveryConfig` no catálogo e `CalculateRecoveryFee` com `CostMultiplier`.
- `src/FlightCareer.Infrastructure/Data/component_catalog.json`, `src/FlightCareer.Domain/Components/ComponentCatalog.cs`, `src/FlightCareer.Domain/Missions/AirportLandingResolver.cs` e `src/FlightCareer.Domain/Missions/ObjectiveCardBuilder.cs`: configurados `airportRadiusNm: 1.5`, `largeAirportRadiusNm: 3.0` e `largeAirportRunwayFt: 8000` e criada função pura `AirportLandingResolver.Resolve` (reutilizada por `ObjectiveCardBuilder.ResolveLandedIcao` e `FlightMonitor.FinalizeFlightAsync`).
- `src/FlightCareer.Application/DTOs/FlightOutcome.cs`, `src/FlightCareer.Application/Services/FlightService.cs` e `src/FlightCareer.Application/Simulation/CareerSimulator.cs`:
  - `FlightOutcome` ganhou `IsOffFieldLanding` e `RecoveryFee` (incluído em `NetProfit`).
  - `FlightService.ProcessFlightFinishAsync` passou a manter os contratos aceitos em pouso fora de pista (atualizando `OriginICAO` para o aeródromo mais próximo, capturando snapshot se ausente, preservando `ProgressData` sem contar escala e recalculando distância), concluindo por terra apenas contrato simples sem exigência junto ao destino (`0.5×` pagamento), mantendo multi-perna e contratos com exigência aceitos sem concluir, e cobrando `"Transporte da aeronave"` + taxas normais do aeródromo (saldo podendo ficar negativo).
  - `returnToMarket` e `ProcessTotalLossAsync` unificados com `ContractLifecycle.ReturnToBoard`.
  - `CareerSimulator` grava `CaptureOriginalSnapshot` ao aceitar missão.
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: `AcceptSelectedMissionsAsync` grava `CaptureOriginalSnapshot`; `StageMissionStateAsync` copia `Original*`; `RemoveMission` unificado via `ContractLifecycle.ReturnToBoard` (só adiciona a `AvailableMissions` se a origem original for o aeroporto atual, com aviso coerente quando já houve movimento); `OnFlightFinished` exibe `"POUSO FORA DE PISTA"` e recarrega estado do piloto quando `IsOffFieldLanding`.
- `src/FlightCareer.UI/Services/FlightMonitor.cs`:
  - **Trecho ~1925 (`UpdateHangarStateAsync` durante o voo):** removida a reescrita de `CurrentLocationICAO`/`CurrentAirportICAO` e de `OriginICAO`/`DistanceNM` de missões durante o voo a cada 60 s, mantendo apenas o salvamento de combustível, condições, inspeções e peças. **Decisão:** em voo o avião ainda não pousou; reescrever posição/origem a cada minuto corrompia a origem dos contratos antes do `FlightService` e criava risco de dessincronia.
  - **Trecho ~1004 (`CancelMonitoringAsync`):** quando o monitoramento é cancelado após movimento e grava `CurrentLocationICAO` da aeronave e `CurrentAirportICAO` do piloto no aeroporto mais próximo, **todos** os contratos aceitos (`dbMission.IsAccepted`, simples ou multi-perna) acompanham o avião para `currentIcao` (capturando `Original*` antes, preservando `ProgressData` e recalculando `DistanceNM` pela rota restante em multi-perna). **Decisão:** garante que nenhum contrato aceito fique em lugar diferente do avião.
  - **Trecho ~2010 (`FinalizeFlightAsync` e `LoadDestinationCandidateAirports`):** unificados os ramos de aeroportos próximos (±1°) e busca global usando `AirportLandingResolver.Resolve` com `LongestRunwayFt` e `_catalog.Landing` (sem forçar fora de pista no ramo global).
- Testes e documentação: adicionados `ContractLifecycleTests.cs` e `AirportLandingResolverTests.cs`; atualizados `FlightServiceOffFieldLandingTests.cs`, `FlightFinishTotalLossTests.cs` e `AirportFeeTests.cs`; atualizados `docs/sistemas/missoes-quadro.md`, `docs/sistemas/voo-integridade.md`, `docs/sistemas/economia-dificuldade.md` e `docs/CHANGELOG.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros (`BUILD_EXIT=0`, 0 avisos novos nos arquivos alterados).
- [x] `dotnet test src/FlightCareer.Tests`: 100 % aprovados (1.816/1.816, 0 falhas, 0 pulados).
- [x] `missions_golden.json` inalterado (`git diff --stat` vazio).
- [x] Documentação atualizada (`missoes-quadro.md`, `voo-integridade.md`, `economia-dificuldade.md` e `CHANGELOG.md`).
- [x] Commit único `feat(missoes): ciclo único do contrato aceito (CONTRATO-CICLO)` na branch `feat/contrato-ciclo`, sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx --no-incremental -v q -nologo`: 0 erros, 0 avisos novos.
- `dotnet test src/FlightCareer.Tests --no-build --nologo`: 1.816 aprovados, 0 falhas, 0 pulados (novos em `ContractLifecycleTests` [9], `AirportLandingResolverTests` [9 casos/teorias], `FlightServiceOffFieldLandingTests` [2 novos + 1 atualizado] e `AirportFeeTests` [1]).

## Não testado
- Não testado no MSFS (execução de voo real no simulador, pouso real dentro/fora dos raios de 1,5/3,0 NM, `CancelMonitoringAsync` e `UpdateHangarStateAsync` com SimConnect ativo).
- Não testado interativamente na interface WPF (`MainViewModel.RemoveMission` e diálogos/overlays de pouso fora de pista).

## Dúvidas e decisões para o revisor
- Nenhuma.
