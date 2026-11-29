# Spec QUADRO-MAPA-5B — Dados de despacho do protótipo no quadro: aeródromos, METAR bruto, peso e balanceamento, demonstrativo estimado e avisos

> Pedido do usuário (2026-11-29): manter todas as informações atuais e trazer as que o protótipo "AeroDispatch EFB" tem e o quadro não. 2ª de 3 tarefas: **depende da QUADRO-MAPA-5A** (3 colunas, cartões); a 5C (mapa) usa dados criados aqui. Decisões em `docs/plans/quadro-mapa.md` § 4, itens 10 a 12.

## 0. Antes de começar
- Branch `feat/quadro-mapa-5b` saindo do `feat/quadro-mapa-5a` (com a 5A commitada). `git status` limpo; alteração que não é sua → **PARE e pergunte**.
- `MainViewModel.cs` é arquivo quente: leia inteiro antes de editar e mexa **só** no que a § 4.3 manda.

## 1. Objetivo
O quadro passa a mostrar, com dados reais do app: código do contrato; cartões de origem e destino (ICAO, nome, elevação, pista); METAR bruto da origem e do destino; QNH e vento da origem; a aeronave ativa com capacidade, assentos, alcance e velocidade; peso e balanceamento (carga × máximo, passageiros × assentos, combustível da viagem + reserva); demonstrativo estimado (pagamento − combustível − taxas); avisos de despacho no painel e o primeiro aviso no cartão.

## 2. Decisões que valem
**Do usuário (2026-11-29):** manter tudo o que o quadro mostra hoje e incluir o que falta e o protótipo tem.
**Do Claude:**
1. Avisos de despacho **não bloqueiam** o aceite: as regras de aceite do jogo não mudam (o protótipo bloqueia; aqui é "Atenção").
2. Reserva fixa de 45 min (como no protótipo).
3. Custo do combustível = só o da viagem, ao preço da origem (`FuelPriceService.GetCurrentPrice`, o mesmo do abastecimento).
4. Taxas = a mesma calculadora do fim de voo (`GroundServiceCalculator`), no destino, sem estacionamento.
5. Manutenção **não é estimada** (no jogo ela vem do desgaste): a linha diz "conforme desgaste" e o total se chama "Resultado estimado (sem manutenção)".
6. Código do contrato = "#" + 8 primeiros caracteres hexadecimais do `Id`.
7. **Ficam de fora** (sem dado ou não se aplica): contratante (não existe no dado; vem com os textos de RP de `missoes-locais-rp.md` § 6); reputação (não existe no jogo); seletor de aeronave no quadro (a troca continua no Hangar; o quadro mostra a ativa); saldo, XP e nível (já estão no menu lateral); manifesto/OFP, "simular pouso" e avisos tipo EICAS (o app tem briefing e voo próprios); "Atualizar quadro" (a renovação é regra do jogo); "Saindo de <base>" (o quadro só tem missões da base); waypoint com nome (rota A→B não tem; escalas já aparecem na rota); células de tempo (viram anel de METAR na 5C).

## 3. Fatos já levantados (não redescobrir)
- `src/FlightCareer.UI/ViewModels/MissionDisplayItem.cs`:
  - Construtor l. 296: `MissionDisplayItem(Mission mission, Airport? destAirport, PilotAircraft? activeAircraft, CareerPhase pilotPhase, Airport? originAirport = null)`.
  - Bloco `if (activeAircraft != null)` (~l. 355–400): `type = activeAircraft.AircraftType`; `speed` (padrão 110), `gph` (padrão 8), `maxPayload` (padrão 500), `maxPax`; `IsOverweight = !CabinConversion.IsMissionCompatible(...)`; `EstimatedHours`, `EteFormatted`, `EstimatedFuelGallons`, `EstimatedFuelLbs` (6 lb/gal). Sem aeronave: `AircraftDisplay = "Sem aeronave ativa"`.
  - Carga perigosa (~l. 425–447): `var dg = DangerousGoodsRules.Resolve(mission)`; `dg.CargoAircraftOnly`.
  - `ApplyRealMetar` (~l. 247) já guarda o METAR bruto do destino em `RawMetar`.
