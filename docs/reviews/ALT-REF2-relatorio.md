# ALT-REF2 — Altitude de panorâmico e trabalho aéreo pelo aeródromo mais próximo

**Branch:** fix/altitude-referencia · **Commit:** (commit único da tarefa) · **Data:** 2026-12-01

## Plano (antes de codar)
- Atualizar o comentário de `AerialWorkContractData.RefElevationFt` em `ContractData.cs`.
- Adicionar `ResolveMaxReferenceElevationFt` e `FormatAltitudeFt` em `MissionGenerator.cs`, estendendo os 5 geradores (`CreateScenicTourMissionSync`, `CreatePatrolMissionSync`, `CreateLineInspectionMissionSync`, `CreateTrafficOrbitMissionSync`, `CreateSarMissionSync`) com `IReadOnlyList<Airport>? referenceAirports = null` no fim e passando `candidates` em `MissionBoardCore.cs` sem alterar chamadas a `Random`.
- Panorâmico (curado e legado): gravar a referência individual de cada ponto via `OverflyWaypointCodec.FormatCoordinatePoint(..., 1.5, 3000, null, refElevFt)` e atualizar fallbacks/`mission_texts.json` para "no máximo 3.000 ft acima do aeródromo mais próximo de cada ponto".
- Trabalho aéreo: gravar a maior referência dos pontos/datum em `RefElevationFt`, formatar `min_alt`/`max_alt` absolutos em `ft MSL` (pt-BR) e atualizar fallbacks/`mission_texts.json`.
- Cobrir os 5 geradores e o desempate pela maior elevação com testes unitários, regenerar e auditar `missions_golden.json`, rodar build/testes completos e atualizar `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`.

## O que foi feito
- `src/FlightCareer.Domain/Missions/ContractData.cs`: atualizado apenas o comentário de `AerialWorkContractData.RefElevationFt`.
- `src/FlightCareer.Application/Services/MissionGenerator.cs`: adicionados `ResolveMaxReferenceElevationFt` e `FormatAltitudeFt`; `CreateScenicTourMissionSync` (ramos curado e legado) agora grava o 6º campo `RefElevationFt` por ponto usando `OverflyWaypointCodec.FormatCoordinatePoint` e atualiza os dois fallbacks; `CreatePatrolMissionSync`, `CreateLineInspectionMissionSync`, `CreateTrafficOrbitMissionSync` e `CreateSarMissionSync` calculam `RefElevationFt` pela maior referência dos pontos/datum (ou centro no fallback/órbita), formatam `min_alt`/`max_alt` absolutos em pt-BR e atualizam seus fallbacks para `ft MSL`. Nenhuma chamada a `random` foi alterada.
- `src/FlightCareer.Application/Services/MissionBoardCore.cs`: os 5 ramos (`scenic_tour`, `patrol`, `line_inspection`, `traffic_orbit`, `sar_pattern`) passam `candidates.Select(c => c.Airport).ToList()` como `referenceAirports`.
- `src/FlightCareer.Infrastructure/Data/mission_texts.json`: atualizadas as chaves `panoramico-turistico`, `voo_panoramico-turistico`, `patrulha_vigilancia`, `inspecao_linhas`, `monitoramento_trafego`, `sar`, `sar:expanding_square` e `sar:creeping_line`. Confirmado via grep que não restam ocorrências de `3.000 ft AGL` ou `acima da origem` no JSON.
- `src/FlightCareer.Tests/Missions/MissionGeneratorLocalTests.cs` e `PhaseE2C2MissionTests.cs`: adicionados 7 testes cobrindo panorâmico curado/legado (dois pontos com referências distintas), cada um dos 4 geradores aéreos com origem baixa e aeroporto alto junto aos pontos, dois aeroportos de alturas diferentes escolhendo a maior e fallback sem pontos.
- `src/FlightCareer.Tests/Missions/Golden/missions_golden.json`: regenerado e auditado via `git diff -U0`. Mudaram exatamente 22 registros (8 em `OverflyWaypoints` do panorâmico acrescentando `,0,<ref>` e 14 em `ContractData` do trabalho aéreo alterando somente `RefElevationFt`). Destinos, recompensas, distâncias, pax, carga, títulos e sorteios permaneceram idênticos (`Unexpected=0`).
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: documentado o comportamento do `ALT-REF2`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100% (1.659/1.659) — verificados após todas as edições de código e regeneração do snapshot.
- [x] `missions_golden.json` alterado apenas em `OverflyWaypoints` do panorâmico (8) e `RefElevationFt` de `ContractData` do trabalho aéreo (14); destinos, recompensas e sorteios idênticos — conferido via `git diff -U0`.
- [x] Relatório declara explicitamente que não foi testado no MSFS.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados.
- [x] Commit único na branch `fix/altitude-referencia` com a mensagem exigida, sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos.
- `dotnet test src/FlightCareer.Tests --no-build`: 1.659 aprovados, 0 falhas, 0 pulados (novos: `ScenicTour_Curado_CadaPontoUsaRefDoAerodromoMaisProximo`, `ScenicTour_LegadoPois_CadaPontoUsaRefDoAerodromoMaisProximo`, `Patrol_OrigemBaixaAeroportoAltoNosPontos_UsaRefAltaEMsl`, `LineInspection_OrigemBaixaAeroportoAltoNosPontos_UsaRefAltaEMsl`, `TrafficOrbit_OrigemBaixaAeroportoAltoNoCentro_UsaRefAltaEMsl`, `Sar_OrigemBaixaAeroportoAltoNosPontos_UsaRefAltaEMsl`, `AerialWork_DoisAeroportosAlturasDiferentes_UsaAMaior`).

## Não testado
- Não testado no MSFS 2020/2024 (sobrevoo de panorâmico com `RefElevationFt` por ponto no `FlightMonitor`/`OverflyTracker` nem avaliação de `AerialWorkTracker` com a maior referência em voo real).
- Não conferido visualmente na interface do app (descrições nos cartões do quadro e briefing).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida pendente.
