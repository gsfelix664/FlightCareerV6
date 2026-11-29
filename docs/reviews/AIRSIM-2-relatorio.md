# AIRSIM-2 — Cliente SimConnect do importador de aeroportos

**Branch:** feat/airsim-2 · **Commit:** pendente · **Data:** 2026-11-29

## Plano (antes de codar)
- Estender `SimRunwayData` com `HasLights = false` e tornar `SimAirportRecordBuilder` aditivo para `IsLighted` (`HasLights` || ILS || herdado da pista existente).
- Criar `SimFacilityStructs.cs` (lista `SimFacilityDefinition.Fields` e structs `SimFacilityAirportData`, `SimFacilityRunwayData` com `float` para Length/Width, `SimFacilityApproachLightsData`), `SimFacilityAssembler.cs` (+ `SimAirportListAssembler`) e `ISimFacilityClient.cs` em `Domain/Airports/Sim/`.
- Criar `SimAirportImportSession.cs` em `Infrastructure/Services/` orquestrando lista, `SimAirportSyncStore` via `Task.Run`, chamadas ao client no contexto chamador, pausa, `MaxInFlight`, proteção `Stalled`, cancelamento parcial sem contar falhas e `resolveCountries`.
- Alterar minimamente `SimConnectService.cs` para expor `SimVersion` no `OnRecvOpen`; criar `SimConnectFacilityClient.cs` (IDs 3000..3002 e 4000+) e `SimAirportImporter.cs` (delay 10 s, pausa em voo, rodízio único, log em `logs/airport-sync.log`), ligando no `App.xaml.cs`, `MainViewModel.cs` e `MainWindow.xaml`.
- Cobrir structs, definição, assemblers, iluminação e sessão com testes xUnit em `FlightCareer.Tests` e atualizar documentação.

## O que foi feito
- [SimAirportTypes.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Domain/Airports/Sim/SimAirportTypes.cs): adicionado `bool HasLights = false` ao fim de `SimRunwayData`.
- [SimAirportRecordBuilder.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Domain/Airports/Sim/SimAirportRecordBuilder.cs): `IsLighted` passou a combinar `raw.HasLights || hasIls || inheritedLight`, sem apagar iluminação herdada.
- [SimFacilityStructs.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Domain/Airports/Sim/SimFacilityStructs.cs): definida a ordem exata de `SimFacilityDefinition.Fields` (31 entradas) e structs `Sequential`/`Ansi`/`Pack = 1` (`SimFacilityAirportData` 128 B, `SimFacilityRunwayData` 28 B, `SimFacilityApproachLightsData` 16 B).
- [SimFacilityAssembler.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Domain/Airports/Sim/SimFacilityAssembler.cs): implementados `SimFacilityAssembler` (acumulação aeroporto + pistas + luzes de aproximação na última pista, fallback para ident/região pedidos, `Trim()`) e `SimAirportListAssembler` (desduplicação por `entryNumber`, `outOf == 0` completo/vazio).
- [ISimFacilityClient.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Domain/Airports/Sim/ISimFacilityClient.cs): contrato assíncrono `RequestAirportListAsync` e `RequestDetailAsync`.
- [SimAirportImportSession.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Infrastructure/Services/SimAirportImportSession.cs): sessão incremental com `Task.Run` para banco, preservação de contexto para SimConnect, pausa em voo, concorrência `MaxInFlight`, proteção `Stalled` em lote >= 2 sem respostas, gravação dos recebidos no cancelamento e chamada a `resolveCountries` ao esvaziar a fila com inserções.
- [SimConnectService.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/Services/SimConnectService.cs): adicionada apenas `SimVersion` (2 linhas) preenchida em `OnRecvOpen` antes de `OnSimConnectReady`.
- [SimConnectFacilityClient.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/Services/SimConnectFacilityClient.cs): cliente SimConnect com definição 3000, rastreamento de `SendID` por campo, `RequestAllFacilities` (3001) com fallback após 15 s/exceção para `RequestFacilitiesList` (3002), timeout de 120 s de inatividade, pedidos de detalhe 4000+ com timeout de 30 s e `Dispose` limpo.
- [SimAirportImporter.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/Services/SimAirportImporter.cs): orquestrador na UI com delay de 10 s pós-`OnSimConnectReady`, cancelamento em `OnDisconnected`, pausa em voo, rodízio apenas na 1ª execução concluída, `DataSeeder.ResolveMissingCountriesAsync` em `Task.Run`, `StatusChanged` e log detalhado em `logs/airport-sync.log`.
- [App.xaml.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/App.xaml.cs), [MainViewModel.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/ViewModels/MainViewModel.cs), [MainWindow.xaml](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.UI/MainWindow.xaml): registro de singletons, inicialização após o banco, `AirportSyncText` e exibição discreta no cabeçalho.
- Testes criados/atualizados em [SimFacilityStructsTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Tests/Airports/Sim/SimFacilityStructsTests.cs), [SimFacilityAssemblerTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Tests/Airports/Sim/SimFacilityAssemblerTests.cs), [SimAirportRecordBuilderTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Tests/Airports/Sim/SimAirportRecordBuilderTests.cs) e [SimAirportImportSessionTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Tests/Airports/Sim/SimAirportImportSessionTests.cs).
- Documentação atualizada em [CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/CHANGELOG.md), [aeroportos-tiers.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/sistemas/aeroportos-tiers.md) e [importador-aeroportos-simconnect.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/plans/importador-aeroportos-simconnect.md).

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros e `dotnet test src/FlightCareer.Tests` 100 % — verificado após última alteração de código.
- [x] `missions_golden.json` igual — não foi modificado (`git diff --stat`).
- [x] Sem `catch {}` vazio e `SimConnectService.cs` com 2 linhas alteradas — conferido por busca e `git diff`.
- [x] Relatório declara explicitamente o que não foi testado no MSFS — seção abaixo.
- [x] `CHANGELOG.md`, `docs/sistemas/aeroportos-tiers.md` e plano atualizados (incluindo decisão do `IsLighted` aditivo).
- [x] Um único commit `feat(airports): cliente SimConnect do importador de aeroportos (AIRSIM-2)` na branch `feat/airsim-2` (sem push).