- `Domain/Entities/AircraftType.cs`: `Model`, `FuelType`, `RangeNM`, `MaxPayloadLbs`, `CruiseSpeedKts`, `MaxPax`, `FuelConsumptionGPH`, `MinRunwayLength`.
- `Domain/Entities/Airport.cs`: `ICAO`, `Name`, `ElevationFt`, `LongestRunwayFt`, `LongestRunwayPaved`, `Tier`.
- `Mission`: `Id` (Guid), `PayloadLbs`, `PassengerCount`, `DistanceNM`, `RewardMoney`.
- `Application/Services/FuelPriceService.cs` l. 14: `GetCurrentPrice(string fuelType, int airportTier = 3)` → USD por galão (padrão de tipo como em `CareerProgressionSimulator` l. 417: `FuelType ?? "AVGAS"`).
- `Domain/Services/AircraftWeightSpecs.cs` l. 160: `GetMtow(string? model, AircraftType? type)`.
- `Domain/Economy`: `GroundServiceCalculator.Calculate(FeeContext context, AirportFeeCatalog? catalog = null)` (catálogo padrão em cache; tier ≥ 4 não cobra) → `FeeLine(Code, Description, Quantity, UnitPrice, Total)`; `FeeContext(tier, icao, mtowLbs, passengers, hasMission, parkedGameHours)` — uso igual ao `FlightService` l. 380–392.
- `UI/Services/MetarService.cs`: `MetarInfo` com `RawMetar`, `AltimeterHpa` (double?), `WindDir`, `WindSpeedKt`, `WindGustKt`; `MissionBoardText.Wind(dir, spd, gust)` formata o vento.
- `MainViewModel.cs`: em `InitializeForPilotAsync` (~l. 1216) `var activeAircraft = pilot.Hangar.FirstOrDefault(a => a.Id == pilot.ActiveAircraftId);`; METAR da origem (~l. 1374): `if (metars.TryGetValue(CurrentAirportICAO, out var originMetar))` → `OriginWeatherDisplay = …`; senão (~l. 1378) "METAR indisponível".
- `MissionsView.xaml` depois da 5A: coluna 0 com cabeçalho da lista e o cartão (`DataTemplate`); coluna 2 com o painel direito de sempre (`ScrollViewer` com: cabeçalho e rota, selo + título + sobrepeso, destino detalhado, `Description`, cartões ETE/consumo/distância, métricas RUMO/PISTA/EXPIRAÇÃO/XP/PAGAMENTO, prazo, carga, situação operacional, METAR, botão adicionar/remover), pré-despacho do lote e CTA.

## 4. Arquivos e contrato

### 4.1 Criar `src/FlightCareer.Domain/Missions/MissionDispatchEstimator.cs` (puro)
```csharp
namespace FlightCareer.Domain.Missions;

public sealed record DispatchInput(
    double DistanceNm, double CruiseKts, double FuelGph, double FuelPricePerGallon,
    double PayloadLbs, double MaxPayloadLbs, int Passengers, int MaxPax,
    int RangeNm, int DestRunwayFt, int AircraftMinRunwayFt,
    bool IsOverweight, bool DangerousCargoWithPassengers,
    double Reward, double FeesTotal);

public sealed record DispatchEstimate(
    double TripHours, double TripFuelGal, double ReserveFuelGal, double TotalFuelGal,
    double FuelCost, double Fees, double NetBeforeMaintenance, int PayloadPercent,
    IReadOnlyList<string> Warnings);

public static class MissionDispatchEstimator
{
    public const double ReserveHours = 0.75;
    public const double DefaultCruiseKts = 110.0;
    public const double DefaultFuelGph = 8.0;
    public static DispatchEstimate Estimate(DispatchInput input);
    public static string ContractCode(Guid id);                 // "#" + id.ToString("N")[..8].ToUpperInvariant()
    public static string RunwayDisplay(int lengthFt, bool paved); // ≤ 0 → "—"; "3.000 ft" (+ " · sem pavimento")
    public static string ElevationDisplay(int? elevationFt);      // null → "—"; "2.120 ft"
}
```
Regras (números com `CultureInfo.GetCultureInfo("pt-BR")`):
- `cruise` = `CruiseKts > 0 ? CruiseKts : 110`; `gph` = `FuelGph > 0 ? FuelGph : 8`.
- `TripHours` = `max(0.1, DistanceNm / cruise)`; `TripFuelGal` = `round(TripHours × gph, 1)`; `ReserveFuelGal` = `round(gph × 0.75, 1)`; `TotalFuelGal` = `round(Trip + Reserve, 1)`.
- `FuelCost` = `round(TripFuelGal × max(0, FuelPricePerGallon), 0)`; `Fees` = `round(max(0, FeesTotal), 0)`; `NetBeforeMaintenance` = `Reward − FuelCost − Fees`.
- `PayloadPercent` = `MaxPayloadLbs > 0 ? (int)Math.Round(PayloadLbs / MaxPayloadLbs × 100) : 0`.
- `Warnings`, nesta ordem:
  1. `IsOverweight` → `$"Acima da capacidade da aeronave: {PayloadLbs:N0} de {MaxPayloadLbs:N0} lb, {Passengers} de {MaxPax} assentos"`;
  2. `RangeNm > 0 && DistanceNm > RangeNm` → `$"Fora do alcance: {DistanceNm:N0} NM (alcance {RangeNm:N0} NM)"`;
  3. `DestRunwayFt > 0 && AircraftMinRunwayFt > 0 && DestRunwayFt < AircraftMinRunwayFt` → `$"Pista do destino curta: {DestRunwayFt:N0} ft (a aeronave pede {AircraftMinRunwayFt:N0} ft)"`;
  4. `DangerousCargoWithPassengers` → `"Carga perigosa só em cargueiro: não pode levar passageiros"`.

