# Spec QUADRO-MAPA-2 — pinos por grupo e estado, missão local no ponto do contrato, cartão de hover

> **Revisada em 2026-11-29 após o teste do usuário (fix `81efcdd`, já na base):** o clique nos pinos não funcionava (o GMap captura o mouse no `MouseLeftButtonDown` para arrastar, então o `MouseLeftButtonUp` nunca chega) e foi corrigido; o **leque radial já existe e abre ao clicar na bolha** de missões no mesmo ponto (decisão do usuário: leque no clique, não fixo), com a geometria em `Domain/Missions/MissionPinFan.cs` (testada). Esta spec só **mantém** esse comportamento e acrescenta grupo/estado/hover/duplo clique. Itens marcados *(revisado)* substituem a versão anterior.

> **Depende da QUADRO-MAPA-1 integrada** (usa `MissionDisplayItem.AircraftDisplay`, `FlightTypeDisplay`, `GameTimeWindowDisplay`, `DestWindDisplay`, `MainViewModel.ToggleMissionBatchCommand` e `OriginWeatherDisplay`). Não mexe no `MainViewModel`.

## 1. Objetivo
No mapa do quadro, cada missão vira um pino com ícone do grupo de operação e cor do estado; missão local vai para o ponto do contrato (sem ponto, fica na origem e entra no leque que abre ao clicar na bolha); hover mostra um cartão rico (missão ou grupo) e duplo clique adiciona ao voo. A lógica de grupo, posição, leque e agrupamento fica em `Domain`, testável.

## 2. Fatos já levantados (não redescobrir)
- Plano: `docs/plans/quadro-mapa.md` § 2 (pinos, posição local, cartão, clique/duplo clique) e § 4 (decisões 2, 4, 5).
- `src/FlightCareer.UI/Utils/FlightMapControl.xaml.cs` (1.594 linhas; também usado em `BriefingView`, `FlightLogsView`, `DebugWindow`, `DebugOverlayWindow`, **só o quadro liga `MissionsSource`**):
  - DPs `MissionsSource` / `SelectedMission` (l. 64–74, 91–92); `OnMissionsSourceChanged` / `Missions_CollectionChanged` (l. 595–612); `OnSelectedMissionChanged` (l. 614–633) usa `GetMissionCoords` para desenhar a rota até o destino;
  - região "Clustering Dinâmico" (l. 1056–~1235): `UpdateMissionClusters()` agrupa a < 45 px em tela (`MainMap.FromLatLngToLocal`), bolha `[ n ]` (clique centraliza e `Zoom += 2`), pino individual com ICAO e `ToolTip` de texto (clique seleciona); `MissionCluster.Add` tem **bug**: a média de tela usa `screenPos` do último ponto para todos (`Missions.Average(m => screenPos.X)`); `GetMissionCoords(object)` devolve `DestLat/DestLon/DestinationICAO` do `MissionDisplayItem`;
  - `MainMap_OnMapZoomChanged` chama `UpdateMissionClusters` (l. 139).
- Missão local hoje: `OriginICAO == DestinationICAO` → `DestLat/DestLon` = origem, todas caem em cima do aeroporto (`MissionDisplayItem` l. 320: rumo "LOCAL").
- Pontos do contrato: `ContractMarkerBuilder.Build(IEnumerable<Mission>, Func<string, GeoPoint?>? = null)` → `ContractMapVisuals { Markers (MapContractMarker: Label, Lat, Lon, RadiusNm, Kind Point|Area|DropZone|Stop), SurveyArea (Corners, Legs), Routes }` (`Domain/Missions/ContractMarkerBuilder.cs`, `MapContractMarker.cs`). Já cobre sobrevoo/panorâmico (`OverflyWaypoints`), STOL, paraquedismo (DropZone), aerolevantamento (SurveyArea), trabalho aéreo (Area/Point; SAR nunca expõe o alvo) e escalas. Instrução local e TGL não têm ponto → leque.
- Subtipos e `board` do catálogo (`Infrastructure/Data/mission_catalog.json`): `Instrucao` (instrucao_local, circuito_tgl, navegacao_vfr, navegacao_vfr_ida, instrucao_ifr, adaptacao_noturna, cheque, instrucao_stol); `TaxiAereo` (inclui `panoramico`), `LinhaRegional`, `LinhaRegular`, `Medica`, `Carga`, `Sae` (aerolevantamento, paraquedismo, pulverizacao, reboque_planador, publicidade_aerea, patrulha_vigilancia, inspecao_linhas, monitoramento_trafego, sar, calibracao_auxilios); `Geral` (demo_flight, ferry_posicionamento, translado_manutencao, ferry_permit, check_flight, translado_piloto_agricola). Missão sem `SubId` (ferry manual, banco antigo) → `MissionBoardCategory.Classify` devolve pelo texto antigo.