## Build e testes
- `dotnet build src/FlightCareer.slnx`: 0 erros, 0 avisos novos nos arquivos da tarefa (63 avisos pré-existentes na solução).
- `dotnet test src/FlightCareer.Tests`: 1415 aprovados, 0 falhas, 0 ignorados (40/40 em `Airports.Sim`; novos testes: `SimFacilityStructs_Tamanhos`, `SimFacilityDefinition_OpenCloseBalanceados`, `SimFacilityAssembler_MontaDetalheComPistasELuzes`, `SimFacilityAssembler_SemAeroporto_Null`, `SimFacilityAssembler_IdentVazioUsaPedido`, `SimAirportListAssembler_CompletaSoComTodosOsPacotes`, `SimAirportListAssembler_PacoteRepetidoNaoDuplica`, `SimAirportRecordBuilder_LuzOuIls_Ilumina`, `SimAirportRecordBuilder_SemLuzMantemHerdado`, `SimAirportImportSession_ImportaTudo`, `SimAirportImportSession_ListaNula_NaoGrava`, `SimAirportImportSession_LoteSemResposta_ParaSemGastarTentativas`, `SimAirportImportSession_FalhaParcial_RepeteEDescartaNa3a`, `SimAirportImportSession_Cancelado_GravaSoOsRecebidos`, `SimAirportImportSession_RespeitaMaxInFlight`, `SimAirportImportSession_SegundaExecucaoSemMudanca_NaoPedeDetalhes`).

## Não testado
- **Nada foi testado no MSFS (2020/2024) nem na tela do app:** conexão real ao simulador, recebimento de `OnRecvOpen` com versão, `RequestAllFacilities`/`RequestFacilitiesList`, marshaling real das structs `SimFacilityAirportData`/`SimFacilityRunwayData`/`SimFacilityApproachLightsData`, fluxo assíncrono no `WndProc` da UI, gravação de `logs/airport-sync.log` e exibição do `AirportSyncText` no `MainWindow.xaml`.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante.
- Decisão registrada no plano: `SimAirportRecordBuilder` aplica `IsLighted = raw.HasLights || hasIls || inheritedLight` (aditivo, preservando iluminação herdada quando as luzes de aproximação e ILS não estão presentes).
