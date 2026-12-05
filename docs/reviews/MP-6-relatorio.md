# MP-6 — Um rastreador por contrato multi-escala, pontos por missão e nota por pouso

**Branch:** fix/mp-6-rastreadores · **Commit:** (commit único na branch após este relatório) · **Data:** 2026-12-05

## Plano (antes de codar)
- Criar `LandingGrade.cs` no domínio (`LandingGradeEntry`, `Score` por faixas absolutas de fpm e `Final` com média arredondada).
- Estender `MissionTrackerResults` (`MultiStopByMission`, `VisitedByMission`, `LandingFpms`, `MultiStopFor`, `VisitedFor`) e `MissionProgress` (`LandingGrades` + `newLandingGrades` em `Merge`), preservando compatibilidade com construtores e JSONs antigos.
- Atualizar `MissionCompletion`, `NextWaypointResolver` e `FlightService` para resolver rastreadores/pontos por `mission.Id`, gravar notas de pouso em `ProgressData` e formatar notas na perna parcial e na conclusão sem alterar dinheiro nem XP.
- Aplicar os 8 passos no `FlightMonitor.cs` para isolar rastreadores multi-escala e pontos restaurados por missão e coletar os fpm de pousos válidos.
- Adicionar os testes em `MultiLegTrackersAndLandingGradeTests.cs`, validar build/testes, manter `missions_golden.json` intacto, atualizar documentação e commitar.

## O que foi feito
- `src/FlightCareer.Domain/Missions/LandingGrade.cs`: criados `LandingGradeEntry(string? Icao, int TouchdownFpm, int Score)` e `LandingGrade` (`Score` 100/95/85/65/40 nas faixas ≤180/≤350/≤500/≤750/>750 fpm absolutos; `Final` retornando média arredondada ou `null` se vazio).
- `src/FlightCareer.Domain/Missions/MissionTrackerResults.cs`: adicionados parâmetros opcionais no fim (`MultiStopByMission`, `VisitedByMission`, `LandingFpms`) e métodos `MultiStopFor(Guid)` e `VisitedFor(Guid)` com fallback para `MultiStop` e `VisitedWaypoints`.
- `src/FlightCareer.Domain/Missions/MissionProgress.cs`: adicionado campo opcional `LandingGrades = null` no record e parâmetro `newLandingGrades = null` em `MissionProgressCodec.Merge`, anexando notas novas sem remover anteriores (e preservando `null` quando não há notas).
- `src/FlightCareer.Domain/Missions/MissionCompletion.cs` e `NextWaypointResolver.cs`: migrados para `trackers.VisitedFor(mission.Id)` e `trackers.MultiStopFor(mission.Id)`.
- `src/FlightCareer.Application/Services/FlightService.cs`: `ProcessFlightFinishAsync` passou a usar `MultiStopFor` e `VisitedFor`, gravar `LandingGradeEntry` em `ProgressData` (com `destinationIcao` no último pouso do voo e ` | Pouso: {score}` na mensagem parcial) e incluir `"Nota dos pousos: {final} ({n} pousos)"` em `missionWarnings` na conclusão de contratos multi-perna, sem alterar pagamento nem XP.
- `src/FlightCareer.UI/Services/FlightMonitor.cs` (resumo do diff por passo 1-8):
  1. Campo `_multiStopTracker` substituído por `_multiStopTrackers`, `_restoredVisitedByMission` e `_landingFpms`.
  2. Início do monitoramento limpa os três coletores (`Clear()`).
  3. Laço de configuração instancia, configura e restaura um `MultiStopTracker` por `m.Id` em `_multiStopTrackers[m.Id]`.
  4. `OnSimDataReceived` atualiza todos os rastreadores ativos em `_multiStopTrackers.Values`.
  5. HUD (`ContractProgressInputs`) recebe `PrimaryMultiStopTracker()` (primeiro de `_activeMissions` com rastreador ativo e escalas incompletas, senão o primeiro com rastreador, senão `null`).
  6. Sobrevoo: inspecionado `OverflyTracker.cs` — `Update(...)` itera sobre `_targets` de forma independente, sem fila nem dependência sequencial de `RestoreVisited`. Removido `_overflyTracker.RestoreVisited(...)`; pontos restaurados de cada missão são filtrados por `OverflyWaypointCodec.Parse` e guardados em `_restoredVisitedByMission[m.Id]`, e `BuildVisitedByMission()` devolve para cada missão `restored ∪ (_overflyTracker.VisitedWaypoints ∩ idents da missão)`.
  7. `RegisterLanding` adiciona `Math.Abs(touchdownFpm)` a `_landingFpms` quando `!isBounce`.
  8. `FinalizeFlightAsync` e `BuildCurrentTrackerResults` preenchem `MultiStop: PrimaryMultiStopTracker()`, `MultiStopByMission`, `VisitedByMission` e `LandingFpms`.
