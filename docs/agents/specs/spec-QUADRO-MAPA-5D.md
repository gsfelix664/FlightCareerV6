# Spec QUADRO-MAPA-5D — Ajustes do quadro: barra de rolagem fina, divisores arrastáveis e enquadramento inicial na origem

> Pedido do usuário (2026-11-29) depois de conferir o quadro em 3 colunas na tela ("ficou bom"). Ajustes pequenos sobre a QUADRO-MAPA-5C. Decisões em `docs/plans/quadro-mapa.md` § 4, item 13.

## 0. Antes de começar
- Branch `feat/quadro-mapa-5d` saindo do `feat/quadro-mapa-5c` (já com as colunas 380/440 do commit do revisor). `git status` limpo; alteração que não é sua → **PARE e pergunte**.

## 1. Objetivo
No quadro: barra de rolagem fina e escura; divisores arrastáveis entre as colunas (lista | mapa | painel); a lista começa um pouco mais larga; ao **abrir** o quadro o mapa centraliza na origem com zoom que mostra os destinos — e só nessa hora (clique em aeródromo, seleção, filtro e o ciclo de 60 s continuam sem mexer na câmera).

## 2. Decisões que valem
**Do usuário (2026-11-29):** barra de rolagem mais elegante; controles de arrastar entre as colunas do mapa; zoom e centralização automáticos só ao abrir o quadro, com centro no aeródromo de origem; sem centralizar ao clicar nos aeródromos; coluna 1 um pouco mais larga (~2 cm num monitor ultrawide de 3.440 px ≈ 80 px).
**Do Claude:** "coluna 1" = a 1ª coluna (lista de contratos): 380 → 460 px. Zoom inicial = o que cabe todos os pontos do radar num retângulo **centrado na origem** (margem de 15 %, mínimo 0,25° de cada lado). O enquadramento pendente é cancelado assim que o usuário mexe no mapa (clique, arrasto ou roda). Barra só nesta tela (não muda o resto do app).

## 3. Fatos já levantados (não redescobrir)
- `src/FlightCareer.UI/MainWindow.xaml` l. 375–386: a `MissionsView` está sempre criada e aparece/some por `Visibility` (`CurrentView == "Missions"`). "Abrir o quadro" = o controle do mapa **ficar visível** (`IsVisibleChanged` com `true`); `Loaded` não serve (dispara uma vez só).
- `src/FlightCareer.UI/Views/MissionsView.xaml`: `UserControl.Resources` l. 9–104 (estilo `MissionSortComboBox`); colunas l. 149–151 (`380` | `*` MinWidth 260 | `440`); lista `Border Grid.Column="0" Margin="0,0,10,0"` l. 155 (`ListBox x:Name="MissionsList"` l. 458); mapa `Border Grid.Column="1"` l. 646; painel `Grid Grid.Column="2" Margin="10,0,0,0"` l. 704 (com `ScrollViewer`).
- `src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs`: `InitMap` l. 139 (`IgnoreMarkerOnMouseWheel = true` l. 155; `AddHandler(MouseLeftButtonDownEvent, MainMap_BackgroundMouseDown, true)` l. 160); `UpdateAircraftPosition` l. ~840 centraliza no avião só quando o mapa ainda está em (0,0); `ApplyCombinedFraming` só age com `AutoFrameOnRouteChange` (o quadro usa `False`), então seleção e filtro já não movem a câmera; `OnMissionsSourceChanged` l. 687; `RebuildRadarAirports` l. 1202; `GetActiveOriginPoint` (origem do quadro); `_radarAirports` (`RadarAirport` com `Lat`, `Lon`, `IsOrigin`).
- `src/FlightCareer.Domain/Missions/MissionRadarLayout.cs`: classe pura do radar (QUADRO-MAPA-5C) — acrescentar aqui.

## 4. Arquivos e contrato

### 4.1 `Domain/Missions/MissionRadarLayout.cs` (acrescentar)
```csharp
public sealed record RadarFrame(double North, double West, double South, double East);

// dentro de MissionRadarLayout:
public const double FrameMarginFactor = 1.15;
public const double FrameMinHalfSpanDeg = 0.25;
public static RadarFrame FrameAroundOrigin(double originLat, double originLon, IReadOnlyList<RadarAirport>? airports);
```
Regras: `halfLat` = maior `|ap.Lat − originLat|` e `halfLon` = maior `|Δlon|` com Δlon normalizado para −180..180, entre os aeródromos com `IsOrigin == false` (nulo ou nenhum → 0); multiplicar cada um por 1,15 e aplicar o mínimo de 0,25. `North = min(85, originLat + halfLat)`, `South = max(−85, originLat − halfLat)`, `West = originLon − halfLon`, `East = originLon + halfLon`. O retângulo é sempre centrado na origem.

