# CES-2 — Cancelar contrato com escalas devolve à origem com pernas zeradas

**Branch:** feat/ces-2-cancelar-contrato · **Commit:** `feat(missoes): cancelar contrato com escalas devolve à origem com pernas zeradas (CES-2)` · **Data:** 2026-12-02

## Plano (antes de codar)
- 1. Estender `MissionProgress` e `MissionProgressCodec.Merge` (`Domain/Missions/MissionProgress.cs`) com os campos opcionais `OriginalOriginIcao` e `OriginalDistanceNm` no fim do record, preservando o primeiro snapshot e a compatibilidade com JSON legado.
- 2. Criar `MultiLegContract` (`Domain/Missions/MultiLegContract.cs`) com lógica pura para identificar geradores multi-perna (`multi_stop`, `vfr_triangle`, `round_trip`), resolver origem original, somar distância pelas escalas restantes, aplicar cancelamento/devolução ao quadro com validade mínima e detectar quebra de `RequireNoRefuel`.
- 3. Atualizar `FlightService.cs` (`ProcessFlightFinishAsync` e `ProcessTotalLossAsync`) para gravar o snapshot na primeira perna, calcular a distância restante seguindo as escalas faltantes e devolver contratos multi-perna à origem original (com distância original e validade restaurada) no retorno ao mercado e na perda total.
- 4. Atualizar `MainViewModel.cs` (`StageMissionStateAsync` e `RemoveMission`, substituindo `catch { }` por `AppErrorLog.Write`) e `HangarViewModel.cs` (`Refuel`, pedindo confirmação `ThemedDialog.Confirm` quando `RefuelBreaksContract` for verdadeiro).
- 5. Adicionar testes em `MissionProgressCodecTests`, `MultiLegContractTests` e `UndeliveredMissionTests`, atualizar `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`, validar build/testes e commitar na branch.

## O que foi feito
- `src/FlightCareer.Domain/Missions/MissionProgress.cs`: adicionados `OriginalOriginIcao = null` e `OriginalDistanceNm = null` ao final do record `MissionProgress` e parâmetros opcionais equivalentes no final de `MissionProgressCodec.Merge` (tratando string vazia/espaços como nula e mantendo sempre o primeiro snapshot gravado).
- `src/FlightCareer.Domain/Missions/MultiLegContract.cs`: criada classe estática pura com `IsMultiLeg`, `ResolveOriginalOrigin`, `RouteDistanceNm`, `RemainingStops`, `ParseContract`, `ApplyCancellation` e `RefuelBreaksContract`.
- `src/FlightCareer.Application/Services/FlightService.cs`: em `ProcessFlightFinishAsync`, lê `OriginICAO` e `DistanceNM` antes da sobrescrita; no pouso parcial multi-perna grava o snapshot na primeira perna e calcula `DistanceNM` restante pelas escalas que faltam (`RemainingStops` + `RouteDistanceNm`); no `returnToMarket` multi-perna e em `ProcessTotalLossAsync`, devolve à origem original via `MultiLegContract.ApplyCancellation` (com distância original e validade mínima de `MaxExpHours`).
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: alterados apenas `StageMissionStateAsync` (copiando `ProgressData` e `ExpirationTime`) e `RemoveMission` (contratos multi-perna exibem confirmação específica quando há pernas voadas, aplicam `ApplyCancellation`, preservam `ExperienceGain`, só entram em `AvailableMissions`/`_allMissionDisplayItems` se `OriginICAO == CurrentAirportICAO` e exibem mensagem informando o retorno à origem; demais contratos agora zeram `PilotId` e `ProgressData`; `catch { }` substituído por `AppErrorLog.Write`).
- `src/FlightCareer.UI/ViewModels/HangarViewModel.cs`: alterado apenas `Refuel` para consultar via `_contextFactory` (`AsNoTracking`) as missões aceitas com progresso do piloto e exibir `ThemedDialog.Confirm` antes de abastecer quando `MultiLegContract.RefuelBreaksContract` retorna `true`.
- `src/FlightCareer.Tests/Missions/MissionProgressCodecTests.cs`, `src/FlightCareer.Tests/Missions/MultiLegContractTests.cs`, `src/FlightCareer.Tests/Missions/UndeliveredMissionTests.cs`: adicionados `Merge_GuardaPrimeiraOrigem`, a suíte `MultiLegContractTests` (16 execuções de teste/teoria) e os 3 testes SQLite (`Escala_PrimeiraPerna_GuardaOrigemEDistanciaRestantePelasEscalas`, `Escala_SegundaPerna_MantemOrigemOriginal`, `MultiStop_PousoNoDestinoSemEscalas_VoltaAoMercadoNaOrigemOriginal`).
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: atualizada a seção "Progresso entre voos em escalas e pontos de reporte" e registrada a entrada CES-2 no fim do CHANGELOG.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100% — verificado após a última alteração de código (`0` erros, `1683/1683` aprovados em 51 s).
- [x] `missions_golden.json` igual — confirmado via `git diff --stat`.
- [x] Sem coluna nova no banco; JSON de `ProgressData` antigo continua lido — verificado por `MissionProgressCodecTests.RoundTrip` e `MissionProgressCodecTests.Merge_GuardaPrimeiraOrigem`.
- [x] Relatório declara o que não foi testado no MSFS nem na interface e o roteiro manual — declarado em "Não testado".
- [x] `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados conforme a spec.
- [x] Um único commit na branch `feat/ces-2-cancelar-contrato` com a mensagem `feat(missoes): cancelar contrato com escalas devolve à origem com pernas zeradas (CES-2)`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos nos arquivos alterados/criados (apenas avisos pré-existentes de `[Obsolete]` e nulabilidade em outros arquivos).
- `dotnet test src/FlightCareer.Tests --no-build`: 1683 aprovados, 0 falhas, 0 ignorados (51 s). Novos: `MissionProgressCodecTests.Merge_GuardaPrimeiraOrigem`, `MultiLegContractTests.*` (16 execuções) e `UndeliveredMissionTests.Escala_PrimeiraPerna_GuardaOrigemEDistanciaRestantePelasEscalas`, `Escala_SegundaPerna_MantemOrigemOriginal`, `MultiStop_PousoNoDestinoSemEscalas_VoltaAoMercadoNaOrigemOriginal`.

## Não testado
- UI (`MainViewModel.RemoveMission`, `MainViewModel.StageMissionStateAsync`, `HangarViewModel.Refuel`) sem teste automatizado (`FlightCareer.Tests` não referencia `FlightCareer.UI`).
- Não testado no MSFS nem na interface do app. Roteiro manual sugerido:
  1. Aceitar um Triângulo VFR `SBSJ -> SBJD -> SBST -> SBSJ`;
  2. Voar a perna 1 até `SBJD` e encerrar o voo;
  3. Em `SBJD`, remover a missão do manifesto no briefing → confirmar o aviso de perda das escalas;
  4. Conferir que o contrato some do quadro de `SBJD` (enquanto o avião permanece em `SBJD` e o XP já ganho fica);
  5. Fazer voo ferry até `SBSJ` → conferir que o contrato reaparece no quadro de `SBSJ`, com as pernas zeradas e a distância original.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida.
