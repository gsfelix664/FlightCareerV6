# BRIEF-EFB-2 — Briefing no estilo EFB (parte 2: tela, estilos compartilhados e destaque no mapa)

**Branch:** `feat/brief-efb-2` · **Commit:** (registrado neste commit na branch `feat/brief-efb-2`) · **Data:** 2026-11-29

## Plano (antes de codar)
- Mover `QuadroScrollThumb`, `QuadroScrollPage` e o estilo implícito de `ScrollBar` de `Views/MissionsView.xaml` para `Themes/Quadro.xaml` e mesclá-lo em `App.xaml`, registrando também `FractionToGridLengthConverter`.
- Criar `FractionToGridLengthConverter`, `BriefingContractItem` (cartões expansíveis com `MissionInfoCard` e `CoordinatePoints`) e adicionar `IsSelected` em `FlightLegModel`.
- Atualizar `BriefingViewModel` com `AcceptedContracts`, sincronização de `IsSelected` com `SelectedLeg` e propriedades auxiliares de W&B/combustível (`WbRemainderFraction`, `FuelTankRemainderFraction`, `HasFuelRangeWarning`, `WbLegPrefix`, `WbLegRouteHighlight`), removendo `CopyWandBButton*`/`IsWandBAlreadySynced` e preservando `ChecklistItems`/`GatekeeperSummary*`/`CopyPreFlightWeightsCommand` por uso ativo em `DebugOverlayWindow.xaml`.
- Adicionar `SelectedLegNumber` em `FlightMapControl.xaml.cs` para destacar a perna selecionada (`StrokeThickness = 3.5`, `Opacity = 1.0`) e atenuar as demais (`1.8`, `0.45`) sem reenquadrar a câmera.
- Reescrever `BriefingView.xaml` no layout EFB (`25* | 45* | 30*` com dois `GridSplitter` e rodapé fixo), validar build e testes, atualizar documentação e commitar na branch `feat/brief-efb-2`.

## O que foi feito
- `src/FlightCareer.UI/Themes/Quadro.xaml`: criados os estilos de rolagem (`QuadroScrollThumb`, `QuadroScrollPage` e `ScrollBar` implícito) extraídos de `MissionsView.xaml`.
- `src/FlightCareer.UI/App.xaml`: adicionado `<ResourceDictionary.MergedDictionaries>` apontando para `Themes/Quadro.xaml` e registrado `FractionToGridLengthConverter`.
- `src/FlightCareer.UI/Views/MissionsView.xaml`: removidos apenas os estilos de rolagem movidos para `Themes/Quadro.xaml` (linhas 104–167 originais).
- `src/FlightCareer.UI/Utils/FractionToGridLengthConverter.cs`: criado conversor `double` → `GridLength(..., GridUnitType.Star)` para barras proporcionais.
- `src/FlightCareer.UI/ViewModels/BriefingContractItem.cs`: criado item de exibição para contratos aceitos com índice `#n`, selo de tipo, rota `ORIGEM ➔ DESTINO`, peso, carga/título, pagamento, estado `IsExpanded` (`ToggleExpandedCommand`), `InfoCard` e `CoordinatePoints`.
- `src/FlightCareer.UI/ViewModels/FlightLegModel.cs`: adicionada a propriedade observável `IsSelected`.
- `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`:
  - Removidas `CopyWandBButtonText`, `CopyWandBButtonBg`, `CopyWandBButtonBorder`, `CopyWandBButtonColor` e `IsWandBAlreadySynced` (0 usos fora do VM).
  - Mantidas `ChecklistItems`, `GatekeeperSummary*`, `CopyPreFlightWeightsCommand`, `TowEnvelopeColor` e `CalculatedTotalWeight` porque `Views/DebugOverlayWindow.xaml` (fora do escopo) ainda faz binding neles.
  - Adicionada `AcceptedContracts` preenchida em `RebuildItineraryAndValidateAsync` preservando `IsExpanded` por `Mission.Id`, e sincronizado `leg.IsSelected` com `SelectedLeg`.
  - Adicionadas `WbRemainderFraction`, `FuelTankRemainderFraction`, `HasFuelRangeWarning`, `WbLegPrefix` e `WbLegRouteHighlight` notificadas em `UpdateSelectedLegWbAndFuel()`.
- `src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs`: adicionada a DependencyProperty `SelectedLegNumber` (padrão `0`), callback `OnSelectedLegNumberChanged` chamando `UpdateMultiLegRoute(reframe: false)` e destaque visual da perna selecionada (`StrokeThickness = 3.5`, `Opacity = 1.0`, `ZIndex = 90`) vs. demais (`1.8`, `0.45`, `ZIndex = 80`), preservando o comportamento anterior quando `SelectedLegNumber <= 0`.
- `src/FlightCareer.UI/Views/BriefingView.xaml`: reescrita completa no layout EFB em 3 colunas (`25* | 45* | 30*`) com dois `GridSplitter`, painéis da esquerda (`CONTRATOS ACEITOS` expansíveis + `Descartar ✕` e `ROTEIRO MULTI-LEG` clicável com nó final `Destino final`), centro (mapa com `SelectedLegNumber` + painel compacto `METEOROLOGIA & PISTA`), direita (`WEIGHT & BALANCE` da `SelectedLeg` com barra segmentada OEW/Payload/FOB, bloco de combustível somente leitura com botão `Ir ao Hangar` e `TELEMETRY GATEKEEPER (SIMCONNECT)` em 4 itens) e rodapé financeiro/XP com botão único de monitoramento (`StartFlightCommand`), sem cabeçalho/"Novo voo"/faixa de status/"sandbox".
- `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md`: atualizados com o estado da `BRIEF-EFB-2`.