- `src/FlightCareer.Tests/Missions/MultiLegTrackersAndLandingGradeTests.cs`: criados 9 métodos de teste (15 casos com `[Theory]`) conforme § 7 da spec.
- Documentação atualizada: `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/plans/multipernas-manifesto.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros e `dotnet test src/FlightCareer.Tests` 100% (1.893/1.893) sem editar testes existentes.
- [x] `missions_golden.json` permaneceu inalterado (`git diff --name-only` conferido).
- [x] Diff do `FlightMonitor.cs` resumido por passo (1-8) neste relatório e verificação do `OverflyTracker` documentada.
- [x] `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/plans/multipernas-manifesto.md` (§ 3.4, § 3.5 e tabela § 4) atualizados.
- [x] Commit único `fix(missions): rastreador por contrato multi-escala e nota por pouso (MP-6)` na branch `fix/mp-6-rastreadores` (sem push).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos.
- `dotnet test src/FlightCareer.Tests --no-build`: 1.893 aprovados, 0 falhas, 0 pulados (novos: `MissionTrackerResults_MultiStopFor_UsaDicionarioEFallback`, `MissionCompletion_DoisMultiEscala_CadaUmAvaliaSeuRastreador`, `MissionCompletion_PontoRestauradoDeOutraMissao_NaoConta`, `NextWaypointResolver_DuasMultiEscala_UsaProgressoDeCada`, `LandingGrade_Score_Faixas` [7 casos], `LandingGrade_Final_MediaArredondadaENuloSeVazio`, `MissionProgressCodec_Merge_AnexaNotasSemPerderAnteriores`, `MissionProgressCodec_JsonAntigoSemNotas_DesserializaComNulo`, `FlightService_VfrTrianglePernaParcial_GravaNotaDePousoEMostraNotaFinalNaConclusao`).

## Não testado
- Execução real no MSFS com dois contratos multi-escala (ex.: dois triângulos VFR) no mesmo voo.
- Exibição ao vivo no HUD (`PrimaryMultiStopTracker` alternando após conclusão do primeiro contrato).
- Visualização na tela/overlay das notas de pouso na perna parcial (` | Pouso: {score}`) e na conclusão (`Nota dos pousos: {final} ({n} pousos)`).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida. Confirmado que `OverflyTracker.Update` não depende de sequência de `RestoreVisited`, permitindo remoção completa da restauração compartilhada em `_overflyTracker`.

## Correções (rodada 1)
- `src/FlightCareer.Domain/Missions/OverflyRestore.cs`: criado helper estático puro `OverflyRestore.UniqueIdents(IEnumerable<(Guid Id, IEnumerable<string> Idents)>?)`, retornando apenas os identificadores de sobrevoo presentes em uma única missão ativa (case-insensitive, com `Trim`, tolerando duplicatas dentro da mesma missão e excluindo idents compartilhados entre duas ou mais missões).
- `src/FlightCareer.UI/Services/FlightMonitor.cs`:
  - Adicionado cache `_overflyIdentsByMission` (`Dictionary<Guid, HashSet<string>>`), limpo no início do monitoramento junto com `_restoredVisitedByMission`.
  - Na configuração de `OverflyWaypoints`, os idents de cada missão são cacheados uma única vez em `_overflyIdentsByMission` durante o `OverflyWaypointCodec.Parse` inicial; a montagem de `_restoredVisitedByMission` e `BuildVisitedByMission()` passam a reutilizar esse dicionário sem repetir `Parse` a cada pacote de telemetria.
  - Após montar `_restoredVisitedByMission`, `_overflyTracker.RestoreVisited(...)` volta a ser chamado **apenas** com os pontos restaurados cujo ident está em `OverflyRestore.UniqueIdents(...)`, mantendo o HUD (`Pontos X/Y`) correto em contratos retomados sem gerar crédito cruzado para idents compartilhados.
- `src/FlightCareer.Tests/Missions/MultiLegTrackersAndLandingGradeTests.cs`: adicionados 2 testes (`OverflyRestore_UniqueIdents_MantemExclusivosEExcluiCompartilhados` e `OverflyRestore_HudRestauraUnicoSemCreditoCruzado`) cobrindo a regra pura e a exibição no `ContractProgressFormatter` com `OverflyTracker`. O `FlightMonitor` em si não é coberto pelos testes do Domain e depende de teste ao vivo no MSFS.
- Build e testes após as correções: `dotnet build src/FlightCareer.slnx -v q -nologo` (0 erros, 0 avisos novos) e `dotnet test src/FlightCareer.Tests --no-build` (1.895 aprovados, 0 falhas, 0 pulados). Commit da rodada 1: `fix(missions): HUD restaura pontos de uma só missão (MP-6)` (após `a960bb4`).
