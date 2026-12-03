# BRIEF-PERNAS — Briefing com contratos combinados e retomada

**Branch:** fix/brief-pernas · **Commit:** `fix(briefing): pernas com contratos combinados e retomada (BRIEF-PERNAS)` · **Data:** 2026-12-03

## Plano (antes de codar)
- Atualizar `BriefingLegPlan` em `Domain/Missions/BriefingLegPlanner.cs` para incluir `IReadOnlyList<Mission> Delivered` e `IReadOnlyList<Mission> Onboard` (mantendo `Mission` como principal e `ReadStops` inalterado).
- Em `BriefingLegPlanner.Plan`: agrupar contratos simples com mesma origem/destino (sem absorver nem ser absorvido por multi-perna), propagar `Onboard` da origem da rota ou aeródromo intermediário de embarque até a entrega e pular escalas concluídas com `MissionProgressCodec` + `MultiLegContract.RemainingStops`.
- Atualizar `BriefingViewModel.cs` para usar `plan.Onboard` no cálculo de PAX/carga/payload/TOW/% MTOW, `plan.Delivered` no texto de desembarque/recompensa/título (`"N contratos"` se > 1) e taxas em `BriefingLandingInput` com PAX entregues por pouso, mantendo fichas/coordenadas/remoção por contrato.
- Adicionar testes unitários em `BriefingLegPlannerTests.cs` cobrindo todos os cenários da spec, atualizar `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`, rodar build/testes filtrados e registrar relatório final.

## O que foi feito
- `src/FlightCareer.Domain/Missions/BriefingLegPlanner.cs`:
  - `BriefingLegPlan` recebeu `IReadOnlyList<Mission> Delivered` e `IReadOnlyList<Mission> Onboard` mantendo `Mission` como contrato principal; `ReadStops` permanece retornando todas as escalas de `ContractData`.
  - Adicionados helpers privados `IsMultiStopContract`, `ReadCompletedStops` (via `MissionProgressCodec.Deserialize`) e `ReadRemainingStops` (via `MultiLegContract.RemainingStops`).
  - `Plan` passou a usar `DraftLeg` interno em 3 fases: (1) locais na origem (`!IsMultiStopContract`); (2) encadeamento e agrupamento de contratos simples com mesma origem/destino (ou já embarcados ao passar pela origem rumo ao mesmo destino), sem que multi-perna absorva simples nem seja absorvido, e pulando escalas concluídas com geração de 1 perna até o destino quando todas as escalas foram concluídas; (3) cálculo de `Onboard` do embarque (origem da rota ou aeródromo intermediário de embarque) até a perna de entrega.
- `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`:
  - `RebuildItineraryAndValidateAsync` calcula `onboardPax`/`onboardCargo`/`legPayload`/TOW/% MTOW pela soma de `plan.Onboard`, texto de desembarque e recompensa pela soma de `plan.Delivered`, e `BriefingLandingInput` com `deliveredPax` e `plan.Delivered.Count > 0` uma vez por perna/pouso.
  - Título da perna usa `$"{plan.Delivered.Count} contratos"` quando `plan.Delivered.Count > 1` e `plan.Mission?.Title ?? fallbackTitle` caso contrário.
  - Coordenadas e `MissionInfoCard` são preenchidos em `missionCoordsById`/`missionInfoCardById` para todos os contratos em `legMissions`, enquanto `AcceptedContracts` continua montando um `BriefingContractItem` individual para cada contrato em `AcceptedMissions` (garantindo ficha, coordenadas e remoção via `RemoveMissionCommand`).
- Auditoria de todos os usos de `AssociatedMission`:
  - `src/FlightCareer.UI/ViewModels/FlightLegModel.cs`: linhas 33 (`[ObservableProperty] private Mission? _associatedMission;`), 39 (`HasAssociatedMission => AssociatedMission != null`) e 43 (`OnAssociatedMissionChanged`).
  - `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`: linha 630 (`AssociatedMission = plan.Mission`).
  - Nenhum uso em `BriefingView.xaml` ou `FlightMapControl.xaml.cs`: cartões expansíveis (`InfoCard`), coordenadas (`CoordinatePoints`) e remoção (`Descartar ✕` ligado a `RemoveMissionCommand`) ficam em `AcceptedContracts`, populado diretamente a partir de `AcceptedMissions`.
