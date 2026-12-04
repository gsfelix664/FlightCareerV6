# MP-2 — Regras de capacidade do manifesto por perna (só avisos)

**Branch:** feat/mp-2-capacidade · **Commit:** (commit único na branch após este relatório) · **Data:** 2026-12-04

## Plano (antes de codar)
- Adicionar `ExclusiveCabin` em `MissionDefinition.cs` e `"exclusiveCabin": true` nos 22 IDs especificados de `mission_catalog.json` sem reformatar o JSON nem alterar `missions_golden.json`.
- Criar `src/FlightCareer.Domain/Missions/ManifestRules.cs` com `AircraftLoadLimits`, `ManifestIssueKind`, `ManifestIssue`, `IsExclusiveCabin`, `CheckLoad`, `CheckLegs`, `MtowIssue` e `FormatWarning`.
- Integrar `ManifestRules` no aceite (`AcceptSelectedMissionsAsync`) e em `StartFlight` de `MainViewModel.cs` apenas como confirmação `YesNo` não bloqueante.
- Adicionar `CapacityWarning`/`HasCapacityWarning` no `BriefingViewModel.cs` e banner correspondente em `BriefingView.xaml`, e ajustar o CASO 2 do gate pré-voo em `ValidatePreFlightConditions` para usar a carga da perna de partida (`DepartureLegLoad`).
- Criar `src/FlightCareer.Tests/Missions/ManifestRulesTests.cs`, executar build/testes, atualizar `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` e commitar em `feat/mp-2-capacidade`.

## O que foi feito
- `src/FlightCareer.Domain/Missions/MissionDefinition.cs` e `src/FlightCareer.Infrastructure/Data/mission_catalog.json`: propriedade `ExclusiveCabin` (padrão `false`) e inserção cirúrgica de 22 linhas `"exclusiveCabin": true,` logo após `"vip"` nos 22 IDs definidos na spec § 4.1, mantendo UTF-8 sem BOM e CRLF intactos.
- `src/FlightCareer.Domain/Missions/ManifestRules.cs` (novo): lógica pura de domínio para cálculo de limites (`AircraftLoadLimits.From`), verificação por perna (`CheckLoad` / `CheckLegs`) na ordem `PaxInCargoCabin` / `Seats` → `Payload` → `CargoOverHold` → `DangerousGoods` → `ExclusiveCabin`, formatação de MTOW (`MtowIssue`) e resumo (`FormatWarning` em `pt-BR`).
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: no aceite, substitui o bloco `totalBatchPayload`/`totalBatchPax` por `ManifestScope.Split(ActiveMissions, local).OnBoard` + novos itens no local (sem duplicar) avaliados via `BriefingLegPlanner.Plan` + `ManifestRules.CheckLegs`; em `StartFlight`, avalia `flightMissions` por perna após `dgFlightReason` e antes de `groundingDefects`, exibindo `MessageBox` `YesNo` sem bloquear por capacidade. Travas existentes mantidas intactas.
- `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs` e `src/FlightCareer.UI/Views/BriefingView.xaml`: armazenado `_activeAircraftConfiguration` em `LoadPilotAndAircraftContextAsync`; adicionados `CapacityWarning`/`HasCapacityWarning` preenchidos em `RebuildItineraryAndValidateAsync` com `CheckLegs` + `MtowIssue` (zerado sem missões ou sem tipo de aeronave); adicionado banner amarelo logo abaixo de `ElsewhereContractsWarning` usando `{StaticResource FontBody}`; no CASO 2 do gate pré-voo (`ValidatePreFlightConditions`), `plannedPayload`, textos do item 3 e campos `Planned*` do `GateInput` passam a usar `DepartureLegLoad()` (`RouteLegs[0]`, com fallback para os totais do manifesto quando sem pernas). CASO 1 (em voo) inalterado.
- `src/FlightCareer.Tests/Missions/ManifestRulesTests.cs` (novo): 17 testes unitários xUnit cobrindo todos os cenários da spec § 5 e `MtowIssue`.
- `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md`: registro da entrega e atualização do estado do sistema.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100 % — verificado após todas as edições de código (`0 Error(s)`, `1851` aprovados, `0` falhas).
- [x] `missions_golden.json` inalterado — confirmado em `git status --short` e pela aprovação de `MissionCatalogEquivalenceTests`.
- [x] `git diff --stat` com alterações estritas ao escopo — `mission_catalog.json` com exatas `22 insertions(+)`; `MainViewModel.cs` e `BriefingViewModel.cs` alterados apenas nos trechos do § 4.3/4.4.
- [x] Relatório declara explicitamente o que não foi testado na tela nem no MSFS — seção "Não testado" abaixo.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados conforme § 6.5 da spec.
- [x] Commit único na branch `feat/mp-2-capacidade` com mensagem `feat(missions): avisos de capacidade do manifesto por perna (MP-2)` (sem push).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos nos arquivos alterados (`BUILD_EXIT=0`; 87 avisos pré-existentes na solução).
- `dotnet test src/FlightCareer.Tests --no-build`: 1.851 aprovados, 0 falhas, 0 ignorados (`TEST_EXIT=0`, incluindo os 17 novos testes em `ManifestRulesTests` e `TipografiaTests`).

## Não testado
- Não testado visualmente nem interativamente na tela do aplicativo WPF (`MissionsView`, diálogos `MessageBox` de aceite e `StartFlight`, banner `CapacityWarning` em `BriefingView` e atualização do Telemetry Gatekeeper).
- Não testado conectado ao MSFS 2020/2024 via SimConnect.

## Dúvidas e decisões para o revisor
- Em `AircraftLoadLimits.From`, quando `hasConvertibleCabin == true` e `IsCargoConfiguration(configuration) == true`, mantivemos `MaxPayloadLbs = maxPayloadLbs` conforme o comentário literal do § 4.2 da spec (enquanto `MaxCargoLbs` recebe `effective.MaxCargoLbs`, expandido até 130% pela remoção dos assentos). Caso o revisor deseje que a checagem de `Payload` em cabine conversível configurada para carga use `effective.MaxCargoLbs` em vez de `maxPayloadLbs`, basta ajustar `MaxPayloadLbs` nesse retorno em `AircraftLoadLimits.From`.
