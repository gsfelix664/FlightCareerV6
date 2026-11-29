# QUADRO-MAPA-3 — cartão "Informação" de cada missão no briefing

**Branch:** feat/quadro-mapa-3 · **Commit:** `feat(briefing): cartão Informação de cada missão (QUADRO-MAPA-3)` · **Data:** 2026-11-29

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Missions/MissionInfoCard.cs` com o record `MissionInfoCard` e o builder puro `MissionInfoCardBuilder` (`PassengersWithPilot`, `Load`, `Duration`, `Build`) usando `CultureInfo("pt-BR")`.
- Criar `src/FlightCareer.Tests/Missions/MissionInfoCardTests.cs` cobrindo todos os cenários da § 5 da spec e validação completa de `Build`.
- Adicionar `InfoCard` e `HasInfoCard` em `FlightLegModel.cs`.
- Atualizar exclusivamente `RebuildItineraryAndValidateAsync()` em `BriefingViewModel.cs` conforme a § 4.2 (cache `airportNames` por ICAO, construção do `InfoCard` na primeira perna de cada missão e atribuição no `FlightLegModel`).
- Atualizar apenas o bloco do contrato (l. 155–211) em `BriefingView.xaml` com o cartão `INFORMAÇÃO` (`HasInfoCard`) e restringindo `AssociatedMission.Description` a `HasInfoCard == false`.
- Rodar `dotnet build src/FlightCareer.slnx` e `dotnet test src/FlightCareer.Tests`, verificar `missions_golden.json` intocado e atualizar `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md`.

## O que foi feito
- `src/FlightCareer.Domain/Missions/MissionInfoCard.cs`: implementado record `MissionInfoCard` (10 campos) e `MissionInfoCardBuilder` (`PassengersWithPilot`, `Load`, `Duration`, `Build`) com formatação `pt-BR`, tipo via `MissionCatalog.Shared.Get(subId)?.Name` ou `MissionBoardCategory.ShortTag`, texto de fallback `"Sem descrição do contrato."`, aeronave `"Sem aeronave ativa"` para prefixo vazio/`"---"`, sufixo `"(voo local, retorno à origem)"` quando origem == destino e cálculo de duração idêntico ao quadro (`Math.Max(0.1, distanceNm / speed)` com fallback `110.0`).
- `src/FlightCareer.Tests/Missions/MissionInfoCardTests.cs`: criados 17 testes unitários cobrindo todos os métodos e casos pedidos na § 5 da spec.
- `src/FlightCareer.UI/ViewModels/FlightLegModel.cs`: adicionados `[ObservableProperty] private MissionInfoCard? _infoCard;`, `HasInfoCard` e `OnInfoCardChanged`.
- `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`: em `RebuildItineraryAndValidateAsync()`, adicionados cache `airportNames` + função local `GetAirportNameAsync`, geração de `infoCard` no `if` da primeira perna (`missionsWithCoordinates.Add(plan.Mission)`) com os ICAOs de `plan.Mission`, e `InfoCard = infoCard` no `new FlightLegModel`.
- `src/FlightCareer.UI/Views/BriefingView.xaml`: adicionada visibilidade inversa (`InverseBooleanToVisibilityConverter`) na linha `AssociatedMission.Description` para não duplicar texto e inserido o cartão `INFORMAÇÃO` (`#0B0F14`, borda `#263545`, raio 4) com selo ciano (`TypeDisplay`) + `Title`, `StoryText` completo e grade `DETALHES` (Aeronave, Origem, Destino, Duração estimada, A bordo, Carga e bagagem, Prazo).
- `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md`: atualizados com o resumo da entrega.

## Diff de `BriefingViewModel.cs` e `git diff --stat` (código antes da doc)
`git diff --stat` dos arquivos de código:
```text
 .../ViewModels/BriefingViewModel.cs                | 24 +++++++++
 src/FlightCareer.UI/ViewModels/FlightLegModel.cs   |  3 ++
 src/FlightCareer.UI/Views/BriefingView.xaml        | 63 +++++++++++++++++++++-
 3 files changed, 89 insertions(+), 1 deletion(-)
```
(Além dos 2 arquivos novos: `src/FlightCareer.Domain/Missions/MissionInfoCard.cs` e `src/FlightCareer.Tests/Missions/MissionInfoCardTests.cs`.)

