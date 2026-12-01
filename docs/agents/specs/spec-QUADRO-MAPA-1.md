# Spec QUADRO-MAPA-1 — quadro de missões em mapa, painel da missão, lote e gaveta LISTA

## 1. Objetivo
Reorganizar a `MissionsView` para o mapa ocupar a área principal, com o painel direito (missão selecionada + pré-despacho do lote) e a tabela atual numa gaveta aberta pelo botão LISTA, sem perder nenhuma informação; esconder as missões bloqueadas e preparar no `MissionDisplayItem`/`MainViewModel` os dados que a QUADRO-MAPA-2 vai usar no cartão de hover.

## 2. Fatos já levantados (não redescobrir)
- Plano e decisões do usuário: `docs/plans/quadro-mapa.md` § 2 (layout) e § 4 (decisões). **Regra geral: só reorganizar; nada que aparece hoje pode sumir**, exceto as missões bloqueadas.
- `src/FlightCareer.UI/Views/MissionsView.xaml` (651 linhas): linha 0 = cabeçalho (título, `CurrentLocation`, botão `OpenFerryWindowCommand`, 3 métricas); linha 1 = colunas 58/42: à esquerda a barra de filtros (l. 94–257) e o `DataGrid` + estado vazio (l. 260–446); à direita mapa de 340 px (l. 458–466), pré-despacho (l. 469–620) e botão de aceitar (l. 623–647).
- `MissionsView.xaml.cs`: só `MissionsDataGrid_PreviewKeyDown` (Enter aceita). Manter.
- `MainViewModel.cs` (**arquivo quente**, 1.280 linhas):
  - filtros `SelectedCategoryFilter`, `SearchQuery`, `MaxDistanceFilter`, `FilterOnlyCompatiblePayload`, `HasFilteredMissions`, `SelectedBatchCount` (l. 64–69); `_allMissionDisplayItems` e `FilteredMissions` (l. 71–72); `CtaButtonText`/`CanAcceptMission` (l. 76–90);
  - `ApplyMissionFilters()` (l. 662–710), `UpdateBatchCount()` (l. 712–717), `ToggleSelectAllBatch()` (l. 732–740), `AcceptSelectedMissionsAsync()` (l. 742+; já recusa `RequiredPhase > pilot.CareerPhase` na l. 756);
  - comandos criados no construtor (l. 331–335); montagem do quadro em ~l. 1210–1241 (`pilot`, `activeAircraft`, `new MissionDisplayItem(m, dest, activeAircraft, pilotPhase, airport)`); outra montagem em `RemoveMission` (~l. 650); `FetchRealMetarsForMissionsAsync()` (l. 1253–1277) **já busca o METAR da origem** (`CurrentAirportICAO` entra em `icaos`) mas não guarda.
- `MissionDisplayItem.cs` (não é quente): `IsEligibleForPilot` (padrão `true`) fica `false` só quando `mission.RequiredPhase > pilotPhase` (l. 341–345) — **este é o único critério de "bloqueada" do quadro hoje**; sobrepeso, carga perigosa e cabine incompatível não bloqueiam no quadro (só avisam ou recusam ao aceitar) e continuam visíveis. ETE calculado em l. 367–371 (`hours = Max(0.1, DistanceNM / speed)`), só quando há aeronave ativa. `ApplyRealMetar(MetarInfo)` l. 234.
- `MetarInfo` (`UI/Services/MetarService.cs`): `FlightCategory`, `WindDir`, `WindSpeedKt`, `WindGustKt` (int?), `FormattedSummary`.
- `Pilot.CareerClockUtc` = relógio da carreira (`Domain/Services/CareerClock.cs`); `PilotAircraft.Prefix`, `AircraftType.Model`; nome do tipo de missão: `MissionCatalog.Shared.Get(subId)?.Name`.
- Estilos `ChipFilterButton` e `MissionsTableDataGrid` estão em `App.xaml` e `MainWindow.xaml`: reutilizar, não mudar.

