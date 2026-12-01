# BRIEF-EFB-1 — Briefing no estilo EFB (parte 1: domínio, testes e BriefingViewModel)

**Branch:** feat/brief-efb-1 · **Commit:** (registrado neste commit na branch `feat/brief-efb-1`) · **Data:** 2026-11-29

## Plano (antes de codar)
- Criar no Domain: `PreFlightGate` (4 itens sem SimConnect, bloqueio em `Fail`/`Warning`, prioridade desconectado › modelo › aeródromo › combustível › payload), `BriefingEconomy` (bruto, taxas por pouso com multiplicador de dificuldade, líquido e XP normal/máximo), `FuelEndurance` (autonomia, alcance, nível do tanque, custo do combustível gasto na perna e alerta de reserva de 45 min) e `XpCalculator.EstimateBest` (sem alterar `Estimate`).
- Atualizar `MainViewModel.cs:294` (única linha) passando `_metarService` ao `BriefingViewModel`, criar `GateItemView` e `LegWeatherView`, e expor no `BriefingViewModel` os novos itens do gatekeeper, economia/XP do rodapé, seleção de perna (`SelectedLeg` / `SelectLegCommand`), meteorologia/pista por perna (`OriginWeather` / `DestWeather`) e W&B/combustível da perna selecionada, mantendo `ChecklistItems`, `CopyPreFlightWeightsCommand` e `CopyWandB*` até a parte 2.
- Criar os 18 testes unitários especificados na § 3.3 (`PreFlightGateTests`, `FuelEnduranceTests`, `BriefingEconomyTests`, `XpCalculatorTests`), validar `dotnet build` e `dotnet test`, atualizar `CHANGELOG.md` e `docs/sistemas/` (`missoes-quadro.md` e `xp-fases.md`) e commitar em `feat/brief-efb-1`.

## O que foi feito
- `src/FlightCareer.Domain/Missions/PreFlightGate.cs`: tipos `GateStatus`, `GateItem`, `GateResult`, `GateInput` e `PreFlightGate.Evaluate` com 4 itens (`aircraft`, `airport`, `payload`, `fuel`), detalhes formatados em `pt-BR` (payload discriminado em PAX, piloto e carga/bagagem; aeroporto somente ICAO) e bloqueio quando `CanStart` não tem os 4 `Ok`.
- `src/FlightCareer.Domain/Missions/BriefingEconomy.cs`: tipos `BriefingContractInput`, `BriefingLandingInput`, `BriefingEstimate` e `BriefingEconomy.Estimate`, somando recompensas/XP e calculando despesas por pouso com `GroundServiceCalculator.Calculate` (`parkedGameHours: 0`) × `costMultiplier`.
- `src/FlightCareer.Domain/Xp/XpCalculator.cs`: adicionado `EstimateBest` usando `r.Realism.Max`, `r.Quality.Max`, melhor bônus de pista e bônus de prazo via `XpDeadline.Compute` (ou `AcceptableTimeBonus` em voo local/circuito). `Estimate` permaneceu intacto.
- `src/FlightCareer.Domain/Missions/FuelEndurance.cs`: tipos `FuelEnduranceResult` e `FuelEndurance.Compute` com fallback para `MissionDispatchEstimator.DefaultFuelGph` / `DefaultCruiseKts` e reserva de `MissionDispatchEstimator.ReserveHours` (0,75 h).
- `src/FlightCareer.UI/ViewModels/GateItemView.cs` e `src/FlightCareer.UI/ViewModels/LegWeatherView.cs`: modelos de exibição para os itens do gatekeeper e meteorologia/pista da perna.
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: alterada apenas a linha 294 para passar `_metarService` ao construtor de `BriefingViewModel`.
- `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`:
  - Construtor recebeu `MetarService metarService`.
  - `ValidatePreFlightConditions` passou a preencher `GateItems`, `GateCounterText`, `CanStartFlight` e `GatekeeperBlockedReason` via `PreFlightGate.Evaluate` (mantendo `ChecklistItems`, `CopyWandB*`, `IsWandBAlreadySynced` e textos de monitoramento).
  - `RebuildItineraryAndValidateAsync` carrega contexto de piloto/aeronave ativa via `AsNoTracking`, calcula `FooterGrossText`, `FooterExpensesText`, `FooterNetText`, `FooterXpText` e `FooterXpBestText`, preserva/seleciona `SelectedLeg`, atualiza `Wb*` e `Fuel*` e busca meteorologia/pista da origem e destino.
  - `LoadLegWeatherAsync` cancela consultas anteriores via `CancellationTokenSource`, consulta `Runways` (`AirportIdent`) para formatar a pista mais longa e `MetarService.GetMetarAsync`, registrando erros via `Debug.WriteLine`.
- `src/FlightCareer.Tests/Missions/PreFlightGateTests.cs`, `FuelEnduranceTests.cs`, `BriefingEconomyTests.cs` e `src/FlightCareer.Tests/Xp/XpCalculatorTests.cs`: adicionados os 18 testes unitários pedidos na § 3.3.
- `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/sistemas/xp-fases.md`: atualizados com o estado da parte 1.

