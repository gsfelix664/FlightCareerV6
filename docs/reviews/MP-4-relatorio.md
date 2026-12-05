# MP-4 — Combustível da rota inteira + reserva no briefing

**Branch:** feat/mp-4-combustivel-rota · **Commit:** (commit único desta entrega) · **Data:** 2026-12-05

## Plano (antes de codar)
- Criar `RouteFuelPlanner` em `FlightCareer.Domain.Missions` para simular o consumo perna a perna da rota ordenada com reserva de 45 min, detectar a primeira escala que exige abastecimento, calcular galões/custo, sinalizar `RefuelForbidden` (`RequireNoRefuel`), `ExtraAtOriginGal` e `RouteExceedsTank`.
- Adicionar helper puro `FindNoRefuelContractAtDeparture` no `RouteFuelPlanner` verificando contratos multi-escala com `Stops` e `RequireNoRefuel == true` presentes em `Onboard` na perna atual e na anterior.
- Criar os testes unitários em `src/FlightCareer.Tests/Missions/RouteFuelPlannerTests.cs` cobrindo todos os cenários da spec sem editar testes existentes.
- Integrar `RouteFuelPlanner` em `BriefingViewModel` e exibir o bloco "Combustível da rota" em `BriefingView.xaml` com `Font*` e formatação `PtBr`.
- Rodar `dotnet build` e `dotnet test` com saída filtrada, atualizar `CHANGELOG.md`, `combustivel.md`, `multipernas-manifesto.md` e commitar em `feat/mp-4-combustivel-rota`.

## O que foi feito
- `src/FlightCareer.Domain/Missions/RouteFuelPlanner.cs`: criado planejador puro de combustível da rota (`RouteFuelLeg`, `RouteFuelLegResult`, `RouteFuelPlan`, `RouteFuelPlanner.Plan` e `FindNoRefuelContractAtDeparture`), simulando perna a perna na ordem do manifesto, aplicando reserva de 45 min (`MissionDispatchEstimator.ReserveHours`) e padrões `DefaultFuelGph`/`DefaultCruiseKts` quando `<= 0`, calculando a primeira perna que exige abastecer (`FirstRefuelLegIndex`), `RefuelIcao`, `RefuelGal` (limitado ao tanque), `RefuelCost` (via `pricePerGalAt`), `RefuelForbidden`, `ExtraAtOriginGal` (0 se não couber no tanque) e `RouteExceedsTank`. Em `FindNoRefuelContractAtDeparture`, verifica `Stops.Count > 0 && RequireNoRefuel` para evitar falso positivo em contratos sem escalas cujo JSON desserializaria com o padrão `RequireNoRefuel = true`.
- `src/FlightCareer.Tests/Missions/RouteFuelPlannerTests.cs`: criados 9 testes unitários cobrindo os 7 casos exigidos pela spec + lista vazia + `FindNoRefuelContractAtDeparture`.
- `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`: montada a lista `_routeFuelLegs` e o dicionário `_refuelForbiddenContractTitleByLeg` em `RebuildItineraryAndValidateAsync()`, e atualizadas `RouteFuelSummaryText`, `RouteRefuelText`, `RouteRefuelWarning`, `RouteRefuelNeeded`, `HasRouteFuelInfo` e `HasRouteRefuelWarning` em `UpdateSelectedLegWbAndFuel()` usando `FuelPriceService.GetCurrentPrice` pelo tier de `RefuelIcao`.
- `src/FlightCareer.UI/Views/BriefingView.xaml`: adicionado o bloco `"COMBUSTÍVEL DA ROTA"` dentro do sub-cartão de combustível (após `FuelRangeWarning`), usando exclusivamente `Font*` (`FontCaption` e `FontBody`), cor verde/âmbar no status e vermelho (`#F87171`) no `RouteRefuelWarning`.
- `docs/CHANGELOG.md`, `docs/sistemas/combustivel.md`, `docs/plans/multipernas-manifesto.md`: atualizados conforme critérios de aceite.

## Critérios de aceite
- [x] Build 0 erros; testes 100 %, existentes sem edição — verificado via `dotnet build src/FlightCareer.slnx` (exit 0) e `dotnet test src/FlightCareer.Tests` (1.926/1.926 aprovados).
- [x] `missions_golden.json` igual — confirmado via `git status --short` (nenhuma alteração em `Golden/` ou testes existentes).
- [x] Relatório: o que não foi testado na tela/MSFS — registrado abaixo.
- [x] `docs/CHANGELOG.md` (`## 2026-12-05 - Combustível da rota no briefing (MP-4) (Gemini)`), `docs/sistemas/combustivel.md` e MP-4 marcada como feita em `docs/plans/multipernas-manifesto.md`.
- [x] Um commit: `feat(fuel): combustível da rota inteira e ponto de abastecimento no briefing (MP-4)` — executado na branch `feat/mp-4-combustivel-rota`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros (exit 0), sem novos avisos nos arquivos criados/editados.
- `dotnet test src/FlightCareer.Tests --nologo`: 1.926 aprovados, 0 falhas, 0 ignorados (novos: `Plan_ABordoCobreRota_SemAbastecimento`, `Plan_TerceiraPernaExigeAbastecer_IndicaIcaoGalõesECusto`, `Plan_AbastecimentoEmEscalaProibida_MarcaForbiddenEExtraNaOrigem`, `Plan_ExtraNaoCabeNoTanque_ExtraZero`, `Plan_RotaMaiorQueTanque_RouteExceedsTank`, `Plan_GphOuCruzeiroZero_UsaPadroes`, `Plan_RefuelGalLimitadoAoTanque`, `Plan_SemPernas_RetornaZerado`, `FindNoRefuelContractAtDeparture_PernaZeroSempreNulo_EscalaComRequireNoRefuelDetectada`).

## Não testado
- Renderização visual do bloco `"COMBUSTÍVEL DA ROTA"` em `BriefingView.xaml` na janela real do app (WPF), cores/quebras de linha e atualização dinâmica ao alterar combustível no Hangar/simulador ou reordenar pernas.
- Execução integrada com o MSFS / SimConnect.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. Nota de implementação: em `RouteFuelPlanner.FindNoRefuelContractAtDeparture`, exigiu-se `contract.Stops != null && contract.Stops.Count > 0` além de `contract.RequireNoRefuel` porque `MultiStopContractData.RequireNoRefuel` tem valor padrão `true` e JSONs de outros tipos de contrato (como `survey`) poderiam desserializar com `Stops` vazio e `RequireNoRefuel == true`.