### 4.2 `MissionDisplayItem.cs` (só acrescentar; não mudar o que existe)
1. Sempre (fora do bloco da aeronave): `ContractCode = MissionDispatchEstimator.ContractCode(mission.Id)`; `OriginName = originAirport?.Name` (vazio → `mission.OriginICAO`); `OriginElevationDisplay = ElevationDisplay(originAirport?.ElevationFt)`; `OriginRunwayDisplay = RunwayDisplay(originAirport?.LongestRunwayFt ?? 0, originAirport?.LongestRunwayPaved ?? true)`; `DestElevationFt = destAirport?.ElevationFt ?? 0`; `DestElevationDisplay` e `DestRunwayDisplay` iguais com `destAirport`.
2. No fim do bloco `if (activeAircraft != null)`, depois das estimativas de combustível de hoje:
   - `fuelPrice = FuelPriceService.GetCurrentPrice(type?.FuelType ?? "AVGAS", originAirport?.Tier ?? 3)`;
   - `fees = destAirport == null ? 0 : GroundServiceCalculator.Calculate(new FeeContext(destAirport.Tier, destAirport.ICAO ?? string.Empty, AircraftWeightSpecs.GetMtow(type?.Model, type), mission.PassengerCount, true, 0.0)).Sum(f => f.Total)`;
   - `dangerousWithPax = DangerousGoodsRules.Resolve(mission)?.CargoAircraftOnly == true && mission.PassengerCount > 0`;
   - `estimate = MissionDispatchEstimator.Estimate(new DispatchInput(mission.DistanceNM, speed, gph, fuelPrice, mission.PayloadLbs, maxPayload, mission.PassengerCount, maxPax, type?.RangeNM ?? 0, destAirport?.LongestRunwayFt ?? 0, type?.MinRunwayLength ?? 0, IsOverweight, dangerousWithPax, mission.RewardMoney, fees))`;
   - `HasDispatchEstimate = true` e as propriedades do item 3.
3. Propriedades novas (somente leitura, como as vizinhas): `HasDispatchEstimate`; `TripFuelDisplay` (`"{TripFuelGal:N1} gal"`); `ReserveFuelDisplay`; `TotalFuelDisplay` (`"{TotalFuelGal:N1} gal · {TotalFuelGal × 6:N0} lb"`); `FuelCostDisplay`, `FeesDisplay`, `NetEstimateDisplay` (`ToString("C0")`, como `RewardMoney` no XAML); `NetEstimateColor` (≥ 0 `#00E676`, senão `#FF5252`); `PayloadPercent`; `PayloadBarValue` (= `min(100, PayloadPercent)`); `PayloadBarColor` (> 100 `#FF5252`, > 85 `#FFB300`, senão `#00E676`); `PayloadCapacityDisplay` (`"{PayloadLbs:N0} / {maxPayload:N0} lb ({PayloadPercent}%)"`); `PaxCapacityDisplay` (`"{PassengerCount} / {maxPax}"`); `DispatchWarnings` (`IReadOnlyList<string>`); `HasDispatchWarnings`; `FirstDispatchWarning`; `ContractCode`; `OriginName`; `OriginElevationDisplay`; `OriginRunwayDisplay`; `DestElevationFt` (int); `DestElevationDisplay`; `DestRunwayDisplay`. Sem aeronave ativa: textos "—", lista vazia, `HasDispatchEstimate = false`.