Diff integral de `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`:
```diff
diff --git a/src/FlightCareer.UI/ViewModels/BriefingViewModel.cs b/src/FlightCareer.UI/ViewModels/BriefingViewModel.cs
index f5f63e9..92a5193 100644
--- a/src/FlightCareer.UI/ViewModels/BriefingViewModel.cs
+++ b/src/FlightCareer.UI/ViewModels/BriefingViewModel.cs
@@ -323,6 +323,19 @@ namespace FlightCareer.UI.ViewModels
                 double totalDistance = 0;
                 int legIndex = 1;
                 var missionsWithCoordinates = new HashSet<Mission>();
+                var airportNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
+                async System.Threading.Tasks.Task<string> GetAirportNameAsync(string? icao)
+                {
+                    if (string.IsNullOrWhiteSpace(icao)) return string.Empty;
+                    string key = icao.Trim();
+                    if (airportNames.TryGetValue(key, out var cached)) return cached;
+                    string name = await _context.Airports
+                        .Where(a => a.ICAO == key)
+                        .Select(a => a.Name)
+                        .FirstOrDefaultAsync() ?? string.Empty;
+                    airportNames[key] = name;
+                    return name;
+                }
 
                 for (int i = 0; i < legPlans.Count; i++)
                 {
@@ -455,9 +468,19 @@ namespace FlightCareer.UI.ViewModels
                     string legEte = lh > 0 ? $"{lh}h {lm:D2}m" : $"{lm} min";
 
                     IReadOnlyList<Domain.Missions.MissionCoordinatePoint> legCoords = Array.Empty<Domain.Missions.MissionCoordinatePoint>();
+                    MissionInfoCard? infoCard = null;
                     if (plan.Mission != null && missionsWithCoordinates.Add(plan.Mission))
                     {
                         legCoords = Domain.Missions.MissionCoordinates.For(plan.Mission);
+                        string nomeOrigem = await GetAirportNameAsync(plan.Mission.OriginICAO);
+                        string nomeDestino = await GetAirportNameAsync(plan.Mission.DestinationICAO);
+                        infoCard = MissionInfoCardBuilder.Build(
+                            plan.Mission,
+                            HangarAircraftPrefix,
+                            HangarAircraftModel,
+                            HangarAircraftCruiseSpeed,
+                            nomeOrigem,
+                            nomeDestino);
                     }
 
                     RouteLegs.Add(new FlightLegModel
@@ -469,6 +492,7 @@ namespace FlightCareer.UI.ViewModels
                         MissionTitle = plan.Mission?.Title ?? fallbackTitle,
                         RewardMoney = reward,
                         CoordinatePoints = legCoords,
+                        InfoCard = infoCard,
                         OriginMsfsIdent = aptOrigin?.MsfsIdent ?? plan.From,
                         DestinationMsfsIdent = aptDest?.MsfsIdent ?? plan.To,
                         OriginLat = originLat,
```

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 % (1.439/1.439 aprovados).
- [x] `missions_golden.json` mantido intacto (não aparece no `git status` nem foi tocado).
- [x] Diff do `BriefingViewModel.cs` restrito à § 4.2 (transcrito acima); nenhuma informação atual do briefing sumiu (`MissionTitle`, `RewardMoney`, `AssociatedMission.Description` em pernas seguintes e `COORDENADAS` preservados).
- [x] Relatório declara explicitamente o que não foi conferido na tela nem testado no MSFS.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados.
- [x] Commit único `feat(briefing): cartão Informação de cada missão (QUADRO-MAPA-3)` na branch `feat/quadro-mapa-3`.

## Build e testes
- `dotnet build src/FlightCareer.slnx`: 0 erros, 0 avisos novos nos arquivos criados/alterados.
- `dotnet test src/FlightCareer.Tests`: 1.439 aprovados, 0 falhas, 0 ignorados (17 novos em `MissionInfoCardTests`: `PassengersWithPilot_Zero`, `PassengersWithPilot_Um`, `PassengersWithPilot_Tres`, `PassengersWithPilot_Negativo`, `Load_Vazio`, `Load_SoCargaComNome`, `Load_SoBagagem`, `Load_Ambos_Milhar`, `Duration_Minutos`, `Duration_Horas`, `Duration_CruzeiroZero`, `Duration_DistanciaZero`, `Build_SemAeronave`, `Build_Local`, `Build_SemDescricao`, `Build_TipoDoCatalogo`, `Build_Completo_FormataTodosOsCampos`).

## Não testado
- Visual não conferido na tela (depende do usuário abrir o app e inspecionar o briefing).
- Nada testado no MSFS.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida. Pequena decisão de borda em `MissionInfoCardBuilder.Build`: quando `mission.ExpirationTime == default`, `DeadlineLine` retorna `"Sem prazo definido"` para evitar exibir `"01/01/0001 00:00"`.