### 4.2 `FlightMapControl.xaml.cs` (só isto)
1. Campo `private bool _initialBoardFramePending;`.
2. Em `InitMap`: `IsVisibleChanged += FlightMapControl_IsVisibleChanged;` e `MainMap.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => _initialBoardFramePending = false), true);` e `MainMap.PreviewMouseWheel += (_, _) => _initialBoardFramePending = false;` (qualquer interação do usuário cancela o enquadramento pendente).
3. `FlightMapControl_IsVisibleChanged`: se `(bool)e.NewValue && MissionsSource != null` → `_initialBoardFramePending = true; TryApplyInitialBoardFrame();`. Se ficar invisível → `_initialBoardFramePending = false`.
4. No fim de `RebuildRadarAirports` (depois de `UpdateBatchRoutes()`): `TryApplyInitialBoardFrame();`.
5. `TryApplyInitialBoardFrame()`: sai se `!_initialBoardFramePending`, se `MissionsSource == null` ou se `GetActiveOriginPoint()` for nulo. Se não houver aeródromo além da origem em `_radarAirports`: `MainMap.Position = origem; MainMap.Zoom = 9;` e **mantém** o pendente (as missões podem chegar logo depois). Se houver: `var f = MissionRadarLayout.FrameAroundOrigin(origem.Lat, origem.Lng, _radarAirports); MainMap.SetZoomToFitRect(RectLatLng.FromLTRB(f.West, f.North, f.East, f.South)); MainMap.Position = origem; if (MainMap.Zoom > 11) MainMap.Zoom = 11;` e `_initialBoardFramePending = false`.
6. Nada mais muda: seleção, filtro, clique em aeródromo, zoom do usuário e o ciclo de 60 s **não** movem a câmera.

### 4.3 `MissionsView.xaml`
1. **Barra de rolagem** — acrescentar em `UserControl.Resources` este estilo implícito (vale para a lista, o painel direito e o menu do "Ordenar por"):
```xml
<Style x:Key="QuadroScrollThumb" TargetType="Thumb">
    <Setter Property="OverridesDefaultStyle" Value="True"/>
    <Setter Property="Template">
        <Setter.Value>
            <ControlTemplate TargetType="Thumb">
                <Border x:Name="thumb" Background="#2A3A4C" CornerRadius="3"/>
                <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="thumb" Property="Background" Value="#3A4D63"/></Trigger>
                    <Trigger Property="IsDragging" Value="True"><Setter TargetName="thumb" Property="Background" Value="#00B8CC"/></Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>
<Style x:Key="QuadroScrollPage" TargetType="RepeatButton">
    <Setter Property="OverridesDefaultStyle" Value="True"/>
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="IsTabStop" Value="False"/>
    <Setter Property="Template">
        <Setter.Value>
            <ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>
<Style TargetType="ScrollBar">
    <Setter Property="OverridesDefaultStyle" Value="True"/>
    <Setter Property="Width" Value="8"/>
    <Setter Property="MinWidth" Value="8"/>
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Template">
        <Setter.Value>
            <ControlTemplate TargetType="ScrollBar">
                <Border Background="Transparent" Padding="1,2">
                    <Track x:Name="PART_Track" IsDirectionReversed="True">
                        <Track.DecreaseRepeatButton><RepeatButton Style="{StaticResource QuadroScrollPage}" Command="ScrollBar.PageUpCommand"/></Track.DecreaseRepeatButton>
                        <Track.Thumb><Thumb Style="{StaticResource QuadroScrollThumb}" MinHeight="24"/></Track.Thumb>
                        <Track.IncreaseRepeatButton><RepeatButton Style="{StaticResource QuadroScrollPage}" Command="ScrollBar.PageDownCommand"/></Track.IncreaseRepeatButton>
                    </Track>
                </Border>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
    <Style.Triggers>
        <Trigger Property="Orientation" Value="Horizontal">
            <Setter Property="Width" Value="Auto"/>
            <Setter Property="MinWidth" Value="0"/>
            <Setter Property="Height" Value="8"/>
            <Setter Property="MinHeight" Value="8"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="ScrollBar">
                        <Border Background="Transparent" Padding="2,1">
                            <Track x:Name="PART_Track" IsDirectionReversed="False">
                                <Track.DecreaseRepeatButton><RepeatButton Style="{StaticResource QuadroScrollPage}" Command="ScrollBar.PageLeftCommand"/></Track.DecreaseRepeatButton>
                                <Track.Thumb><Thumb Style="{StaticResource QuadroScrollThumb}" MinWidth="24"/></Track.Thumb>
                                <Track.IncreaseRepeatButton><RepeatButton Style="{StaticResource QuadroScrollPage}" Command="ScrollBar.PageRightCommand"/></Track.IncreaseRepeatButton>
                            </Track>
                        </Border>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Trigger>
    </Style.Triggers>
</Style>
```
2. **Colunas e divisores** — trocar as 3 colunas (l. 149–151) por 5:
```xml
<ColumnDefinition Width="460" MinWidth="300"/>
<ColumnDefinition Width="12"/>
<ColumnDefinition Width="*" MinWidth="260"/>
<ColumnDefinition Width="12"/>
<ColumnDefinition Width="440" MinWidth="360"/>
```
   Lista fica em `Grid.Column="0"` **sem** `Margin="0,0,10,0"`; mapa vai para `Grid.Column="2"`; painel vai para `Grid.Column="4"` **sem** `Margin="10,0,0,0"`. Atualizar os comentários das colunas (460 | * | 440). Nas colunas 1 e 3, um divisor igual (só muda `Grid.Column`):