### 4.3 `MainViewModel.cs` (arquivo quente; só isto)
1. `[ObservableProperty]`: `_activeAircraftSpecsDisplay` (string, `"Sem aeronave ativa"`), `_activeAircraftRangeNm` (double), `_originRawMetar` (string, `""`), `_originQnhDisplay` (string, `"—"`), `_originWindDisplay` (string, `"—"`), junto de `_originWeatherDisplay`.
2. Em `InitializeForPilotAsync`, logo depois de achar `activeAircraft` (~l. 1216): com aeronave, `ActiveAircraftSpecsDisplay = $"{prefix} · {model} · CAP {MaxPayloadLbs:N0} lb / {MaxPax} PAX · ALC {RangeNM:N0} NM · {CruiseSpeedKts} KT"` (prefixo e modelo como `MissionDisplayItem.AircraftDisplay`; campo ausente sai do texto) e `ActiveAircraftRangeNm = type?.RangeNM ?? 0`; sem aeronave, `"Sem aeronave ativa"` e 0.
3. Junto do `OriginWeatherDisplay` com METAR (~l. 1374): `OriginRawMetar = originMetar.RawMetar ?? ""`; `OriginQnhDisplay = originMetar.AltimeterHpa is double q ? $"{q:F0} hPa" : "—"`; `OriginWindDisplay = MissionBoardText.Wind(originMetar.WindDir, originMetar.WindSpeedKt, originMetar.WindGustKt)`. No ramo "METAR indisponível": `""`, `"—"`, `"—"`.

### 4.4 `MissionsView.xaml` (acrescentar; nada existente sai)
1. **Cabeçalho da lista:** abaixo de "Base … no lote", `ActiveAircraftSpecsDisplay` (mono 10.5, `#00E5FF`, reticências, ToolTip igual ao texto).
2. **Cartão:** 5ª linha visível com `HasDispatchWarnings`: "⚠ " + `FirstDispatchWarning` (mono 10, `#FF8A80`, reticências, ToolTip igual).
3. **Painel direito** (dentro do `ScrollViewer`):
   - a) Na linha do cabeçalho/rota, à direita: selo `ContractCode` (mono Bold 11, `#00E5FF`, fundo `#0B0F14`, borda `#263545`, CornerRadius 4, Padding 6,1).
   - b) Depois do "destino detalhado": `Grid` de 2 colunas com os cartões **ORIGEM (DEP)** e **DESTINO (ARR)** (fundo `#0B0F14`, borda `#263545`, CornerRadius 6, Padding 8,6): rótulo (mono 9.5, `#8B9BAE`); ICAO (mono Bold 16; origem `#FFB300` = `OriginICAO`; destino `#00E5FF` = `DestinationICAO`); nome (11, `#E2E8F0`, reticências: `OriginName` / `DestinationName`); "ELEV " + `…ElevationDisplay` + " • PISTA " + `…RunwayDisplay` (mono 10, `#8B9BAE`).
   - c) No cartão de METAR, embaixo do que existe: "ORIGEM  " + `OriginRawMetar` (`#6EE7B7`) e "DESTINO " + `SelectedMissionItem.RawMetar` (`#67E8F9`), mono 10.5, `TextWrapping="Wrap"`, cada linha oculta quando vazia.
   - d) Depois do METAR, cartão **PESO & BALANCEAMENTO** (visível com `HasDispatchEstimate`): título + `AircraftDisplay` (11, `#8B9BAE`); à direita `PayloadCapacityDisplay` (mono Bold 11, cor `PayloadBarColor`); `ProgressBar` Height 8, Maximum 100, Value `PayloadBarValue`, Foreground `PayloadBarColor`, fundo `#0B0F14`; 3 mini-cartões: PASSAGEIROS `PaxCapacityDisplay`; COMB. TOTAL `TotalFuelDisplay` (ToolTip "Viagem " + `TripFuelDisplay` + " + reserva de 45 min " + `ReserveFuelDisplay`); ETE `EteFormatted`.
   - e) Cartão **DEMONSTRATIVO ESTIMADO** (visível com `HasDispatchEstimate`), linhas mono 11: "Pagamento" / "+ " + `RewardMoney` C0 (`#00E676`); "Combustível (" + `TripFuelDisplay` + ")" / "− " + `FuelCostDisplay` (`#FF8A80`); "Taxas no destino" / "− " + `FeesDisplay` (`#FF8A80`); "Manutenção" / "conforme desgaste" (`#8B9BAE`, itálico); separador; "RESULTADO ESTIMADO (sem manutenção)" / `NetEstimateDisplay` (Bold 13, `NetEstimateColor`).
   - f) Cartão de avisos (visível com `HasDispatchWarnings`): fundo `#2E1214`, borda `#FF5252` 1, CornerRadius 6, Padding 10,8; "⚠ ATENÇÃO NO DESPACHO" (mono Bold 11, `#FF5252`) + `ItemsControl` de `DispatchWarnings` ("• " + texto, 11, `#FFCDD2`, `Wrap`).
   - A ordem fica: … METAR → d → e → f → botão adicionar/remover. Nada do que já existe muda de lugar ou some.

