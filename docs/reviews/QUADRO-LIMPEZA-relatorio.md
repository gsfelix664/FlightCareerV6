# QUADRO-LIMPEZA — remover código sem uso do quadro antigo

**Branch:** chore/quadro-limpeza · **Commit:** <pendente> · **Data:** 2026-11-30

## Plano (antes de codar)
- Apagar `src/FlightCareer.Domain/Missions/MissionPinFan.cs` e `src/FlightCareer.Tests/Missions/MissionPinFanTests.cs`.
- Limpar `src/FlightCareer.Domain/Missions/MissionPinLayout.cs`, mantendo apenas `IsLocal`, `PointOfInterest`, `ExtractStopIcaos`, `RouteDisplay` e `ResolveLocalOperationLabel`, atualizando os comentários XML.
- Atualizar `src/FlightCareer.Tests/Missions/MissionPinLayoutTests.cs`: apagar os 19 casos dos membros removidos e reescrever os 2 testes de `PinLabel` (`StripIcao` e rótulos locais) contra `RouteDisplay`.
- Remover `MissionsDataGrid_PreviewKeyDown` e `using System.Windows.Input;` em `src/FlightCareer.UI/MainWindow.xaml.cs`.
- Atualizar `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`, validar com `dotnet build` e `dotnet test` e fazer o commit único na branch `chore/quadro-limpeza`.

## O que foi feito
- `src/FlightCareer.Domain/Missions/MissionPinFan.cs` e `src/FlightCareer.Tests/Missions/MissionPinFanTests.cs`: arquivos apagados após confirmar via `git grep` que não havia referências fora dos testes.
- `src/FlightCareer.Domain/Missions/MissionPinLayout.cs`: removidos os tipos e membros sem uso fora de testes (`MissionPinGroup`, `MissionPinInput`, `MissionPinPlacement`, `ScreenPin`, `PinCluster`, `MutableCluster`, `GroupOf`, `Place`, `Cluster`, `PinLabel` e `ClusterLabel`); mantidos `IsLocal` (usado em `FlightMapControl.xaml.cs`), `ExtractStopIcaos` e `RouteDisplay` (usados em `MissionDisplayItem.cs`), `PointOfInterest` (chamado por `RouteDisplay`) e `ResolveLocalOperationLabel` (privado, chamado por `RouteDisplay`), com comentários XML da classe e de `RouteDisplay` atualizados.
- `src/FlightCareer.Tests/Missions/MissionPinLayoutTests.cs`: removidos 19 casos de teste referentes aos membros apagados (`GroupOf_PorSubId` [8], `Place_*` [4], `Cluster_*` [1], `PinLabel_NaoLocal_UsaDestino` [1], `PinLabel_IdaEVoltaUmaEscala_MostraEscalaComRetorno` [1], `PinLabel_IdaEVoltaMultiEscalas_MostraPrimeiraMaisContagem` [1], `PinLabel_LocalSemPonto_MostraOrigemComRetorno` [1], `ClusterLabel_*` [2]); mantidos inalterados os testes de `IsLocal`, `PointOfInterest` e os 3 testes existentes de `RouteDisplay`; reescritos `PinLabel_StolLocal_MostraPistaStolComRetorno` como `RouteDisplay_StolLocal_MostraPistaStolNoItinerario` (cobrindo `StripIcao` em `ExtractStopIcaos` + `RouteDisplay`) e `PinLabel_LocalComPontoOperacional_MostraOperacaoNaoOrigem` como `RouteDisplay_LocalComPontoOperacional_MostraRotuloDaOperacao` (5 casos cobrindo `ResolveLocalOperationLabel` via `RouteDisplay`).
- `src/FlightCareer.UI/MainWindow.xaml.cs`: removido o handler morto `MissionsDataGrid_PreviewKeyDown` (confirmado sem referência em nenhum XAML) e o `using System.Windows.Input;` que ficou sem uso. `MissionsList_PreviewKeyDown` em `MissionsView.xaml.cs` foi preservado.
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: estado do sistema atualizado removendo a pendência de `QUADRO-LIMPEZA` e entrada registrada no histórico (`docs/sistemas/README.md` não citava os símbolos removidos e permaneceu inalterado).

## Critérios de aceite
- [x] Build 0 erros; testes 100 % — `dotnet build src/FlightCareer.slnx` saiu com código 0 (0 erros) e `dotnet test src/FlightCareer.Tests` passou com 1.530/1.530 aprovados.
- [x] Contagem de testes documentada — total antes: 1.557; removidos: 27 casos (8 de `MissionPinFanTests.cs` + 19 de `MissionPinLayoutTests.cs`, com 2 testes / 6 casos reescritos contra `RouteDisplay`); total depois: 1.530.
- [x] `git diff` restrito aos arquivos da spec + `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/reviews/QUADRO-LIMPEZA-relatorio.md` — verificado via `git status -s` e `git diff --stat`.
- [x] "Não testado no MSFS" declarado.

## Checklist de revisão (`ORQUESTRACAO.md`)
1. Escopo: verificado — apenas remoção de código morto do quadro antigo e cobertura preservada; nenhum arquivo fora do escopo (`FlightMapControl`, ViewModels, XAML, `missions_golden.json`, `docs/sistemas/README.md`) foi alterado.
2. Critérios de aceite: verificado — build, testes, `git grep` antes das remoções e `git status -s` executados após a última edição.
3. Regras de `AGENTS.md` › 5 e 6: verificado — nenhuma regra de SimConnect, banco, `IRandomSource` ou `catch {}` foi introduzida ou alterada.
4. Testes: verificado — cobertura de `StripIcao` (STOL) e `ResolveLocalOperationLabel` preservada contra `ExtractStopIcaos` e `RouteDisplay` com asserções de valor exato.
5. Build e testes: verificado — 0 erros de build (0 avisos novos nos arquivos alterados) e 1.530/1.530 testes aprovados.
6. CHANGELOG, sistema e declaração MSFS: verificado — `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados e seção "Não testado" preenchida.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: saída 0, **0 erros**, 85 avisos pré-existentes (0 avisos novos nos arquivos tocados).
- `dotnet test src/FlightCareer.Tests --nologo`: saída 0, **1.530 aprovados, 0 falhas, 0 ignorados** (antes: 1.557; removidos: 27 — 8 em `MissionPinFanTests.cs` e 19 em `MissionPinLayoutTests.cs`; reescritos: 2 testes / 6 casos contra `RouteDisplay`).

## Não testado
- Não testado no MSFS e não conferido visualmente na interface WPF do aplicativo.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida. `docs/sistemas/README.md` não mencionava `MissionPinFan`, `MissionPinLayout` ou `MissionsDataGrid_PreviewKeyDown`, portanto não precisou de edição.