```xml
<GridSplitter Grid.Column="1" Width="12" HorizontalAlignment="Stretch" VerticalAlignment="Stretch"
              ResizeDirection="Columns" ResizeBehavior="PreviousAndNext" ShowsPreview="False"
              Focusable="False" Cursor="SizeWE" Background="Transparent"
              ToolTip="Arraste para ajustar a largura das colunas">
    <GridSplitter.Template>
        <ControlTemplate TargetType="GridSplitter">
            <Grid Background="Transparent">
                <Border x:Name="grip" Width="8" Height="44" CornerRadius="4" HorizontalAlignment="Center" VerticalAlignment="Center"
                        Background="#1F2B37" BorderBrush="#263545" BorderThickness="1">
                    <TextBlock x:Name="dots" Text="⋮" FontSize="13" FontWeight="Bold" Foreground="#8B9BAE"
                               HorizontalAlignment="Center" VerticalAlignment="Center" Margin="0,-2,0,0"/>
                </Border>
            </Grid>
            <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True">
                    <Setter TargetName="grip" Property="BorderBrush" Value="#00E5FF"/>
                    <Setter TargetName="dots" Property="Foreground" Value="#00E5FF"/>
                </Trigger>
                <Trigger Property="IsDragging" Value="True">
                    <Setter TargetName="grip" Property="Background" Value="#0E3A44"/>
                    <Setter TargetName="grip" Property="BorderBrush" Value="#00E5FF"/>
                </Trigger>
            </ControlTemplate.Triggers>
        </ControlTemplate>
    </GridSplitter.Template>
</GridSplitter>
```
   (O cursor `SizeWE` mostra a seta ↔ ao passar sobre o divisor.)

### 4.4 Fora do escopo
`MainViewModel`, `MissionDisplayItem`, o resto do `FlightMapControl` (radar, rotas, contrato, outras telas), `App.xaml` (a barra muda só no quadro), catálogos, `missions_golden.json`.

## 5. Testes (`src/FlightCareer.Tests/Missions/MissionRadarLayoutTests.cs`, acrescentar)
- `FrameAroundOrigin_CentradoNaOrigem`: origem (−23,0, −45,0); pontos (−22,0, −44,0) e (−24,5, −46,0) → meia altura 1,5 × 1,15 = 1,725 → North −21,275, South −24,725; meia largura 1,0 × 1,15 = 1,15 → West −46,15, East −43,85.
- `FrameAroundOrigin_SoOrigem_UsaMinimo`: só a origem (ou lista nula) → ±0,25 nos dois eixos.
- `FrameAroundOrigin_IgnoraOrigemNaLista`: o ponto da origem não aumenta o retângulo.
- `FrameAroundOrigin_LimitaLatitude`: origem 84; ponto 89 → North 85.
- `FrameAroundOrigin_AtravessaAntimeridiano`: origem lon 179; ponto lon −179 → meia largura 2 × 1,15 = 2,3 (não 358).

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 % (saída filtrada).
2. `missions_golden.json` igual.
3. Diff do `FlightMapControl.xaml.cs` só com a § 4.2 (colar no relatório).
4. Lista para o usuário conferir na tela: barra de rolagem fina e escura na lista, no painel e no "Ordenar por"; divisores com ⋮ entre as colunas, cursor ↔, arrastar muda as larguras (lista ≥ 300, mapa ≥ 260, painel ≥ 360); lista começa com 460 px; ao abrir o quadro o mapa centraliza na origem com os destinos à vista; clicar em aeródromo, selecionar missão, filtrar, aguardar 60 s e voltar a mexer no mapa **não** recentralizam; sair para outra tela e voltar ao quadro recentraliza.
5. Relatório declara: visual não conferido na tela; nada testado no MSFS.
6. `docs/CHANGELOG.md`: `## 2026-11-29 - Ajustes do quadro: rolagem, divisores e enquadramento inicial (QUADRO-MAPA-5D) (Gemini)`; `docs/sistemas/missoes-quadro.md`: uma frase sobre divisores e enquadramento só ao abrir.
7. Relatório `docs/reviews/QUADRO-MAPA-5D-relatorio.md` com a checklist de `docs/agents/ORQUESTRACAO.md` item a item.
8. Um commit: `feat(missions): rolagem, divisores e enquadramento inicial do quadro (QUADRO-MAPA-5D)`. `git add` só dos arquivos da tarefa.