## 3. Arquivos
- Criar: `src/FlightCareer.Domain/Missions/MissionPinLayout.cs` (§ 4.1) e `src/FlightCareer.Tests/Missions/MissionPinLayoutTests.cs`.
- Mexer: `FlightMapControl.xaml.cs` (só a região de missões do quadro + 2 DPs novas, § 4.2), `FlightMapControl.xaml` se precisar do `Popup`, `MissionsView.xaml` (só ligar as 2 DPs novas no `FlightMapControl`).
- **Fora do escopo:** `MainViewModel`, `MissionDisplayItem` (se faltar algo, parar e avisar no relatório), `ContractMarkerBuilder` (só consumir), rota/aeronave/contrato do mapa nas outras telas, briefing, catálogos.

## 4. Contrato

### 4.1 `Domain/Missions/MissionPinLayout.cs` (puro)
```csharp
public enum MissionPinGroup { Instrucao, Turismo, Passageiros, Carga, TrabalhoAereo, Translado }

public sealed record MissionPinInput(object Key, Mission Mission, double AirportLat, double AirportLon);
public sealed record MissionPinPlacement(object Key, MissionPinGroup Group, double Lat, double Lon,
    bool IsLocal, bool HasOwnPoint); // (revisado) sem campos de leque: o leque é do clique na bolha

public sealed record ScreenPin(int Index, double X, double Y);
public sealed record PinCluster(IReadOnlyList<int> Members, double X, double Y); // X/Y = centróide dos membros

public static class MissionPinLayout
{
    public static MissionPinGroup GroupOf(Mission m);
    public static bool IsLocal(Mission m);              // OriginICAO == DestinationICAO, ignorando caixa e espaços
    public static GeoPoint? PointOfInterest(Mission m); // só para missão local; ver regra abaixo
    public static IReadOnlyList<MissionPinPlacement> Place(IReadOnlyList<MissionPinInput> inputs);
    public static IReadOnlyList<PinCluster> Cluster(IReadOnlyList<ScreenPin> pins, double thresholdPx = 45);
}
```
- **`GroupOf`**: primeiro por `SubId`: `panoramico` → Turismo; `demo_flight` → Passageiros; os 5 de translado/ferry do `Geral` acima → Translado. Depois por `MissionBoardCategory.Classify(SubId, MissionCategoryType)`: Instrucao → Instrucao; Carga → Carga; Sae → TrabalhoAereo; TaxiAereo, LinhaRegional, LinhaRegular, Medica → Passageiros; Geral → Translado.
- **`PointOfInterest`** (`ContractMarkerBuilder.Build(new[] { m })`, sem resolvedor de aeroporto), na ordem: 1º marcador `DropZone`; 1º `Area`; centróide de `SurveyArea.Corners`; 1º `Point`; 1º `Stop`. Ignorar pontos (0,0). Nada → `null`. Exceção do builder → `Debug.WriteLine` e `null`.
- **`Place`** *(revisado)*: não local → posição do aeroporto (`AirportLat/Lon`). Local com ponto → o ponto, `HasOwnPoint true`. Local sem ponto → posição do aeroporto (vai para a bolha do aeroporto e para o leque no clique). Entradas com aeroporto (0,0) e sem ponto ficam fora do resultado (como hoje).
- **Leque** *(revisado)*: **não criar outra geometria**; usar `MissionPinFan.Offsets(count)` (já existe).
- **`Cluster`**: guloso na ordem de entrada, como hoje (junta ao grupo mais próximo a < `thresholdPx` do centróide), **com o centróide correto**.

