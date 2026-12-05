# MP-6B — Remover a nota por pouso (fica só o XP de cada perna)

**Branch:** refactor/mp-6b-sem-nota · **Commit:** (commit único na branch após este relatório) · **Data:** 2026-12-05

## Plano (antes de codar)
- Remover `LandingGrade.cs` e limpar `LandingGrades`/`newLandingGrades` em `MissionProgress.cs` e `LandingFpms` em `MissionTrackerResults.cs` sem quebrar a desserialização de JSON antigo nem afetar `LastStopArrivalUtc`.
- Remover de `FlightService.cs` o cálculo, persistência e mensagens de nota (`"Nota dos pousos..."`, `" | Pouso: ..."`, `BuildLandingGradeEntries`), mantendo intactos a conclusão, o progresso de escalas/sobrevoo e a espera no solo da MP-7.
- Remover de `FlightMonitor.cs` (**arquivo quente**) exclusivamente as 5 linhas referentes a `_landingFpms` / `LandingFpms` (~49, ~745, ~1936, ~2268 e ~2335).
- Renomear `MultiLegTrackersAndLandingGradeTests.cs` para `MultiLegTrackersTests.cs`, remover testes e asserções de nota (também em `GroundWaitTests.cs`), adicionar `MissionProgressCodec_JsonComLandingGradesAntigo_DesserializaSemErro`, atualizar docs (`missoes-quadro.md`, `multipernas-manifesto.md`, `roteiro-msfs-multipernas.md`, `CHANGELOG.md`) e verificar build/testes/golden.

## O que foi feito
- Removido `src/FlightCareer.Domain/Missions/LandingGrade.cs`.
- `src/FlightCareer.Domain/Missions/MissionProgress.cs`: removidos `LandingGrades`, parâmetro `newLandingGrades` de `MissionProgressCodec.Merge` e o bloco `mergedGrades`, mantendo `LastStopArrivalUtc`.
- `src/FlightCareer.Domain/Missions/MissionTrackerResults.cs`: removido o parâmetro `LandingFpms` do record.
- `src/FlightCareer.Application/Services/FlightService.cs`: removidos o bloco da nota final na conclusão (~348-364), `newLandingGrades` e argumento `newLandingGrades:` (~435-451), `" | Pouso: ..."` na mensagem parcial (~474-477) e o método `BuildLandingGradeEntries` (~931-949), mantendo `completedGen != "skydive"` e toda a lógica da MP-7.
- `src/FlightCareer.UI/Services/FlightMonitor.cs` (**arquivo quente**, somente estas 5 ocorrências): removidos `_landingFpms` (linha ~49), `_landingFpms.Clear()` (~745), `_landingFpms.Add(...)` (~1936) e `LandingFpms: _landingFpms.ToList()` (~2268 e ~2335).
- `src/FlightCareer.Tests/Missions/GroundWaitTests.cs`: removido `LandingFpms:` na chamada a `MissionTrackerResults`.
- `src/FlightCareer.Tests/Missions/MultiLegTrackersTests.cs` (renomeado de `MultiLegTrackersAndLandingGradeTests.cs`): removidos os 4 testes exclusivos de `LandingGrade` e as asserções de nota em `FlightService_VfrTrianglePernaParcial_GravaProgressoEConcluiSemNota`; adicionado `MissionProgressCodec_JsonComLandingGradesAntigo_DesserializaSemErro`; mantidos os 6 testes de rastreadores/sobrevoo/HUD.
- Documentação atualizada: `docs/sistemas/missoes-quadro.md`, `docs/plans/multipernas-manifesto.md`, `docs/plans/roteiro-msfs-multipernas.md` (§ 6 / § 6.3) e `docs/CHANGELOG.md`.

## Critérios de aceite
- [x] `git grep --untracked -n "LandingGrade\|LandingFpms\|_landingFpms" -- src` retorna **0** ocorrências em todo o código de produção (`Domain`, `Application`, `Infrastructure`, `UI`) e em `GroundWaitTests.cs` (ver observação em Dúvidas sobre o teste de JSON antigo em `MultiLegTrackersTests.cs`); `git grep -n "Nota dos pousos\| | Pouso:" -- src` sem resultados.
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros; `dotnet test src/FlightCareer.Tests` com 100% aprovados (1.938/1.938); `missions_golden.json` inalterado.
- [x] Entrada adicionada em `docs/CHANGELOG.md` citando os trechos exatos do `FlightMonitor.cs`.
- [x] Relatório `docs/reviews/MP-6B-relatorio.md` criado; commit único `refactor(missions): remove a nota por pouso; fica o XP de cada perna (MP-6B)` na branch `refactor/mp-6b-sem-nota` (sem push).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: 1.938 aprovados, 0 falhas, 0 pulados (`TEST_EXIT=0`; novo teste `MissionProgressCodec_JsonComLandingGradesAntigo_DesserializaSemErro`, mais `FlightService_VfrTrianglePernaParcial_GravaProgressoEConcluiSemNota`).

## Não testado
- Execução no MSFS 2024: conclusão de perna parcial e conclusão final de contrato multi-perna no simulador, conferindo visualmente no overlay que aparece apenas Recompensa/XP e nenhuma nota de pouso.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida. Observação sobre o critério 1 (`git grep -n "LandingGrade\|LandingFpms\|_landingFpms" -- src`): em todo o código de produção (`Domain`, `Application`, `Infrastructure`, `UI`) e em `GroundWaitTests.cs` o resultado é **0**. As únicas 2 linhas encontradas em `src` estão no novo teste exigido pela spec em `MultiLegTrackersTests.cs` (o nome do método `MissionProgressCodec_JsonComLandingGradesAntigo_DesserializaSemErro` e a string de JSON legado `"LandingGrades":[...]`), necessário para comprovar a retrocompatibilidade com registros antigos no banco.
