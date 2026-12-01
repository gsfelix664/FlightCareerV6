# Spec QUADRO-MAPA-5A — Quadro em 3 colunas: lista de contratos em cartões | mapa | missão e lote

> Pedido do usuário (2026-11-29) com o protótipo "AeroDispatch EFB" como referência (não precisa ficar igual). **Substitui a QUADRO-MAPA-4 (abandonada).** Esta é a 1ª de 3 tarefas: aqui só o layout, os cartões e a ordenação; os dados de despacho do protótipo são a QUADRO-MAPA-5B e o mapa radar é a 5C (as duas dependem desta). Decisões em `docs/plans/quadro-mapa.md` § 4, itens 10 a 12.

## 0. Antes de começar
- Branch `feat/quadro-mapa-5a` saindo do `feat/quadro-mapa-2` (já tem os ajustes da QUADRO-MAPA-2 no commit `d9e9344`). `git status` limpo; alteração que não é sua → **PARE e pergunte**.
- `MainViewModel.cs` é arquivo quente: leia inteiro antes de editar e mexa **só** no que a § 4.2 manda.

## 1. Objetivo
A tela do quadro vira 3 colunas — lista de contratos em cartões (320 px) | mapa (toda a largura que sobra) | missão selecionada e lote (380 px) — com o menu principal do app intacto à esquerda, sem a gaveta LISTA e sem a tabela, e com "Ordenar por" no lugar da ordenação por coluna.

## 2. Decisões que valem
**Do usuário (2026-11-29):** 3 colunas como no protótipo; o menu principal do app (coluna de 260 px da `MainWindow`) continua à esquerda; o mapa no centro é a coluna mais larga. Regra geral do plano § 4: **nenhuma informação que o quadro mostra hoje pode sumir** (só as missões bloqueadas, que já não aparecem).
**Do Claude:** colunas laterais com largura fixa e mapa com `*` (o mapa ganha todo o espaço extra em tela grande); os 3 números do banner de métricas passam para o cabeçalho da lista (libera altura para o mapa); ordenação padrão "Maior pagamento"; o painel direito não muda (já é o "briefing & despacho" do protótipo).

## 3. Fatos já levantados (não redescobrir)
- `MainWindow.xaml` l. 224–227: menu 260 px + conteúdo `*`; janela 1400×800. Não mexer.
- `src/FlightCareer.UI/Views/MissionsView.xaml` (968 linhas):
  - l. 9 `Grid Margin="24,18,24,18"`; l. 10–13 linhas (cabeçalho Auto, área principal *).
  - l. 22–55 título "QUADRO DE MISSÕES & CONTRATOS" + `CurrentLocation` + botão Ferry (`OpenFerryWindowCommand`).
  - l. 56–77 banner de métricas (`FilteredMissions.Count`, `SelectedBatchCount`, `CurrentAirportICAO`).
  - l. 79–84 área principal: colunas `7*` | `3*` (MinWidth 380).
  - l. 86–556 coluna do mapa: `FlightMapControl` (l. 90–100), estado vazio (l. 102–124, `HasFilteredMissions` + `ResetFiltersCommand`), gaveta LISTA com o `DataGrid` (l. 125–330), barra de filtros sobreposta (l. 332–556: `FiltersToggleButton`, `RefreshMetarsCommand` "🔄 METAR", `ResetFiltersCommand` "LIMPAR", `ToggleListDrawerCommand` "☰ LISTA", chips `SetCategoryFilterCommand`/`SelectedCategoryFilter` (TODOS, INSTRUÇÃO, TÁXI AÉREO, LINHA REGIONAL, LINHA REGULAR, CARGA / SAE, MÉDICA / ESPECIAL), busca `SearchQuery`, raio `MaxDistanceFilter`/`MaxDistanceDisplay`, `FilterOnlyCompatiblePayload` "Carga compatível").
  - l. 558–968 coluna direita: missão selecionada, pré-despacho do lote (`BatchMissions`, `BatchSummary`) e CTA (`AcceptSelectedMissionsCommand`, `CtaButtonText`, `CanAcceptMission`).
  - Colunas do `DataGrid` (todas precisam continuar visíveis no cartão): checkbox `IsSelectedForBatch` + cabeçalho `ToggleSelectAllBatchCommand`; DESTINO (`DestinationICAO`, `DestinationCity`, `HasMsfsAlias`/`MsfsBadgeText`, `DestinationTooltip`); OPERAÇÃO (`CategoryShortTag` com `SemanticBadgeBackground`/`SemanticBorderBrush`/`SemanticTextColor`); CARGA/PAX (`PayloadFormatted`, `IsOverweight`); DIST (`DistanceNM`); RUMO (`HeadingDisplay`); ETE (`EteFormatted`); PISTA MÍN (`MinRunwayDisplay`); METAR (`WeatherIcon`, `WeatherCategory`, `WeatherColor`, `WeatherBadgeBg`, `WeatherBadgeBorder`, `WeatherTooltip`); EXPIRAÇÃO (`ExpirationDisplay`, `ExpirationColor`, `ExpirationBadgeBg`, `ExpirationBadgeBorder`, `ExpirationTooltip`); XP (`XpDisplay`); PAGAMENTO (`RewardMoney` C0, `ProfitPerNmDisplay`). `IsEligibleForPilot`/`IneligibilityReason` não precisam ir: inelegíveis já não entram em `FilteredMissions`.