## Critérios de aceite
- [x] Critério 1: `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100 % (1.553/1.553 aprovados).
- [x] Critério 2: `missions_golden.json` inalterado (conferido com `git diff --stat`).
- [ ] Critério 3: capturas de tela da tela do briefing (com e sem simulador) e do quadro antes/depois não foram geradas porque esta execução ocorre em modo não interativo em um worktree sem `flightcareer.db` populado na pasta de saída (`src/FlightCareer.UI/bin/Debug/net10.0-windows/`).
- [x] Critério 4: seção "Não testado" declara explicitamente o que depende do MSFS, do METAR ao vivo e da conferência visual na tela.
- [x] Critério 5: `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados (`xp-fases.md` já havia sido atualizado na `BRIEF-EFB-1`).
- [x] Critério 6: commit único `feat(briefing): tela EFB, estilos compartilhados e destaque da perna no mapa (BRIEF-EFB-2)` na branch `feat/brief-efb-2` com `git add` apenas dos arquivos da tarefa, sem push.

## Checklist de revisão (`docs/agents/ORQUESTRACAO.md`)
- [x] 1. Escopo: somente o que a § 4 (`BRIEF-EFB-2`) pede; `SimTelemetry.cs`, `SimConnectService.cs`, `FlightMonitor.cs`, `ComponentFlightSession.cs`, `SimFailureActuator.cs`, `FlightService.cs`, `XpCalculator`, `BriefingLegPlanner` e o banco não foram alterados; `MissionsView.xaml` teve apenas a remoção dos 3 estilos movidos para `Themes/Quadro.xaml`.
- [x] 2. Critérios de aceite: itens 1, 2, 4, 5 e 6 verificados diretamente; item 3 não executável neste ambiente (justificado acima).
- [x] 3. Regras de `AGENTS.md` › 5 e 6: sem alteração de SimVars/eventos/banco/`IRandomSource`; sem `catch {}` vazio; nenhuma ocorrência da palavra `sandbox` em `BriefingView.xaml` ou `BriefingViewModel.cs` (conferido via `git grep`).
- [x] 4. Testes novos: não há lógica nova de Domain nesta parte (§ 4.3); os 1.553 testes existentes passaram 100 %.
- [x] 5. Build 0 erros; testes 100 % (1.553/1.553).
- [x] 6. `CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados; "não testado no MSFS" declarado abaixo.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos nos arquivos alterados (apenas os 5 avisos pré-existentes em `MainViewModel.cs` e `FlightMonitor.cs`).
- `dotnet test src/FlightCareer.Tests --no-build`: 1.553 aprovados, 0 falhas, 0 ignorados (`FlightCareer.Tests.dll`, net10.0).

## Não testado
- Não testado no MSFS: validação ao vivo dos 4 itens do `Telemetry gatekeeper` (`GateItems`) com telemetria real do SimConnect e alternância para o modo monitoramento ativo (`CANCELAR VOO`).
- Não testado ao vivo: consulta real de METAR na API da NOAA e renderização de `OriginWeather`/`DestWeather` no painel de meteorologia e pista.
- Não testado visualmente na tela (sem capturas `BRIEF-EFB-2-*.png`): renderização WPF do novo `BriefingView.xaml`, comportamento visual dos `GridSplitter`, destaque de perna no `FlightMapControl` e conferência visual de `MissionsView.xaml` após mover os estilos de rolagem para `Themes/Quadro.xaml`.

## Dúvidas e decisões para o revisor
- **Propriedades legadas no `BriefingViewModel.cs`:** `git grep` apontou que `src/FlightCareer.UI/Views/DebugOverlayWindow.xaml` (fora do escopo da `BRIEF-EFB-2`) ainda faz binding em `Briefing.GatekeeperSummary*` (linhas 951–956), `Briefing.CopyPreFlightWeightsCommand` (linha 1011), `Briefing.ChecklistItems` (linha 1015), `Briefing.TowEnvelopeColor` e `Briefing.CalculatedTotalWeight` (linhas 998–999). Por isso, foram removidas apenas `CopyWandBButtonText`, `CopyWandBButtonBg`, `CopyWandBButtonBorder`, `CopyWandBButtonColor` e `IsWandBAlreadySynced` (0 usos externos), mantendo aquelas propriedades para não quebrar o HUD overlay em runtime.
- **Capturas de tela (critério 3):** este ambiente de execução não interativo não dispõe de `flightcareer.db` populado na pasta de saída do worktree, inviabilizando capturas fiéis do quadro e do briefing sem criar dados sintéticos no banco.
