# QUADRO-MAPA-5D — Ajustes do quadro: barra de rolagem fina, divisores arrastáveis e enquadramento inicial na origem

**Branch:** `feat/quadro-mapa-5d` · **Commit:** `feat(missions): rolagem, divisores e enquadramento inicial do quadro (QUADRO-MAPA-5D)` · **Data:** 2026-11-29

## Plano (antes de codar)
- Acrescentar `RadarFrame`, `FrameMarginFactor`, `FrameMinHalfSpanDeg` e `FrameAroundOrigin` em `src/FlightCareer.Domain/Missions/MissionRadarLayout.cs`, além dos 5 testes unitários em `src/FlightCareer.Tests/Missions/MissionRadarLayoutTests.cs`.
- Editar `src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs` exclusivamente conforme § 4.2 (`_initialBoardFramePending`, `InitMap`, `FlightMapControl_IsVisibleChanged`, chamada em `RebuildRadarAirports` e `TryApplyInitialBoardFrame`).
- Editar `src/FlightCareer.UI/Views/MissionsView.xaml` conforme § 4.3 (estilos implícitos de `ScrollBar`, 5 colunas `460/12/*/12/440` com mínimos `300/260/360`, remoção das margens externas e inclusão dos 2 `GridSplitter`).
- Validar com `dotnet build`, `dotnet test` (saída filtrada), conferir `missions_golden.json` inalterado e o diff exato de `FlightMapControl.xaml.cs`.
- Atualizar `docs/sistemas/missoes-quadro.md`, `docs/CHANGELOG.md`, concluir este relatório e criar o commit único na branch `feat/quadro-mapa-5d`.

## O que foi feito
- `src/FlightCareer.Domain/Missions/MissionRadarLayout.cs`: adicionados `RadarFrame`, `FrameMarginFactor` (`1.15`), `FrameMinHalfSpanDeg` (`0.25`) e `FrameAroundOrigin` (centrado na origem, ignorando `IsOrigin == true`, limitando latitude em `[-85, 85]` e normalizando `Δlon` para `[-180, 180]`).
- `src/FlightCareer.Tests/Missions/MissionRadarLayoutTests.cs`: acrescentados os 5 testes unitários especificados na § 5.
- `src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs`: aplicadas exclusivamente as alterações da § 4.2 (`_initialBoardFramePending`, handlers de visibilidade e cancelamento por interação no `InitMap`, `FlightMapControl_IsVisibleChanged`, chamada no fim de `RebuildRadarAirports` e `TryApplyInitialBoardFrame`).
- `src/FlightCareer.UI/Views/MissionsView.xaml`: adicionados `QuadroScrollThumb`, `QuadroScrollPage` e estilo implícito de `ScrollBar` em `UserControl.Resources`; convertidas as colunas para `460 (MinWidth 300) | 12 | * (MinWidth 260) | 12 | 440 (MinWidth 360)`; removidas `Margin="0,0,10,0"` da lista e `Margin="10,0,0,0"` do painel direito; adicionados os dois `GridSplitter` nas colunas 1 e 3 com alça `⋮` e cursor `SizeWE`.
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: atualizados conforme critério 6.

### `git diff --stat` (código alterado antes de docs)
```text
 src/FlightCareer.Domain/Missions/MissionRadarLayout.cs |  38 ++++++
 src/FlightCareer.Tests/Missions/MissionRadarLayoutTests.cs |  87 +++++++++++++
 src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs     |  39 ++++++
 src/FlightCareer.UI/Views/MissionsView.xaml            | 140 +++++++++++++++++++--
 4 files changed, 294 insertions(+), 10 deletions(-)
```