- `MissionsView.xaml.cs`: `MissionsDataGrid_PreviewKeyDown` (Enter aceita, se `CanAcceptMission`).
- `MissionDisplayItem` (não mexer): também tem `RouteDisplay` (ex.: "SBSJ ➔ SBJD"), `Title`, `IsUrgentDeadline`, `ExperienceGain` (int), `ExpirationTime` (DateTime), `RewardMoney`, `DistanceNM`.
- `MainViewModel.cs`: l. 70–81 filtros e `_isListDrawerOpen`; l. 103–110 `partial void On…Changed` → `ApplyMissionFilters()`; l. 361 `ToggleListDrawerCommand = …`; l. 479 propriedade `ToggleListDrawerCommand`; l. 693 `ApplyMissionFilters` (sem ordenação: `var list = query.ToList();`); l. 777 `ResetFilters`.

## 4. Arquivos e contrato

### 4.1 Criar `src/FlightCareer.Domain/Missions/MissionBoardSort.cs` (puro)
```csharp
namespace FlightCareer.Domain.Missions;

public enum MissionSortOption { Pagamento, PagamentoPorNm, MaisCurta, Xp, Expiracao }
public sealed record MissionSortKeys(double Reward, double DistanceNm, int Xp, DateTime Expiration);
public sealed record MissionSortOptionItem(MissionSortOption Option, string Label);

public static class MissionBoardSort
{
    /// Rótulos: "Maior pagamento", "Melhor $/NM", "Mais curta", "Maior XP", "Expira antes" (nesta ordem).
    public static IReadOnlyList<MissionSortOptionItem> Options { get; }
    public static IReadOnlyList<T> Apply<T>(IEnumerable<T> items, MissionSortOption option, Func<T, MissionSortKeys> keys);
}
```
`Apply` (ordenação **estável**: empate mantém a ordem de entrada): `Pagamento` → `Reward` decrescente; `PagamentoPorNm` → `Reward / DistanceNm` decrescente, com `DistanceNm <= 0` valendo 0; `MaisCurta` → `DistanceNm` crescente; `Xp` → `Xp` decrescente; `Expiracao` → `Expiration` crescente. `items` nulo → lista vazia.

### 4.2 `MainViewModel.cs` (arquivo quente; só isto)
1. Junto dos filtros (l. 70–74): `[ObservableProperty] private MissionSortOption _selectedSortOption = MissionSortOption.Pagamento;` e `public IReadOnlyList<MissionSortOptionItem> SortOptions => MissionBoardSort.Options;`.
2. Junto da l. 110: `partial void OnSelectedSortOptionChanged(MissionSortOption value) => ApplyMissionFilters();`.
3. Em `ApplyMissionFilters`, trocar `var list = query.ToList();` por `var list = MissionBoardSort.Apply(query, SelectedSortOption, m => new MissionSortKeys(m.RewardMoney, m.DistanceNM, m.ExperienceGain, m.ExpirationTime));`. Nada mais muda no método.
4. Apagar `_isListDrawerOpen` (l. 81), a linha 361 e a propriedade `ToggleListDrawerCommand` (l. 479). Confirmar com `grep` que não sobrou referência em `src/`.
5. `ResetFilters` **não** reseta a ordenação.

