# PESO-DICA-2 — Peso sugerido por espaço do avião carregado (briefing)

**Branch:** feat/peso-por-espaco · **Data:** 2026-12-20

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Fuel/PayloadPlanner.cs` (domínio puro) com `Classify`, `DisplayName` e `Suggest` conforme o contrato da spec.
- Alterar apenas `PreFlightGate.BuildWeightHint` para aceitar `bool includeNoCargoTip = true` e omitir a última linha quando `false`.
- Criar `src/FlightCareer.UI/Services/PayloadStationReader.cs` (só leitura, definições SimConnect `5000` e `5001`, decodificação UTF-8 de `STRING256` via `byte[]` com `Pack = 1`).
- Integrar `PayloadRows` (`PayloadRowModel`), `CgHintText`/`CgHintColor` e atualização em tempo real em `BriefingViewModel.cs` e renderizar a tabela dentro do quadro "COMO DISTRIBUIR O PESO" em `BriefingView.xaml`.
- Linkar `payload-stations-msfs2024.json` no `FlightCareer.Tests.csproj`, criar `PayloadPlannerTests.cs` (incluindo os 76 modelos) e adicionar `BuildWeightHint_SemDicaDeCarga_OmiteUltimaLinha` em `PreFlightGateTests.cs`.
- Atualizar `docs/sistemas/simconnect.md` e `docs/CHANGELOG.md`, validar build/testes/diff e commitar na branch `feat/peso-por-espaco`.

## O que foi feito
- `src/FlightCareer.Domain/Fuel/PayloadPlanner.cs`: implementado `PayloadStationKind`, `PayloadStation`, `PayloadSuggestion` e `PayloadPlanner` (`PersonLbs = 170`, `CopilotCargoLimitLbs = 200`, `Classify`, `DisplayName`, `Suggest`).
- `src/FlightCareer.Domain/Missions/PreFlightGate.cs`: `BuildWeightHint` recebeu `bool includeNoCargoTip = true` para omitir a dica de falta de aba de carga quando `false`.
- `src/FlightCareer.UI/Services/PayloadStationReader.cs`: leitor `sealed`, `IDisposable`, usando definições próprias `5000` (`PAYLOAD STATION COUNT`, `CG PERCENT`, `CG FWD LIMIT`, `CG AFT LIMIT`) e `5001` (`PAYLOAD STATION NAME:1..15` em `byte[15*256]` decodificado como UTF-8 até o primeiro `0`), ambas em `SIMCONNECT_PERIOD.SECOND` com `SIMCONNECT_DATA_REQUEST_FLAG.CHANGED`, ignorando pacotes de outros IDs, limpando estado ao desconectar e sem `catch {}` mudo.
  - Ordem de criação verificada no código: `LoginViewModel` resolve `MainViewModel` (que instancia `BriefingViewModel` → `PayloadStationReader`) **antes** de `MainWindow_Loaded` chamar `simConnect.Connect()`. Além disso, o construtor de `PayloadStationReader` verifica `_simConnectService.Raw != null`, funcionando também caso a conexão já esteja aberta.
- `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`: adicionado `PayloadRowModel`, `PayloadRows`, `HasPayloadRows`, `CgHintText`, `CgHintColor`, `HasCgHint`, `ClearPayloadDistribution`, `UpdatePayloadDistribution` e `ApplyPayloadRowValues`. Reage a `PayloadStationReader.Updated`, `SimConnectService.OnWeightStateReceived` e `OnDataReceived` na thread da UI; atualiza linhas no lugar e só recria quando mudam as estações; chama `BuildWeightHint(gateInput, includeNoCargoTip: PayloadRows.Count == 0)`.
- `src/FlightCareer.UI/Views/BriefingView.xaml`: adicionada tabela `ESPAÇO | SUGERIDO | NO SIMULADOR`, rodapé informativo e linha de CG dentro do quadro "COMO DISTRIBUIR O PESO", dentro do `ScrollViewer` existente, usando somente `FontCaption`/`FontBody` e cores `#34D399` (match) / `#CBD5E1` (diferente, nunca vermelho) / `#FBBF24` (CG fora do limite) / `#8B9BAE` (CG normal).
- `src/FlightCareer.Tests/FlightCareer.Tests.csproj`: link de `..\..\docs\plans\sensor-research\payload-stations-msfs2024.json` para `Data\payload-stations-msfs2024.json` (`PreserveNewest`).
- `src/FlightCareer.Tests/Fuel/PayloadPlannerTests.cs`: testes de `Classify`, `DisplayName`, King Air, C172 Passengers, C152, C208B Cargo, Goose, AT802 e invariantes exatas nos 76 modelos × pax `{0,1,3}` × carga `{0,37.5,400}` × maxPax `{1,3,10}`.
- `src/FlightCareer.Tests/Missions/PreFlightGateTests.cs`: adicionado `BuildWeightHint_SemDicaDeCarga_OmiteUltimaLinha`.
- `docs/sistemas/simconnect.md`: documentada a nova leitura `PayloadStationReader` (definições 5000 e 5001).
- `docs/CHANGELOG.md`: entrada `## 2026-12-20 - Peso sugerido por espaço do avião no briefing (PESO-DICA-2) (Gemini)` adicionada ao fim.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 % — 0 erros (91 avisos pré-existentes, nenhum nos arquivos alterados) e 2308/2308 testes aprovados.
- [x] `missions_golden.json` igual; `git diff --stat` sem arquivos fora do escopo; nenhum `SetDataOnSimObject` novo — conferido via `git status --short`, `git diff --stat` e busca por `SetDataOnSimObject` no diff e nos arquivos novos.
- [x] Relatório registra explicitamente "tela e leitura não testadas no MSFS" — seção "Não testado" abaixo.
- [x] CHANGELOG atualizado no título exato pedido — conferido.
- [x] Um único commit: `feat(briefing): peso sugerido por espaço do avião (PESO-DICA-2)` na branch `feat/peso-por-espaco`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 91 avisos (0 nos arquivos novos/alterados).
- `dotnet test src/FlightCareer.Tests --no-restore`: 2308 aprovados, 0 falhas, 0 ignorados (37 novos casos: 20 em `Classify_NomesConhecidos`, 9 em `DisplayName_FormataChavesENomesNormais`, 7 `[Fact]` em `PayloadPlannerTests` incluindo os 76 aviões do JSON, e `BuildWeightHint_SemDicaDeCarga_OmiteUltimaLinha` em `PreFlightGateTests`).

## Não testado
- Tela e leitura não testadas no MSFS (validação visual da tabela no briefing, acentuação UTF-8 real de `PAYLOAD STATION NAME:n`, comportamento de `PAYLOAD STATION COUNT` e `CG PERCENT`/`CG FWD LIMIT`/`CG AFT LIMIT` ao vivo no simulador ficam para o revisor).

## Dúvidas e decisões para o revisor
- Nenhuma.