## Diff de `FlightMapControl.xaml.cs` (§ 4.2)
```diff
diff --git a/src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs b/src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs
index 8704a87..18c686b 100644
--- a/src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs
+++ b/src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs
@@ -36,6 +36,7 @@ namespace FlightCareer.UI.Utils
         private IReadOnlyList<RadarAirport> _radarAirports = Array.Empty<RadarAirport>();
         private readonly List<INotifyPropertyChanged> _subscribedMissionItems = new List<INotifyPropertyChanged>();
         private bool _rebuildPlacementsPending;
+        private bool _initialBoardFramePending;
         private readonly List<GMapRoute> _batchMissionRoutes = new List<GMapRoute>();
         private readonly List<GMapMarker> _contractMarkers = new List<GMapMarker>();
         private readonly List<GMapRoute> _contractRoutes = new List<GMapRoute>();
@@ -158,6 +159,9 @@ namespace FlightCareer.UI.Utils
             MainMap.OnMapZoomChanged += MainMap_OnMapZoomChanged;
             // handledEventsToo: o GMap trata o botão esquerdo (arrasto) antes dos handlers comuns
             MainMap.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler(MainMap_BackgroundMouseDown), true);
+            IsVisibleChanged += FlightMapControl_IsVisibleChanged;
+            MainMap.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => _initialBoardFramePending = false), true);
+            MainMap.PreviewMouseWheel += (_, _) => _initialBoardFramePending = false;
 
             // Criar marcador da aeronave
             _aircraftMarker = new GMapMarker(new PointLatLng(0, 0))
@@ -172,6 +176,19 @@ namespace FlightCareer.UI.Utils
             UpdateRadarLayer();
         }
 
+        private void FlightMapControl_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
+        {
+            if ((bool)e.NewValue && MissionsSource != null)
+            {
+                _initialBoardFramePending = true;
+                TryApplyInitialBoardFrame();
+            }
+            else
+            {
+                _initialBoardFramePending = false;
+            }
+        }
+
         private void BtnRecenter_Click(object sender, RoutedEventArgs e)
         {
             if (AircraftLat != 0 || AircraftLon != 0)
@@ -1244,6 +1261,28 @@ namespace FlightCareer.UI.Utils
             _radarAirports = MissionRadarLayout.Airports(inputs, OriginIcao);
             UpdateRadarLayer();
             UpdateBatchRoutes();
+            TryApplyInitialBoardFrame();
+        }
+
+        private void TryApplyInitialBoardFrame()
+        {
+            if (!_initialBoardFramePending || MissionsSource == null) return;
+
+            var origin = GetActiveOriginPoint();
+            if (!origin.HasValue) return;
+
+            if (!_radarAirports.Any(ap => !ap.IsOrigin))
+            {
+                MainMap.Position = origin.Value;
+                MainMap.Zoom = 9;
+                return;
+            }
+
+            var f = MissionRadarLayout.FrameAroundOrigin(origin.Value.Lat, origin.Value.Lng, _radarAirports);
+            MainMap.SetZoomToFitRect(RectLatLng.FromLTRB(f.West, f.North, f.East, f.South));
+            MainMap.Position = origin.Value;
+            if (MainMap.Zoom > 11) MainMap.Zoom = 11;
+            _initialBoardFramePending = false;
         }
 
         private void MissionItem_PropertyChanged(object? sender, PropertyChangedEventArgs e)
```