- `src/FlightCareer.Tests/Missions/BriefingLegPlannerTests.cs`: mantidos os 10 testes existentes e adicionados 9 casos (`[Fact]`/`[Theory]`) cobrindo todos os cenários da spec.
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: estado do sistema e histórico atualizados.

## Critérios de aceite
- [x] `BriefingLegPlan` com `Delivered` e `Onboard` mantendo `Mission` como principal — verificado em `BriefingLegPlanner.cs` e testes.
- [x] Agrupamento de contratos simples com mesma origem/destino, sem absorção por/de multi-perna — verificado em `Plan_DoisContratosMesmaOrigemEDestino_AgrupaEmUmaPerna` e `Plan_MultiPernaComTrechoCoincidente_NaoAbsorveSimples`.
- [x] Carga a bordo desde a origem ou a partir de aeródromo intermediário — verificado em `Plan_ContratosMesmaOrigemDestinosDistintos_CarregaCargaSeguindoABordo` e `Plan_ContratoIntermediario_SoFicaABordoAPartirDoEmbarque`.
- [x] Pular escalas concluídas em `Plan` mantendo `ReadStops` intacto (incluindo 0/1/2 escalas feitas) — verificado em `Plan_TrianguloRetomado_PulaEscalasConcluidasSemAlterarReadStops`.
- [x] `BriefingViewModel` com `Onboard`/`Delivered`, `BriefingLandingInput` por pouso, título `"N contratos"`, auditoria de `AssociatedMission` — verificado no código e build.
- [x] Cenários atuais inalterados, build 0 erros, testes 100%, docs e CHANGELOG atualizados — verificado abaixo.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: 1.792 aprovados, 0 falhas, 0 ignorados (`TEST_EXIT=0`). Novos casos em `BriefingLegPlannerTests`:
  - `Plan_DoisContratosMesmaOrigemEDestino_AgrupaEmUmaPerna`
  - `Plan_MultiPernaComTrechoCoincidente_NaoAbsorveSimples`
  - `Plan_ContratosMesmaOrigemDestinosDistintos_CarregaCargaSeguindoABordo`
  - `Plan_TrianguloRetomado_PulaEscalasConcluidasSemAlterarReadStops(0/1/2)`
  - `Plan_ContratoIntermediario_SoFicaABordoAPartirDoEmbarque`
  - `Plan_MesmoDestinoDeOrigensDistintas_NaoAgrupaIndevidamente`
  - `Plan_ContratoUnico_PreencheDeliveredEOnboard`

## Não testado
- Comportamento visual da tela `BriefingView.xaml` com múltiplos contratos agrupados, retomada ao vivo e integração no MSFS.

## Dúvidas e decisões para o revisor
- Sem dúvidas em aberto.
- Decisão registrada: quando há dois contratos simples que saem de pontos visitados na rota rumo ao mesmo destino (ex.: `SBAA→SBBB`, `SBAA→SBCC` e `SBBB→SBCC`), a perna `SBBB→SBCC` agrupa ambos em `Delivered`, mantendo o primeiro em `Onboard` desde `SBAA` e evitando perna duplicada; quando as origens são distintas sem passar pela segunda origem (ex.: `SBAA→SBCC` e `SBBB→SBCC`), permanecem em pernas separadas.
- Nota sobre multi-perna: na ordem `[simples (SBMT→SBSJ), multi-perna (SBMT→[SBSJ]→SBMT)]`, `Plan` preserva o comportamento existente de descartar o hop redundante `SBSJ` quando `currentHop` já está em `SBSJ`, mantendo `mSimples` e `mMulti` sem absorção mútua (`Delivered = [mSimples]` na perna 1 e `[mMulti]` na perna 2; `mMulti` em `Onboard` na perna 1).