### 4.5 Fora do escopo
`FlightMapControl` (mapa é a 5C), regras de aceite (`AcceptSelectedMissionsAsync`, `CanAcceptMission`), `FlightService`, `FuelPriceService`, `GroundServiceCalculator`, catálogos, `missions_golden.json`, briefing, HUD.

## 5. Testes (`src/FlightCareer.Tests/Missions/MissionDispatchEstimatorTests.cs`)
- `Estimate_CombustivelViagemReservaETotal`: 220 NM, 110 kt, 10 gph → 2,0 h; 20,0 gal; reserva 7,5; total 27,5.
- `Estimate_PadroesQuandoZero`: cruzeiro 0 e consumo 0 → usa 110 kt e 8 gph (220 NM → 16,0 gal; reserva 6,0).
- `Estimate_TempoMinimo`: 5 NM a 110 kt → 0,1 h.
- `Estimate_CustoTaxasEResultado`: 20,0 gal × 7,5 = 150; taxas 80,4 → 80; pagamento 1.000 → 770.
- `Estimate_PercentualDeCarga`: 900 de 1.200 lb → 75; máximo 0 → 0.
- `Estimate_AvisosNaOrdemComTextoExato`: as 4 condições → os 4 textos da § 4.1, nesta ordem, com números em pt-BR (ex.: "1.200").
- `Estimate_SemAvisos`: nada disparado → lista vazia.
- `Estimate_AlcanceOuPistaDesconhecidos_SemAviso`: alcance 0 e pista 0 → sem os avisos 2 e 3.
- `ContractCode_OitoHexMaiusculos`: `0f8fad5b-d9cb-469f-a165-70867728950e` → "#0F8FAD5B".
- `RunwayDisplay_Formatos`: (3000, true) → "3.000 ft"; (2500, false) → "2.500 ft · sem pavimento"; (0, true) → "—".
- `ElevationDisplay_Formatos`: 2120 → "2.120 ft"; null → "—".

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 % (saída filtrada).
2. `missions_golden.json` igual.
3. Diff do `MainViewModel.cs` só com a § 4.3 (colar no relatório); `MissionDisplayItem.cs` só com acréscimos (nenhuma linha existente alterada além do fim do bloco da aeronave).
4. **Inventário:** o relatório confirma que tudo o que o painel e o cartão mostravam antes continua lá, e lista cada item novo e onde aparece.
5. Lista para o usuário conferir na tela: aeronave ativa com CAP/ALC/KT no topo da lista; aviso no cartão quando houver; código do contrato; cartões ORIGEM/DESTINO com elevação e pista; METAR bruto de origem e destino; peso e balanceamento com barra (verde/âmbar/vermelha); combustível com reserva no tooltip; demonstrativo com resultado verde ou vermelho; avisos de despacho; nada antigo sumiu.
6. Relatório declara: visual não conferido na tela; nada testado no MSFS; valores do demonstrativo são estimativa (o fim de voo continua calculando o real).
7. `docs/CHANGELOG.md`: `## 2026-11-29 - Dados de despacho no quadro (QUADRO-MAPA-5B) (Gemini)`; `docs/sistemas/missoes-quadro.md`: acrescentar o que o painel e o cartão passam a mostrar.
8. Relatório `docs/reviews/QUADRO-MAPA-5B-relatorio.md` com a checklist de `docs/agents/ORQUESTRACAO.md` item a item.
9. Um commit: `feat(missions): dados de despacho no quadro (QUADRO-MAPA-5B)`. `git add` só dos arquivos da tarefa.