## 3. Arquivos
- Mexer: `MissionsView.xaml` (layout novo), `MainViewModel.cs` (passo a passo na § 4.3), `MissionDisplayItem.cs` (propriedades novas, § 4.2).
- Criar: `src/FlightCareer.Domain/Missions/MissionBoardText.cs` (formatadores puros, § 4.1) e `src/FlightCareer.Tests/Missions/MissionBoardTextTests.cs`.
- **Fora do escopo:** `FlightMapControl` (pinos, hover, posição de missão local: QUADRO-MAPA-2), briefing (QUADRO-MAPA-3), gerador e catálogos de missão, regras de aceite (`AcceptSelectedMissionsAsync` não muda), textos de `CtaButtonText`, estilos em `App.xaml`/`MainWindow.xaml`, `missions_golden.json`.

## 4. Contrato

### 4.1 `Domain/Missions/MissionBoardText.cs` (puro)
```csharp
public static class MissionBoardText
{
    // Vento: (null,null,_) → "vento --"; (_,0,_) → "calmo"; (270,12,null) → "270°/12 kt";
    // (270,12,20) → "270°/12G20 kt"; (null,5,null) → "VRB/5 kt"; direção com 3 dígitos (90 → "090°").
    public static string Wind(int? dirDeg, int? speedKt, int? gustKt);

    // Janela em hora da carreira: clock null ou hours <= 0 → "".
    // Senão "Saída 14:20 · chegada 15:05 UTC (hora da carreira)"; passa da meia-noite → chegada com " (+1d)".
    public static string GameTimeWindow(DateTime? careerClockUtc, double hours);

    // Resumo do lote. Count 0 → "Nenhum contrato adicionado".
    public static MissionBatchSummary Batch(IEnumerable<MissionBatchEntry> entries);
}
public sealed record MissionBatchEntry(int Pax, double CargoLbs, double LuggageLbs, double RewardMoney, int Xp);
public sealed record MissionBatchSummary(int Count, int TotalPax, double TotalCargoLbs, double TotalLuggageLbs, double TotalReward, int TotalXp, string Headline);
// Headline: "1 contrato" / "3 contratos" / "Nenhum contrato adicionado".
```
Cultura dos números: `CultureInfo.InvariantCulture` nos formatadores (horas com `HH:mm`).

### 4.2 `MissionDisplayItem` — propriedades novas (só acrescentar)
- `string AircraftDisplay` — `"{Prefix} · {Model}"` da aeronave ativa recebida no construtor; sem aeronave → `"Sem aeronave ativa"`. Guardar o texto no construtor (não guardar a entidade).
- `double EstimatedHours` — o mesmo `hours` da l. 367 (0 sem aeronave).
- `string FlightTypeDisplay` — `MissionCatalog.Shared.Get(Mission.SubId)?.Name`; vazio/nulo → `CategoryShortTag`.
- `[ObservableProperty] string _destWindDisplay = "vento --"` — preencher em `ApplyRealMetar` com `MissionBoardText.Wind(...)`.
- `DateTime? CareerClockUtc { get; set; }` (setter notifica `GameTimeWindowDisplay`) e `string GameTimeWindowDisplay => MissionBoardText.GameTimeWindow(CareerClockUtc, EstimatedHours)`.

### 4.3 `MainViewModel` — passo a passo (arquivo quente: mexer só nisto)
1. `ApplyMissionFilters()`: primeira linha do filtro `query = query.Where(m => m.IsEligibleForPilot);` com comentário `// QUADRO-MAPA-1: missão bloqueada pela fase não aparece (decisão do usuário 2026-11-29)`. Nada mais muda no método.
2. Lote: `public ObservableCollection<MissionDisplayItem> BatchMissions { get; } = new();` e `[ObservableProperty] MissionBatchSummary _batchSummary`. Em `UpdateBatchCount()`, depois do que já existe, reconstruir `BatchMissions` com `FilteredMissions.Where(m => m.IsSelectedForBatch)` (mesma ordem) e `BatchSummary = MissionBoardText.Batch(...)`. A semântica do lote **não muda** (continua sendo o marcado dentro de `FilteredMissions`).
3. Comandos novos (criados no construtor junto dos da l. 331–335):
   - `ToggleMissionBatchCommand` = `RelayCommand<MissionDisplayItem>`: inverte `IsSelectedForBatch` (o evento `BatchSelectionChanged` já chama `UpdateBatchCount`). Nulo → nada.
   - `RemoveMissionFromBatchCommand` = `RelayCommand<MissionDisplayItem>`: `IsSelectedForBatch = false`.
   - `ToggleListDrawerCommand` = `RelayCommand`: inverte `[ObservableProperty] bool _isListDrawerOpen` (padrão `false`).
