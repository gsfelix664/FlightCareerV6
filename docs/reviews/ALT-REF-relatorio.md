# ALT-REF — Altitude de ponto de reporte e área de instrução pelo aeródromo mais próximo

**Branch:** fix/altitude-referencia · **Commit:** (commit único da tarefa) · **Data:** 2026-12-01

## Plano (antes de codar)
- Adicionar `double? RefElevationFt = null` como 6º campo opcional em `OverflyWaypointItem`, `Parse`, `Format` e `FormatCoordinatePoint` de `OverflyWaypointCodec.cs` (sem alterar a saída quando nulo) e helper `FormatAltitudeBand()`.
- Implementar `MissionGenerator.ResolveReferenceElevationFt` (aeródromo válido com `ElevationFt != 0` mais próximo entre candidatos + origem, arredondado para cima a 100 ft) e aplicá-lo em instrução local, cheque prático (áreas reais e sintéticas) e nos 3 pontos de reporte VFR, passando todos os aeroportos de `candidates` via `MissionBoardCore`.
- Converter `alt_band`, `LocalLegSummary` e `MissionCompletion` para `ft MSL` quando houver `RefElevationFt`, remover "(medida acima da elevação de {origin})" de `cheque` em `mission_texts.json`, e usar `item.RefElevationFt ?? originElev` no `FlightMonitor.cs`.
- Cobrir com testes unitários, atualizar `LocalInstruction_Tgl_EntreUmEDois` e `missions_golden.json`, verificar build/testes e atualizar docs.

## O que foi feito
- `src/FlightCareer.Domain/Missions/OverflyWaypointCodec.cs`: adicionado `double? RefElevationFt = null` e `FormatAltitudeBand()` em `OverflyWaypointItem`; suporte ao 6º campo em `Parse`, `Format` e `FormatCoordinatePoint`, gravando `raio,max,min,ref` quando `RefElevationFt` está definido e mantendo formato idêntico quando nulo.
- `src/FlightCareer.Domain/Missions/LocalLegSummary.cs` e `src/FlightCareer.Domain/Missions/MissionCompletion.cs`: textos passam a exibir a faixa absoluta `X a Y ft MSL` (pt-BR) quando `RefElevationFt` está presente, preservando o texto anterior sem o campo.
- `src/FlightCareer.Infrastructure/Data/mission_texts.json`: removido `(medida acima da elevação de {origin})` da descrição da chave `cheque`.
- `src/FlightCareer.Application/Services/MissionGenerator.cs`: criado `ResolveReferenceElevationFt`; `TryResolveRealAreaBand` passa a receber `refElevFt`; `FormatAltitudeBand` formata `ref+min a ref+max ft MSL` (pt-BR); `CreateLocalInstructionMissionSync` e `CreateCheckrideMissionSync` receberam `IReadOnlyList<Airport>? referenceAirports = null` no fim e aplicam a referência nas áreas reais e sintéticas sem alterar chamadas a `random`; os 3 pontos de reporte VFR (`vfr_triangle` ida e volta, `vfr_triangle` triângulo e `vfr_one_way`) passam a gravar `refElevationFt` considerando `candidates` + origem.
- `src/FlightCareer.Application/Services/MissionBoardCore.cs`: nos ramos `local_instruction` e `checkride`, manteve `nearbyAirports` (tier 1-2) e passou todos os aeroportos de `candidates` em `referenceAirports`.
- `src/FlightCareer.UI/Services/FlightMonitor.cs`: alterada apenas a linha 855 para `item.RefElevationFt ?? originElev` na criação de `OverflyPoint`.
- Testes: 9 novos testes em `OverflyWaypointCodecTests.cs`, `TrainingAreasTests.cs`, `VfrOneWayTests.cs`, `LocalLegSummaryTests.cs` e `MissionCompletionLocalTests.cs`; `LocalInstruction_Tgl_EntreUmEDois` atualizado em `MissionGeneratorLocalTests.cs`.
- `src/FlightCareer.Tests/Missions/Golden/missions_golden.json`: atualizado. Mudaram exatamente 37 registros (74 linhas `+`/`-` no diff), sendo 18 `Ponto de Reporte VFR` e 19 `Área de instrução ...` (exclusivamente no campo `OverflyWaypoints`, acrescentando `,0,<ref>` nos pontos VFR e `,<ref>` nas áreas). Nenhum destino, recompensa, distância, pax, carga, título ou sorteio mudou.
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: estado do sistema e entrada de changelog atualizados.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100% (1.652/1.652) — verificado após última edição de código e regeneração do snapshot.
- [x] `missions_golden.json` mudou somente em `OverflyWaypoints` (6º campo de referência) dos 37 registros de instrução, cheque e VFR; destinos, recompensas e sorteios idênticos — verificado via `git diff -U0`.
- [x] Relatório declara explicitamente o que não foi testado no MSFS.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados.
- [x] Commit único na branch `fix/altitude-referencia` com a mensagem exigida, sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos (apenas avisos pré-existentes em `BoardReporter.cs`, `MainViewModel.cs` e `FlightMonitor.cs` linha 2057).
- `dotnet test src/FlightCareer.Tests --no-build`: 1.652 aprovados, 0 falhas, 0 pulados (inclui 9 novos testes: `Codec_RefElevation_ComMinZero_IdaEVolta`, `Codec_RefElevation_ComMinPositivo_IdaEVolta`, `Codec_SemRefElevation_SaidaNaoMuda`, `ResolveReferenceElevationFt_EscolheMaisProximoIgnoraZeroEArredondaParaCima`, `LocalInstruction_WithRealAreaNearHighAirport_UsesNearestRef3000AndMslText`, `Checkride_TextoPadrao_UsaMslSemAcimaDaElevacao`, `CreateVfrOneWay_PontoDeReporteUsaElevacaoDoAeroportoMaisProximo`, `ComAreaERefElevation_ExibeFaixaEmMsl`, `MissionCompletion_ComRefElevation_MensagemEmMsl`).

## Não testado
- Não testado no MSFS 2020/2024 (monitoramento de sobrevoo com `FlightMonitor` / `OverflyTracker` usando `RefElevationFt` em voo real nem compatibilidade ao vivo com missões antigas salvas no banco).
- Não conferido visualmente na interface do app (cartões do quadro e roteiro do briefing).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida pendente.
