# Spec QUADRO-MAPA-3 — cartão "Informação" de cada missão no briefing

> Independente da QUADRO-MAPA-1 e 2 (não usa nada delas; pode ser feita antes, depois ou em paralelo, sem tocar nos mesmos arquivos).

## 1. Objetivo
No briefing, a primeira perna de cada missão mostra um cartão "Informação" (tipo + título, texto de RP completo e detalhes: avião, origem, destino, duração, passageiros + piloto, carga e bagagem, prazo), no lugar da linha solta de `Description`, com o texto montado por uma classe pura em `Domain`.

## 2. Fatos já levantados (não redescobrir)
- Plano: `docs/plans/quadro-mapa.md` § 3 e § 4 (decisão 6: o texto de RP é o `Description` atual).
- `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs` (**arquivo quente**, 952 linhas): `RebuildItineraryAndValidateAsync()` (l. 296); laço das pernas com `missionsWithCoordinates` (l. 325, `HashSet<Mission>`: a 1ª perna de cada missão recebe `CoordinatePoints`, l. 457–461); `aptOrigin`/`aptDest` buscados por perna (l. 330–331); `new FlightLegModel { ... }` (l. 463–490). Aeronave: `[ObservableProperty] _hangarAircraftPrefix` (l. 54), `_hangarAircraftModel` (l. 53), `_hangarAircraftCruiseSpeed` (l. 58, padrão 110).
- `FlightLegModel.cs`: `AssociatedMission`, `MissionTitle`, `CoordinatePoints`, `HasAssociatedMission`, `HasCoordinatePoints` (l. 36–37).
- `BriefingView.xaml` l. 155–211: bloco do contrato (visível com `HasAssociatedMission`): `MissionTitle` + `RewardMoney`, depois `AssociatedMission.Description` (l. 163–164), depois o bloco COORDENADAS.
- `Mission`: `Title`, `Description`, `SubId`, `OriginICAO`, `DestinationICAO`, `DistanceNM`, `PassengerCount`, `CargoWeightLbs`, `LuggageWeightLbs`, `CargoName`, `ExpirationTime`, `Urgency`. Tipo de missão: `MissionCatalog.Shared.Get(subId)?.Name`, reserva `MissionBoardCategory.ShortTag(MissionBoardCategory.Classify(SubId, MissionCategoryType))`. `Airport.Name`, `Airport.City`.
- ETE do quadro (`MissionDisplayItem` l. 367–371): `hours = Max(0.1, DistanceNM / cruzeiro)`; texto `"{h}h {m:D2}m"` ou `"{m} min"`. O cartão usa a mesma conta (não a soma das pernas).

## 3. Arquivos
- Criar: `src/FlightCareer.Domain/Missions/MissionInfoCard.cs` (§ 4.1) e `src/FlightCareer.Tests/Missions/MissionInfoCardTests.cs`.
- Mexer: `FlightLegModel.cs` (+ `InfoCard`, `HasInfoCard`), `BriefingViewModel.cs` (passo a passo § 4.2), `BriefingView.xaml` (só o bloco l. 155–211, § 4.3).
- **Fora do escopo:** resto do briefing (W&B, gatekeeper, mapa, cabeçalho, validações), `BriefingLegPlanner`, quadro de missões, textos de `mission_texts.json`, `MainViewModel`.

## 4. Contrato

### 4.1 `Domain/Missions/MissionInfoCard.cs` (puro)
```csharp
public sealed record MissionInfoCard(
    string TypeDisplay,      // nome do catálogo, senão ShortTag
    string Title,
    string StoryText,        // Mission.Description; vazio → "Sem descrição do contrato."
    string AircraftLine,     // "PP-ABC · Cessna 152"; prefixo vazio ou "---" → "Sem aeronave ativa"
    string OriginLine,       // "SBMT · Campo de Marte" (sem nome → só o ICAO)
    string DestinationLine,  // idem; missão local → "SBMT · Campo de Marte (voo local, retorno à origem)"
    string DurationLine,     // "1h 05m" / "35 min"
    string PeopleLine,       // ver PassengersWithPilot
    string LoadLine,         // ver regra
    string DeadlineLine);    // "Validade do contrato até 30/11/2026 14:00"

public static class MissionInfoCardBuilder
{
    public static string PassengersWithPilot(int pax);
    // 0 → "Somente o piloto"; 1 → "1 passageiro + piloto"; n → "n passageiros + piloto"; negativo → como 0.

    public static string Load(double cargoLbs, double luggageLbs, string? cargoName);
    // ambos 0 → "Sem carga nem bagagem";
    // "Carga: 300 lb (Malotes) · Bagagem: 40 lb" — omite a parte que for 0; nome da carga só se não vazio;
    // libras arredondadas, separador de milhar com "." (pt-BR): 1500 → "1.500 lb".

    public static string Duration(double distanceNm, double cruiseKts); // cruiseKts <= 0 → 110

    public static MissionInfoCard Build(Mission mission, string? aircraftPrefix, string? aircraftModel,
        double cruiseKts, string? originName, string? destinationName);
}
```
Datas e números com `CultureInfo.GetCultureInfo("pt-BR")`.