### 4.3 `MissionsView.xaml` (reorganizar; **mover** os controles existentes sem mudar bindings, comandos, estilos e tooltips)
1. Raiz: `Margin="16,12,16,12"`. Cabeçalho: manter só a linha do título + `CurrentLocation` + botão Ferry (l. 22–55); **apagar o banner de métricas** (l. 56–77), cujos valores vão para o cabeçalho da lista (item 3).
2. Área principal com 3 colunas: `<ColumnDefinition Width="320"/>`, `<ColumnDefinition Width="*" MinWidth="360"/>`, `<ColumnDefinition Width="380"/>`. Cada coluna num `Border` `Background="#141C24" BorderBrush="#263545" BorderThickness="1" CornerRadius="8"`, com margens de 10 px entre colunas.
3. **Coluna 0 — lista** (`Grid` com linhas Auto, Auto, *):
   - Cabeçalho (Padding 12,10; borda inferior `#263545`): título "CONTRATOS" (Inter Bold 12.5, `#F0F4F8`, com barrinha ciano `#00E5FF` 3×14 à esquerda) e, embaixo, `TextBlock` com `Run`s: "Base " + `CurrentAirportICAO` (mono bold `#FFB300`) + " • " + `FilteredMissions.Count` (mono `#F0F4F8`) + " disponíveis • " + `SelectedBatchCount` (mono `#00E5FF`) + " no lote" (Inter 11, `#8B9BAE`). À direita, na mesma linha do título: o botão "✓" de `ToggleSelectAllBatchCommand` (mesmo visual do cabeçalho do `DataGrid`, ToolTip "Marcar / Desmarcar todos") e o botão "🔄 METAR" existente.
   - Filtros: mover o `FiltersToggleButton` e a área recolhível (l. 420–556) para cá, na largura da coluna: chips num `WrapPanel`; busca, raio e "Carga compatível" em linhas próprias; botão "LIMPAR" existente; e um `ComboBox` novo "Ordenar por" (`ItemsSource="{Binding SortOptions}"`, `DisplayMemberPath="Label"`, `SelectedValuePath="Option"`, `SelectedValue="{Binding SelectedSortOption}"`), no estilo da caixa de busca (fundo `#0B0F14`, borda `#263545`, texto `#F0F4F8`, Inter 11.5). O botão "☰ LISTA" sai.
   - Lista: `ListBox x:Name="MissionsList"` com `ItemsSource="{Binding FilteredMissions}"`, `SelectedItem="{Binding SelectedMissionItem, Mode=TwoWay}"`, `PreviewKeyDown="MissionsList_PreviewKeyDown"`, `Background="Transparent"`, `BorderThickness="0"`, `Padding="10,8"`, `ScrollViewer.HorizontalScrollBarVisibility="Disabled"`, `VirtualizingPanel.IsVirtualizing="True"`, `VirtualizingPanel.ScrollUnit="Pixel"`, `Visibility` por `HasFilteredMissions`. `ItemContainerStyle` com `Template` só com `ContentPresenter` (sem o realce azul padrão do Windows) e `HorizontalContentAlignment="Stretch"`.
   - O estado vazio (l. 102–124) vem para esta coluna, no lugar da lista, com o mesmo conteúdo.
4. **Cartão** (`DataTemplate` do item; Inter para texto, `JetBrains Mono, Consolas, monospace` para ICAO e números):
   - `Border` CornerRadius 8, Padding 10,8, Margin 0,0,0,8, Background `#0B0F14`, BorderBrush `#263545` 1. Gatilhos: mouse em cima → borda `#3A4D63`; `IsSelectedForBatch` → borda `#00E676`; selecionado (`IsSelected` do `ListBoxItem` via `RelativeSource AncestorType=ListBoxItem`) → Background `#16212D`, borda `#00E5FF` 1,5 (selecionado vence o lote).
   - Linha 1: `CheckBox` `IsSelectedForBatch` (`UpdateSourceTrigger=PropertyChanged`, Margin 0,0,8,0) | `WrapPanel` de selos: operação (`CategoryShortTag` com as cores semânticas, como no `DataGrid`), METAR (`WeatherIcon` + `WeatherCategory`, cores e tooltip como no `DataGrid`), "URGENTE" se `IsUrgentDeadline` (fundo `#2E1214`, borda/texto `#FF5252`), "SOBREPESO" se `IsOverweight` (fundo `#2D220D`, borda/texto `#FFB300`) | à direita, `RewardMoney` C0 (mono Bold 13, `#00E676`) e, embaixo, `ProfitPerNmDisplay` (mono 10, `#8B9BAE`).
   - Linha 2 (caixa Background `#141C24`, CornerRadius 6, Padding 8,5, Margin 0,6, ToolTip `DestinationTooltip`): à esquerda `RouteDisplay` (mono Bold 12.5, `#F0F4F8`, reticências) + selo MSFS se `HasMsfsAlias` (como no `DataGrid`) e, embaixo, `DestinationCity` (11, `#8B9BAE`, reticências); à direita `DistanceNM` "N0" + " NM" (mono Bold 11.5, `#00E5FF`) e, embaixo, `HeadingDisplay` (mono 10.5, `#CBD5E1`).
   - Linha 3: `Title` (12, SemiBold, `#E2E8F0`, reticências, ToolTip = `Title`) | `PayloadFormatted` (mono 11, `#CBD5E1`) + `XpDisplay` (mono Bold 11, `#FFB300`, Margin 8,0,0,0).
   - Linha 4 (mono 10, `#8B9BAE`, Margin 0,4,0,0): "ETE " + `EteFormatted` · "PISTA " + `MinRunwayDisplay` · selo de expiração igual ao da coluna EXPIRAÇÃO do `DataGrid`.