### 4.2 `FlightMapControl` (só a região do quadro)
1. DPs novas: `ToggleBatchCommand` (`ICommand`, padrão null) e `OriginWeatherText` (`string`, padrão ""). Na `MissionsView`: `ToggleBatchCommand="{Binding ToggleMissionBatchCommand}"` e `OriginWeatherText="{Binding OriginWeatherDisplay}"`.
2. Cache: ao mudar `MissionsSource` (DP ou `CollectionChanged`), recalcular `MissionPinLayout.Place` uma vez (entrada: cada `MissionDisplayItem` → `Key = item`, `Mission = item.Mission`, aeroporto = `DestLat/DestLon`) e guardar; zoom/pan só reprojetam e reagrupam (`Cluster`), sem chamar o `ContractMarkerBuilder` de novo.
3. Assinar `PropertyChanged` de cada item (remover a assinatura dos antigos) para `IsSelectedForBatch`, e reagir a `SelectedMission`: redesenhar só os pinos (não a rota).
4. Pino individual (substitui o atual): borda arredondada, glifo do grupo + ICAO do destino. Glifos: Instrucao "🎓", Turismo "📷", Passageiros "👤", Carga "📦", TrabalhoAereo "🛠", Translado "✈". Cor por estado: disponível borda `#00E5FF` 1,2 px; selecionado (`ReferenceEquals(SelectedMission, item)`) borda/texto `#FFB300` 2 px e `ZIndex` acima dos outros; adicionado ao voo (`IsSelectedForBatch`) borda/texto `#00E676` com "✓" antes do glifo (adicionado e selecionado: âmbar + ✓).
5. *(revisado)* **Todo clique de pino, bolha e centro do leque é tratado no `MouseLeftButtonDown` com `e.Handled = true` e marca `_suppressNextMapClick`** — nunca `MouseLeftButtonUp` (o GMap captura o mouse para arrastar e o Up não chega). Manter `_expandedFanCenter`, `RenderMissionFan`, `MainMap_BackgroundMouseDown` (clique no fundo fecha o leque) e `SelectMissionFromMap`; os pinos do leque passam a usar o mesmo visual de grupo/estado do item 4 (com tipo e título, já que todos têm o mesmo ICAO). Clique simples seleciona (`SelectedMission = item`, como hoje). **Duplo clique** (`e.ClickCount == 2` no mesmo `MouseLeftButtonDown`) executa `ToggleBatchCommand` com o item, se `CanExecute`. Para missão local a rota continua origem→destino do contrato (`GetMissionCoords` não muda); o contrato da missão selecionada continua desenhado por `ContractMissions`.
6. **Cartão de hover** (um `Popup` reaproveitado, `AllowsTransparency`, `Placement="Mouse"` ou relativo ao pino, sem `ToolTip`): abre no `MouseEnter` do pino; fecha 250 ms depois do `MouseLeave` do pino, cancelando se o mouse entrar no cartão. Conteúdo do `MissionDisplayItem`: `FlightTypeDisplay` + `Title`; `RequiredPhaseDisplay` (tooltip `RequiredPhaseTooltip`); `Description` em até 3 linhas com reticências; avião `AircraftDisplay`; ETE `EteFormatted`; `OriginICAO ➔ DestinationICAO` + `GameTimeWindowDisplay`; METAR: linha "Origem: `OriginWeatherText`" e "Destino: `WeatherCategory` · `DestWindDisplay`"; `PayloadFormatted`; `RewardMoney` (C0) e `XpDisplay`; botão "+ ADICIONAR AO VOO"/"− REMOVER DO VOO" (conforme `IsSelectedForBatch`) que executa `ToggleBatchCommand`. Cores e fontes do quadro (#141C24, #263545, Inter/JetBrains Mono).
7. **Hover na bolha**: o mesmo `Popup` com a lista curta (até 8: glifo, ICAO, `CategoryShortTag`, `RewardMoney`), "+ n mais" se passar; clique numa linha seleciona a missão. O clique na bolha continua aproximando.
8. Remover o `MissionCluster` antigo (o agrupamento passa a ser `MissionPinLayout.Cluster`), mantendo o leque do item 5. `catch {}` novo proibido.

## 5. Testes (nome → cenário → resultado)
- `GroupOf_PorSubId`: `panoramico` → Turismo; `ferry_permit` → Translado; `demo_flight` → Passageiros; `circuito_tgl` → Instrucao; `sar` → TrabalhoAereo; `malotes` → Carga; `orgaos` → Passageiros; sem `SubId` com tipo antigo "Carga" → Carga.
- `IsLocal_IgnoraCaixa`: "sbmt"/"SBMT " → true; "SBMT"/"SBJD" → false.
- `PointOfInterest_Paraquedismo_UsaZonaDeSalto`: `ContractData` de `SkydiveContractData` → lat/lon da zona.
- `PointOfInterest_Sobrevoo_UsaPrimeiroPonto`: `OverflyWaypoints` com 2 coordenadas → a 1ª.
- `PointOfInterest_Aerolevantamento_UsaCentroDaArea`: `SurveyContractData` → centróide dos cantos.
- `PointOfInterest_InstrucaoLocal_Nulo`: sem `ContractData`/`OverflyWaypoints` → null.
- `Place_NaoLocal_NoAeroporto`; `Place_LocalComPonto_NoPonto`; `Place_LocalSemPonto_NoAeroporto`.
- `Cluster_Perto_Agrupa_CentroideCorreto`: (0,0),(10,0),(200,0) → grupos {0,1} em (5,0) e {2}.
- Usar missões montadas no teste (como em `ContractMarkerBuilderTests`/`MissionCoordinatesTests`); não depender do gerador.

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 %.
2. `missions_golden.json` **deve ficar igual**.
3. Diff do `FlightMapControl.xaml.cs` restrito à região do quadro + DPs novas (relatório: `git diff --stat` e lista dos métodos tocados); outras telas do mapa sem mudança de comportamento.
4. Nenhuma regra de grupo/posição/agrupamento no code-behind além da chamada ao `MissionPinLayout` e do desenho.
5. Relatório declara: visual, hover e duplo clique não conferidos na tela (usuário); nada testado no MSFS.
6. `docs/CHANGELOG.md` (`## AAAA-MM-DD - Quadro em mapa: pinos, missão local e cartão (QUADRO-MAPA-2) (Gemini)`) e `docs/sistemas/missoes-quadro.md`.
7. Um commit: `feat(missions): pinos por grupo, missão local no ponto e cartão de hover (QUADRO-MAPA-2)`.