### 4.2 `BriefingViewModel` — passo a passo (arquivo quente: mexer só nisto)
1. Antes do laço (junto da l. 325): `var airportNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);` e uma função local assíncrona que busca `Airport.Name` por ICAO no `_context.Airports` uma vez por ICAO (vazio se não achar).
2. No mesmo `if` que hoje decide `legCoords` (`plan.Mission != null && missionsWithCoordinates.Add(plan.Mission)`, l. 458), montar também `MissionInfoCard? infoCard = MissionInfoCardBuilder.Build(plan.Mission, HangarAircraftPrefix, HangarAircraftModel, HangarAircraftCruiseSpeed, nomeOrigem, nomeDestino)` com os nomes de `plan.Mission.OriginICAO` e `DestinationICAO` (não os da perna). Fora desse `if`, `infoCard = null`.
3. No `new FlightLegModel { ... }` acrescentar `InfoCard = infoCard`. Nada mais no método muda.

### 4.3 `BriefingView.xaml` — bloco do contrato
- Quando `HasInfoCard`: cartão "INFORMAÇÃO" (fundo `#0B0F14`, borda `#263545`, raio 4) com `TypeDisplay` (selo ciano) + `Title`; `StoryText` completo (quebra de linha, sem limite); grade "DETALHES" em pares rótulo/valor: Aeronave, Origem, Destino, Duração estimada, A bordo (`PeopleLine`), Carga e bagagem (`LoadLine`), Prazo (`DeadlineLine`).
- A linha atual de `AssociatedMission.Description` (l. 163–164) passa a aparecer **só quando `HasInfoCard` é falso** (pernas seguintes da mesma missão), para o texto não sair duplicado. `MissionTitle` + `RewardMoney` e o bloco COORDENADAS ficam como estão.

## 5. Testes (nome → cenário → resultado)
- `PassengersWithPilot_Zero` → "Somente o piloto"; `_Um` → "1 passageiro + piloto"; `_Tres` → "3 passageiros + piloto"; `_Negativo` → "Somente o piloto".
- `Load_Vazio` → "Sem carga nem bagagem"; `Load_SoCargaComNome`: (300, 0, "Malotes") → "Carga: 300 lb (Malotes)"; `Load_SoBagagem`: (0, 40, null) → "Bagagem: 40 lb"; `Load_Ambos_Milhar`: (1500, 40, "") → "Carga: 1.500 lb · Bagagem: 40 lb".
- `Duration_Minutos`: (55, 110) → "30 min"; `Duration_Horas`: (220, 110) → "2h 00m"; `Duration_CruzeiroZero`: (110, 0) → "1h 00m"; distância 0 → "6 min" (mínimo 0,1 h).
- `Build_SemAeronave`: prefixo "---" → `AircraftLine` "Sem aeronave ativa".
- `Build_Local`: origem = destino → `DestinationLine` com "(voo local, retorno à origem)".
- `Build_SemDescricao` → `StoryText` "Sem descrição do contrato.".
- `Build_TipoDoCatalogo`: `SubId = "panoramico"` → `TypeDisplay` = nome do catálogo; `SubId` desconhecido → ShortTag ("GERAL").

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 %.
2. `missions_golden.json` **deve ficar igual**.
3. Diff do `BriefingViewModel.cs` restrito à § 4.2 (relatório com `git diff --stat` e o diff do arquivo); nenhuma informação atual do briefing sumiu.
4. Relatório declara: visual não conferido na tela (usuário); nada testado no MSFS.
5. `docs/CHANGELOG.md` (`## AAAA-MM-DD - Briefing: cartão Informação da missão (QUADRO-MAPA-3) (Gemini)`) e `docs/sistemas/missoes-quadro.md`.
6. Um commit: `feat(briefing): cartão Informação de cada missão (QUADRO-MAPA-3)`.
