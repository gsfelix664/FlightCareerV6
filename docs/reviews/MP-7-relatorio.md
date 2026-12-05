# MP-7 — Espera no solo do bate-volta pelo relógio de carreira

**Branch:** feat/mp-7-espera-solo · **Commit:** (commit único na branch após este relatório) · **Data:** 2026-12-05

## Plano (antes de codar)
- Adicionar `MinGroundMinutes` (padrão 0) em `MultiStopContractData` (com `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]` para não alterar contratos com valor 0 no golden) e `MissionDefinition`, definir `"minGroundMinutes": 90` apenas em `saude_familia` no `mission_catalog.json` e copiar o campo em `MissionGenerator.CreateRoundTripMissionSync` sem consumir `Random`.
- Estender `MissionProgress` e `MissionProgressCodec.Merge` com o campo opcional `DateTime? LastStopArrivalUtc = null` no fim e criar `Domain/Missions/GroundWait.cs` com as regras puras (`RemainingMinutes`, `MaxRemainingMinutes`, `LongestWait`, `FormatBriefingLabel`).
- Atualizar `FlightService.ProcessFlightFinishAsync` para gravar `LastStopArrivalUtc` igual ao `pilot.CareerClockUtc` final ao cumprir escala sem invalidar o voo e anexar a mensagem de espera mínima quando `MinGroundMinutes > 0`.
- Atualizar `BriefingViewModel`, `BriefingView.xaml` (banner + botão `"Aguardar {n} min"` usando `IDbContextFactory<AppDbContext>`) e `MainViewModel.StartFlight` (confirmação Sim/Não com `AppMessageBox` para aguardar antes de iniciar o voo).
- Criar `GroundWaitTests.cs`, atualizar apenas o `ContractData` das 3 missões `saude_familia` em `missions_golden.json`, rodar build/testes completos e atualizar `CHANGELOG.md`, `missoes-quadro.md` e `multipernas-manifesto.md`.

## O que foi feito
- `src/FlightCareer.Domain/Missions/ContractData.cs`: adicionado `MinGroundMinutes` em `MultiStopContractData` com `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]`.
- `src/FlightCareer.Domain/Missions/MissionDefinition.cs`: adicionada propriedade `MinGroundMinutes` (padrão 0).
- `src/FlightCareer.Infrastructure/Data/mission_catalog.json`: adicionado `"minGroundMinutes": 90` somente na definição `saude_familia`.
- `src/FlightCareer.Application/Services/MissionGenerator.cs`: `CreateRoundTripMissionSync` copia `Math.Max(0, sub.MinGroundMinutes)` para `MultiStopContractData` sem consumir `Random`.
- `src/FlightCareer.Domain/Missions/MissionProgress.cs`: adicionado campo opcional `DateTime? LastStopArrivalUtc = null` no record `MissionProgress` e parâmetro opcional `lastStopArrivalUtc = null` em `MissionProgressCodec.Merge` (substitui o anterior quando informado; mantém quando `null`).
- `src/FlightCareer.Domain/Missions/GroundWait.cs`: criada classe estática pura com `RemainingMinutes`, `MaxRemainingMinutes`, `LongestWait` e `FormatBriefingLabel`.
- `src/FlightCareer.Application/Services/FlightService.cs`: `ProcessFlightFinishAsync` calcula `flightEndClockUtc = CareerClock.AdvanceFlight(pilot.CareerClockUtc, hours)` antes do laço, grava `LastStopArrivalUtc = flightEndClockUtc` quando `isMultiStop && completedStops > (previous?.CompletedStops ?? 0)` em voo não invalidado, acrescenta `\nEspera mínima no solo: {n} min (botão Aguardar no briefing).` à mensagem de perna parcial quando `MinGroundMinutes > 0`, e atribui `pilot.CareerClockUtc = flightEndClockUtc`.
- `src/FlightCareer.UI/ViewModels/BriefingViewModel.cs` e `src/FlightCareer.UI/Views/BriefingView.xaml`: injetado `IDbContextFactory<AppDbContext>`, adicionadas propriedades `GroundWaitText`, `GroundWaitMinutes`, `HasGroundWait`, `GroundWaitButtonText`, `UpdateGroundWait`, `AdvanceCareerClockAsync` (contexto curto + sincronização do cache local do `_context`) e comando `WaitOnGroundCommand`, além do cartão de aviso/botão no `BriefingView.xaml` usando `FontBody`.
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: atualizado construtor de `BriefingViewModel` com `_contextFactory` e adicionada checagem `GroundWait.MaxRemainingMinutes(flightMissions, pilot.CareerClockUtc)` em `StartFlight()` com `AppMessageBox` Sim/Não (`"A equipe ainda precisa de {n} min no solo em {ICAO}. Aguardar agora e iniciar o voo?"`), avançando o relógio via `_briefingViewModel.AdvanceCareerClockAsync` ao confirmar Sim.
- `src/FlightCareer.Tests/Missions/GroundWaitTests.cs`: criados 11 testes cobrindo toda a regra pura, codec, JSON legado, gerador de `saude_familia` e integração SQLite com `FlightService`.
- `src/FlightCareer.Tests/Missions/Golden/missions_golden.json`: atualizado somente o campo `ContractData` das 3 missões `saude_familia` para incluir `,\u0022MinGroundMinutes\u0022:90`.
- Documentação atualizada: `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/plans/multipernas-manifesto.md` (§ 4 e § 5.3).

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros e `dotnet test src/FlightCareer.Tests` 100% (1.914/1.914 aprovados, 0 falhas).
- [x] `missions_golden.json` alterado somente no `ContractData` das **3** missões `saude_familia` (linhas 2618, 2870 e 3878), sem nenhuma outra diferença (título, destino, pagamento e sequência idênticos, validado por `MissionCatalogEquivalenceTests` e `git diff`):
  - **Antes (Seed 778233, SBSJ → SNAA):** `"ContractData": "{\u0022Stops\u0022:[{\u0022Icao\u0022:\u0022SNAA\u0022,\u0022Lat\u0022:-21.8,\u0022Lon\u0022:-48.2,\u0022ElevationFt\u0022:1800}],\u0022RequireNoRefuel\u0022:false,\u0022StopMode\u0022:\u0022full_stop\u0022}"`
  - **Depois:** `"ContractData": "{\u0022Stops\u0022:[{\u0022Icao\u0022:\u0022SNAA\u0022,\u0022Lat\u0022:-21.8,\u0022Lon\u0022:-48.2,\u0022ElevationFt\u0022:1800}],\u0022RequireNoRefuel\u0022:false,\u0022StopMode\u0022:\u0022full_stop\u0022,\u0022MinGroundMinutes\u0022:90}"`