4. `public string SelectedMissionBatchButtonText => SelectedMissionItem?.IsSelectedForBatch == true ? "− REMOVER DO VOO" : "+ ADICIONAR AO VOO";` notificar em `OnSelectedMissionItemChanged` e em `UpdateBatchCount`.
5. METAR da origem: `[ObservableProperty] string _originWeatherDisplay = "METAR da origem: consultando...";`. Em `FetchRealMetarsForMissionsAsync`, dentro do `InvokeAsync`, se `metars` tiver `CurrentAirportICAO`: `OriginWeatherDisplay = $"{CurrentAirportICAO} {m.FlightCategory} · {MissionBoardText.Wind(m.WindDir, m.WindSpeedKt, m.WindGustKt)}"`; se não tiver: `$"{CurrentAirportICAO}: METAR indisponível"`. Trocar o `catch { }` desse método por `catch (Exception ex) { Debug.WriteLine(...) }`.
6. Hora da carreira: nas duas montagens de `MissionDisplayItem` (~l. 650 e ~l. 1225) atribuir `item.CareerClockUtc = pilot.CareerClockUtc` (na l. ~650 o piloto é `p`; nulo → não atribuir).

### 4.4 Layout novo da `MissionsView`
```
Linha 0: cabeçalho atual, sem mudança (título, CurrentLocation, FERRY, 3 métricas).
Linha 1: colunas  7*  |  3* (MinWidth 380)
  Esquerda (Grid com camadas):
    - FlightMapControl ocupando tudo (mesmas 7 ligações de hoje, l. 459–465).
    - Barra de filtros sobreposta no topo (Border #E6141C24, recolhível por ToggleButton "FILTROS ▾/▸"
      ligado por ElementName, sem VM): os 7 chips, busca, RAIO + MaxDistanceDisplay, Carga compatível,
      🔄 METAR, LIMPAR e o botão novo "☰ LISTA" (ToggleListDrawerCommand; destacado quando IsListDrawerOpen).
    - Gaveta LISTA: Border sobreposta na parte de baixo do mapa, altura 55 % do mapa, com cabeçalho
      "CONTRATOS (n)" e botão "×" (ToggleListDrawerCommand); dentro, o DataGrid atual **movido sem mudar
      colunas, larguras, SortMemberPath, estilo nem PreviewKeyDown**. Visível só com IsListDrawerOpen.
    - Estado vazio atual (texto e RESETAR FILTROS) centralizado sobre o mapa quando !HasFilteredMissions.
  Direita (Grid: * conteúdo rolável | Auto CTA):
    (a) MISSÃO SELECIONADA: selo CategoryShortTag (cores semânticas) + Title; Description (texto de RP);
        destino DestinationIcaoWithMsfsNotice + DestinationCity (tooltip DestinationTooltip) e selo MSFS;
        os 3 cartões ETE/CONSUMO/DISTÂNCIA; RUMO (HeadingDisplay); PISTA MÍN; prazo (DeadlineSummary com a
        regra de cor); CargoSummary (cor de carga perigosa); chips de SITUAÇÃO OPERACIONAL (carga/pax,
        pista, categoria com tooltip, VFR/IFR); selo SOBREPESO; EXPIRAÇÃO (selo + tooltip); XP;
        PAGAMENTO + ProfitPerNmDisplay; cartão METAR DESTINO atual + linha "ORIGEM: {OriginWeatherDisplay}";
        botão SelectedMissionBatchButtonText (ToggleMissionBatchCommand, parâmetro SelectedMissionItem).
        Sem missão: o texto de fallback atual ("Selecione um contrato...").
    (b) PRÉ-DESPACHO DO VOO: BatchSummary.Headline; lista BatchMissions (DestinationICAO, CategoryShortTag,
        PayloadFormatted, RewardMoney C0, botão "×" → RemoveMissionFromBatchCommand); totais
        (pax, carga, bagagem, pagamento, XP); nota "As pernas e o combustível do voo são montados no briefing."
    CTA no rodapé: o botão atual sem mudança (AcceptSelectedMissionsCommand, CanAcceptMission, CtaButtonText).
```
Cores, fontes e raios: os mesmos tokens de hoje (#141C24, #263545, #00E5FF etc.). Sem code-behind novo.

### 4.5 Inventário (o revisor confere um por um)
Cabeçalho: título · `CurrentLocation` · botão FERRY (tooltip) · CONTRATOS DISPONÍVEIS · SELECIONADOS EM LOTE · AEROPORTO DE PARTIDA.
Filtros: 7 chips com as cores atuais · busca (tooltip) · RAIO slider 50–1000 + `MaxDistanceDisplay` · Carga compatível · 🔄 METAR (tooltip) · LIMPAR.
Tabela (12 colunas): ✓ lote (cabeçalho marca todos) · DESTINO (ICAO, selo MSFS, cidade, tooltip) · OPERAÇÃO (selo + 🔒) · CARGA/PAX + SOBREPESO · DIST · RUMO · ETE · PISTA MÍN · METAR (ícone, categoria, tooltip) · EXPIRAÇÃO (selo, tooltip) · XP · PAGAMENTO + lucro/NM · Enter aceita.
Estado vazio: ícone, título, texto, RESETAR FILTROS.
Pré-despacho: rota origem ➔ destino com aviso MSFS · ETE · consumo gal + lb · distância · prazo (vermelho se urgente) · carga (âmbar se perigosa) · título · 4 chips · descrição · METAR destino (categoria, ícone, resumo, tooltip, "AO VIVO").
CTA: texto dinâmico, desabilitado sem seleção.

## 5. Testes (nome → cenário → resultado)
- `Wind_SemDados_RetornaTracos`: (null,null,null) → `"vento --"`.
- `Wind_Calmo`: (0,0,null) → `"calmo"`.
- `Wind_ComRajada`: (270,12,20) → `"270°/12G20 kt"`; (90,8,null) → `"090°/8 kt"`.
- `Wind_Variavel`: (null,5,null) → `"VRB/5 kt"`.
- `GameTimeWindow_SemRelogio_Vazio`: (null, 1.0) → `""`; (2026-01-01 10:00, 0) → `""`.
- `GameTimeWindow_Normal`: (10:00, 0.75) → `"Saída 10:00 · chegada 10:45 UTC (hora da carreira)"`.
- `GameTimeWindow_PassaMeiaNoite`: (23:30, 1.0) → chegada `"00:30"` com `"(+1d)"`.
- `Batch_Vazio`: [] → Count 0, Headline `"Nenhum contrato adicionado"`.
- `Batch_SomaTudo`: 2 entradas (2 pax, 100 lb, 20 lb, 500, 10) + (0, 300, 0, 800, 25) → Count 2, 2 pax, 400 lb, 20 lb, 1300, 35, `"2 contratos"`.

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 %.
2. `missions_golden.json` **deve ficar igual** (gerador não muda).
3. Missão com `RequiredPhase` acima da fase do piloto não aparece no mapa, na gaveta nem nos contadores; o resto continua visível.
4. Todo item do inventário § 4.5 existe na tela nova (relatório lista cada um com o elemento XAML onde ficou).
5. `MainViewModel.cs`: diff restrito à § 4.3 (`git diff --stat` + diff do arquivo no relatório). Sem regra de negócio no code-behind.
6. Relatório declara: visual não conferido na tela (usuário) e nada testado no MSFS.
7. `docs/CHANGELOG.md` (`## AAAA-MM-DD - Quadro em mapa: layout, painel e gaveta (QUADRO-MAPA-1) (Gemini)`) e `docs/sistemas/missoes-quadro.md` (layout novo, bloqueadas ocultas).
8. Um commit: `feat(missions): quadro centrado no mapa com painel e gaveta (QUADRO-MAPA-1)`.