## Critérios de aceite
- [x] 1. `dotnet build src/FlightCareer.slnx -v q -nologo` com **0 erros** (`0 Error(s)`, `0` avisos novos nos arquivos editados); `dotnet test src/FlightCareer.Tests --no-build` **1.535/1.535 aprovados** (saída filtrada).
- [x] 2. `missions_golden.json` igual (`git diff --exit-code -- src/FlightCareer.Tests/Missions/Golden/missions_golden.json` retornou código 0).
- [x] 3. Diff do `FlightMapControl.xaml.cs` contém somente a § 4.2 e está colado acima.
- [x] 4. Lista para o usuário conferir na tela incluída abaixo.
- [x] 5. Declaração explícita de visual não conferido na tela e nada testado no MSFS incluída abaixo.
- [x] 6. `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados conforme especificado.
- [x] 7. Relatório `docs/reviews/QUADRO-MAPA-5D-relatorio.md` com a checklist de `docs/agents/ORQUESTRACAO.md` item a item.
- [x] 8. Commit único: `feat(missions): rolagem, divisores e enquadramento inicial do quadro (QUADRO-MAPA-5D)` apenas com os arquivos da tarefa.

## Checklist de `docs/agents/ORQUESTRACAO.md`
- [x] 1. **Escopo:** apenas os arquivos previstos na spec (`MissionRadarLayout.cs`, `MissionRadarLayoutTests.cs`, `FlightMapControl.xaml.cs`, `MissionsView.xaml`, `missoes-quadro.md`, `CHANGELOG.md` e este relatório); nenhum arquivo fora de escopo (`MainViewModel`, `MissionDisplayItem`, `App.xaml`, catálogos, `missions_golden.json`, resto do `FlightMapControl`) foi modificado.
- [x] 2. **Critérios de aceite:** itens 1–8 conferidos via `dotnet build`, `dotnet test`, `git diff`, `git diff --exit-code` e leitura dos arquivos editados.
- [x] 3. **Regras de `AGENTS.md` › 5 e 6:** regra de cálculo geográfico do enquadramento colocada em classe pura no `Domain` (`MissionRadarLayout.FrameAroundOrigin`), determinística, sem `new Random()`, sem alteração de `SimTelemetry`/SimConnect/banco e sem `catch {}`.
- [x] 4. **Testes novos:** 5 testes em `MissionRadarLayoutTests` validando valores exatos esperados e casos de borda (só origem / lista nula, origem ignorada na lista, limite de latitude ±85° e cruzamento do antimeridiano).
- [x] 5. **Build e testes:** `dotnet build src/FlightCareer.slnx` 0 erros e 0 avisos novos; `dotnet test src/FlightCareer.Tests` 1.535/1.535 aprovados, 0 falhas.
- [x] 6. **Documentação e declaração:** `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados; limitações de conferência visual e MSFS declaradas explicitamente abaixo.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)` (`85 Warning(s)` pré-existentes na solução; `0` avisos nos arquivos editados — verificado com `--no-incremental`). `BUILD_EXIT=0`.
- `dotnet test src/FlightCareer.Tests --no-build`: **1.535 aprovados, 0 falhas, 0 ignorados** (`46 s`, `ALL_TEST_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build --filter "FullyQualifiedName~MissionRadarLayoutTests"`: **21 aprovados, 0 falhas** (`44 ms`, `RADAR_TEST_EXIT=0`), sendo 5 novos:
  - `FrameAroundOrigin_CentradoNaOrigem`
  - `FrameAroundOrigin_SoOrigem_UsaMinimo`
  - `FrameAroundOrigin_IgnoraOrigemNaLista`
  - `FrameAroundOrigin_LimitaLatitude`
  - `FrameAroundOrigin_AtravessaAntimeridiano`

## Lista para o usuário conferir na tela
- Barra de rolagem fina e escura na lista de contratos, no painel direito e no dropdown `"Ordenar por"`.
- Divisores com alça `⋮` entre as 3 colunas, cursor `↔` (`SizeWE`) ao passar o mouse, e arrastar ajusta as larguras respeitando os mínimos (lista ≥ 300 px, mapa ≥ 260 px, painel direito ≥ 360 px).
- Coluna da lista inicia com 460 px de largura (painel direito em 440 px).
- Ao abrir o quadro de missões, o mapa centraliza automaticamente na origem com zoom que mostra os destinos à vista.
- Clicar em aeródromo no mapa, selecionar missão, aplicar/limpar filtros, aguardar o ciclo de atualização de 60 s e voltar a mover/dar zoom no mapa **não** recentralizam a câmera.
- Sair do quadro para outra tela do aplicativo e voltar ao quadro recentraliza na origem novamente.

## Não testado
- **Visual não conferido na tela** do aplicativo.
- **Nada testado no MSFS.**

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. Implementação seguiu literalmente os contratos da spec `QUADRO-MAPA-5D`.