- [x] Seção "Não testado" lista o que depende de tela/MSFS.
- [x] `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/plans/multipernas-manifesto.md` (MP-7 feita e § 5.3 decidido) atualizados.
- [x] Commit único `feat(missions): espera mínima no solo do bate-volta pelo relógio de carreira (MP-7)` na branch `feat/mp-7-espera-solo` (sem push).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos nos arquivos alterados/novos.
- `dotnet test src/FlightCareer.Tests --no-build`: 1.914 aprovados, 0 falhas, 0 pulados (11 novos em `GroundWaitTests`: `GroundWait_SemMinimo_Zero`, `GroundWait_AntesDaPrimeiraEscala_Zero`, `GroundWait_ChegouHa30MinDe90_Faltam60`, `GroundWait_JaPassou_Zero`, `GroundWait_SemHoraDeChegada_Zero`, `GroundWait_MaxEntreContratos`, `MissionProgressCodec_Merge_GravaChegadaESubstitui`, `MissionProgressCodec_JsonAntigo_SemChegada`, `MultiStopContractData_JsonAntigo_MinGroundMinutesZero`, `RoundTripGenerator_SaudeFamilia_GravaMinGroundMinutes90`, `FlightService_RoundTripEscalaCumprida_GravaChegadaEMostraEspera`).

## Não testado
- Renderização visual do banner e botão `"Aguardar {n} min"` na tela `BriefingView.xaml` e execução do comando `WaitOnGroundCommand`.
- Exibição e fluxo do `AppMessageBox` Sim/Não em `MainViewModel.StartFlight()`.
- Voo completo de `saude_familia` no MSFS (pouso na escala intermediária, overlay de perna parcial com a orientação de espera e retorno à base).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida. Optei por `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]` em `MultiStopContractData.MinGroundMinutes` para preservar intacto o JSON de contratos sem espera (`pinga_pinga`, `navegacao_vfr`) em `missions_golden.json`, e centralizei o avanço persistido do relógio em `BriefingViewModel.AdvanceCareerClockAsync` para evitar duplicação entre `BriefingViewModel` e `MainViewModel`.