5. **Coluna 1 — mapa:** o `FlightMapControl` com **os mesmos atributos de hoje** (l. 90–100) ocupando a coluna. Por cima, no canto superior esquerdo (Margin 10), uma barra da missão selecionada, só visível com `SelectedMissionItem` não nulo (`Style` com `DataTrigger` `Value="{x:Null}"` → `Collapsed`): `Border` Background `#E60B0F14`, BorderBrush `#263545`, CornerRadius 8, Padding 10,6, `IsHitTestVisible="False"`, com "ROTA " + `SelectedMissionItem.RouteDisplay` (mono Bold, `#F0F4F8`) · "DIST " + `SelectedMissionItem.DistanceNM` (N0, " NM", `#00E5FF`) · "RUMO " + `SelectedMissionItem.HeadingDisplay` · "ETE " + `SelectedMissionItem.EteFormatted` (mono 11, rótulos `#8B9BAE`).
6. **Coluna 2 — painel direito:** o conteúdo de hoje (l. 558–968) sem mudança, só em `Grid.Column="2"`.
7. Apagar: gaveta LISTA e `DataGrid` (l. 125–330), a barra sobreposta vazia que sobrar e o botão "☰ LISTA". Os estilos do `DataGrid` em `App.xaml` ficam (não mexer em `App.xaml`).

### 4.4 `MissionsView.xaml.cs`
Renomear `MissionsDataGrid_PreviewKeyDown` para `MissionsList_PreviewKeyDown`, mesma lógica (Enter aceita se `CanAcceptMission`).

### 4.5 Fora do escopo
`FlightMapControl` (mapa muda na 5C), `MissionDisplayItem` (ganha dados na 5B), `MainWindow`, `App.xaml`, o resto do `MainViewModel`, briefing, HUD, catálogos, `missions_golden.json`, `MissionPinLayout`/`MissionPinFan` e seus testes.

## 5. Testes (`src/FlightCareer.Tests/Missions/MissionBoardSortTests.cs`)
Use um `record` de teste com as 4 chaves; não use o gerador.
- `Apply_Pagamento_DecrescenteEstavel`: a(100), b(300), c(300), d(200) → b, c, d, a.
- `Apply_PagamentoPorNm_DistanciaZeroValeZero`: a(1000/100 NM = 10), b(900/30 NM = 30), c(500/0 NM) → b, a, c.
- `Apply_MaisCurta_Crescente`: 50, 10, 30 NM → 10, 30, 50.
- `Apply_Xp_Decrescente`: 5, 20, 10 → 20, 10, 5.
- `Apply_Expiracao_Crescente`: +3 h, +1 h, +2 h → +1 h, +2 h, +3 h.
- `Apply_Nulo_ListaVazia`.
- `Options_CincoRotulosNaOrdem`: os 5 rótulos da § 4.1, na ordem do enum.

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 % (saída filtrada).
2. `missions_golden.json` igual.
3. **Inventário:** o relatório lista cada binding da § 3 (colunas do `DataGrid`, banner e filtros) e onde ele aparece agora. Nenhum pode faltar.
4. `grep -rn "IsListDrawerOpen\|ToggleListDrawerCommand\|MissionsDataGrid_PreviewKeyDown" src/` sem resultado.
5. Diff do `MainViewModel.cs` só com os itens da § 4.2 (colar o trecho no relatório).
6. Lista para o usuário conferir na tela: menu do app à esquerda intacto; 3 colunas; o mapa é a mais larga e cresce com a janela; cartões com todas as informações da antiga tabela; selecionar um cartão atualiza o painel direito e o mapa; checkbox do cartão adiciona/remove do lote; "✓" marca/desmarca todos; filtros, busca, raio, carga compatível, LIMPAR e METAR funcionando; "Ordenar por" muda a ordem; Enter na lista aceita; estado vazio na coluna da lista; barra "ROTA… DIST… RUMO… ETE" sobre o mapa.
7. Relatório declara: visual não conferido na tela; nada testado no MSFS.
8. `docs/CHANGELOG.md`: `## 2026-11-29 - Quadro em 3 colunas com lista de cartões (QUADRO-MAPA-5A) (Gemini)`; `docs/sistemas/missoes-quadro.md`: atualizar o parágrafo "Quadro centrado no mapa" (3 colunas, cartões, ordenação, sem gaveta).
9. Relatório `docs/reviews/QUADRO-MAPA-5A-relatorio.md` com a checklist de `docs/agents/ORQUESTRACAO.md` item a item.
10. Um commit: `feat(missions): quadro em 3 colunas com lista de cartões (QUADRO-MAPA-5A)`. `git add` só dos arquivos da tarefa.