## Critérios de aceite
- [x] Critério 1: `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100 % (1.553/1.553 aprovados, incluindo os 18 novos testes da § 3.3).
- [x] Critério 2: `missions_golden.json` inalterado (conferido com `git status -s` e `git diff --stat`).
- [x] Critério 4: seção "Não testado" declara explicitamente o que depende do MSFS e do METAR ao vivo (além da tela reservada à `BRIEF-EFB-2`).
- [x] Critério 5: `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/sistemas/xp-fases.md` atualizados.
- [x] Critério 6: commit único `feat(briefing): ... (BRIEF-EFB-1)` na branch `feat/brief-efb-1` com `git add` apenas dos arquivos da tarefa, sem push.

## Checklist de revisão (`docs/agents/ORQUESTRACAO.md`)
- [x] 1. Escopo: somente o que a § 3 (`BRIEF-EFB-1`) pede; `BriefingView.xaml`, `FlightMapControl`, `Themes/` e demais arquivos fora do escopo não foram alterados; `MainViewModel.cs` teve apenas a linha 294 alterada.
- [x] 2. Critérios de aceite: itens 1, 2, 4, 5 e 6 verificados por compilação, execução dos testes, `git status`/`git diff` e leitura dos arquivos.
- [x] 3. Regras de `AGENTS.md` › 5 e 6: `SimTelemetry`/`AddToDef`, `SimConnectService`, banco/migrations e `IRandomSource` não aplicáveis/intocados; leitura de pistas e piloto no `BriefingViewModel` feita com `AsNoTracking()` no `_context` existente sem gravações; nenhum `catch {}` vazio novo (cancelamento de `OperationCanceledException` tratado separadamente e erros registrados com `Debug.WriteLine`).
- [x] 4. Testes novos testam comportamento com valores esperados e casos de borda (desconectado, divergências de payload/combustível, prioridade de bloqueio, sem consumo/reserva insuficiente, sem pousos e voo local sem prazo).
- [x] 5. Build 0 erros; testes 100 % (1.553/1.553).
- [x] 6. `CHANGELOG.md` e `docs/sistemas/` (`missoes-quadro.md` e `xp-fases.md`) atualizados; "não testado no MSFS" declarado abaixo.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos nos arquivos novos/modificados (apenas avisos pré-existentes na solução).
- `dotnet test src/FlightCareer.Tests --no-build`: 1.553 aprovados, 0 falhas, 0 ignorados (18 novos: 8 em `PreFlightGateTests`, 4 em `FuelEnduranceTests`, 3 em `BriefingEconomyTests`, 3 em `XpCalculatorTests`).

## Não testado
- Não testado no MSFS: validação ao vivo dos 4 itens do `PreFlightGate` com telemetria real do SimConnect (aeronave, aeródromo por ICAO até 5 NM, payload e combustível) nem em modo monitoramento ativo.
- Não testado ao vivo: chamada real do `MetarService.GetMetarAsync` à API da NOAA e exibição da meteorologia/pista na tela (a nova UI e o destaque da perna no mapa ficam para a `BRIEF-EFB-2`).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. Nota de implementação: para o item `payload` no `GateInput`, manteve-se o total do manifesto (`TotalManifestWeight`, `TotalPaxCount * 170`, piloto `170` e `TotalCargoWeight`) em consonância com a tolerância já usada em `ValidatePreFlightConditions()` ("sem mudar as contas", § 3.2.2), enquanto `Wb*` usa `SelectedLeg.LegPayloadLbs` e `SelectedLeg.TakeoffWeightLbs`. Nota: na entrada de `FuelEnduranceTests` (`112 gal`, `55 GPH`, `175 kt`), o resultado exato de `112 / 55` é `2,036... h` e `(112 / 55) * 175 = 356,36... NM`.

## Rodada 1
- **O que mudou (`src/FlightCareer.UI/ViewModels/BriefingViewModel.cs`):**
  - Adicionado o campo `_longestRunways` (`Dictionary<string, Runway>` com `StringComparer.OrdinalIgnoreCase`) para guardar em memória a pista mais longa de cada aeródromo da rota.
  - Em `RebuildItineraryAndValidateAsync`: limpa `_longestRunways` quando não há missões aceitas e, após montar `RouteLegs` (e atualizar coordenadas de destino), consulta `_context.Runways.AsNoTracking()` de forma sequencial para todos os ICAOs de origem e destino de `RouteLegs`, armazenando em `_longestRunways` apenas a pista de maior `LengthFt` por `AirportIdent`.
  - Em `LoadLegWeatherAsync`: removida a consulta a `_context.Runways`; o método agora lê apenas de `_longestRunways`, mantendo `_metarService.GetMetarAsync` como única operação assíncrona.
- **Como foi conferido:**
  - Inspeção do `git diff` confirmando alteração restrita ao campo `_longestRunways`, `RebuildItineraryAndValidateAsync` e `LoadLegWeatherAsync` (sem nenhuma referência a `_context` em `LoadLegWeatherAsync`, preservando `BuildWeatherView` sem alterações).
  - Não testado em tempo de execução na tela nem no MSFS (o `BriefingViewModel` não possui testes unitários de VM).
- **Build e testes:**
  - `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros (apenas os 10 avisos pré-existentes em `MainViewModel.cs` e `FlightMonitor.cs`, 0 avisos em `BriefingViewModel.cs`).
  - `dotnet test src/FlightCareer.Tests --no-build`: 1.553 aprovados, 0 falhas, 0 ignorados.
