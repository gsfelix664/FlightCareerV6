# VISUAL-REF — Área de instrução sintética ancorada em referência visual

**Branch:** feat/visual-ref · **Commit:** (commit único na branch após este relatório) · **Data:** 2026-12-04

## Plano (antes de codar)
- Adicionar `AreaRefKinds` (`List<string>?`) em `MissionProfileDefinition` (`MissionDefinition.cs`) e configurar `areaRefKinds` com os 11 tipos visuais nos perfis de `instrucao_local` e `cheque` (`variant: "area"`) em `mission_catalog.json`.
- Implementar `MissionGenerator.TryPickVisualReferenceArea` (filtrando `FindPois` pela faixa `areaNm` e `kinds`, descartando POIs a < 5 NM de `nearbyTierAirports`, deduplicando por nome pela maior `Popularity` e sorteando com peso `1 + Popularity`).
- Integrar a âncora visual antes do laço de sorteio nos ramos sintéticos de `CreateLocalInstructionMissionSync` e `CreateCheckrideMissionSync` (mantendo o ramo DECEA real e o fallback procedural intactos).
- Criar `VisualRefTests.cs` com os 7 testes da spec, auditar a regeneração de `missions_golden.json` e validar build/testes.
- Atualizar `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/plans/navegacao-instrucao.md`, e gerar este relatório antes do commit único.

## O que foi feito
- [MissionDefinition.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Domain/Missions/MissionDefinition.cs): adicionada `MissionProfileDefinition.AreaRefKinds` (`List<string>?`).
- [mission_catalog.json](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Infrastructure/Data/mission_catalog.json): adicionada a lista `areaRefKinds` (`lago`, `barragem`, `montanha`, `pico`, `ilha`, `cachoeira`, `vulcao`, `cabo`, `praia`, `ponte`, `farol`) no perfil de `instrucao_local` e no perfil `variant: "area"` de `cheque` (mantendo `out_and_back` inalterado).
- [MissionGenerator.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Application/Services/MissionGenerator.cs): adicionados `TryResolveVisualRefConfig` e `TryPickVisualReferenceArea`, integrados antes do laço de sorteio nos ramos sintéticos de `CreateLocalInstructionMissionSync` e `CreateCheckrideMissionSync` (`area_dir = $"{dir} ({visualPoi.Name})"`, waypoint `$"Área {visualPoi.Name}"`, distância e rumo calculados do POI à origem; fallback intacto quando não há POI elegível ou configuração). `MissionBoardCore.cs` já encaminhava `profile` e `areaProfile` e não precisou de alteração.
- [VisualRefTests.cs](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Tests/Missions/VisualRefTests.cs): criados os 7 testes da spec (`VisualRef_SemPoiElegivel_UsaSorteio`, `VisualRef_ComRepresa_AncoraNoPoi`, `VisualRef_IgnoraTipoNaoVisual`, `VisualRef_IgnoraPoiPertoDeAeroporto`, `VisualRef_ForaDaFaixa_Ignora`, `Catalogo_AreaRefKinds`, `VisualRef_SdcoRealPlaces_EncontraItupararangaOuSaoFrancisco`).
- [missions_golden.json](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/src/FlightCareer.Tests/Missions/Golden/missions_golden.json): regenerado por `Gerador_SnapshotEquivalencia_GeraEMantemComportamentoIdentico` e auditado contra `HEAD`.
- [docs/CHANGELOG.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/CHANGELOG.md), [docs/sistemas/missoes-quadro.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/sistemas/missoes-quadro.md) e [docs/plans/navegacao-instrucao.md](file:///C:/PROJETOS/FLIGHTCAREERV6-gemini/docs/plans/navegacao-instrucao.md): atualizados com o registro da tarefa, a linha do sistema e a decisão/tarefa futura (GeoNames/OSM).

## Critérios de aceite
- [x] Build 0 erros e testes 100% (`dotnet build src/FlightCareer.slnx` com 0 erros; `dotnet test src/FlightCareer.Tests` com 1.876/1.876 aprovados).
- [x] `missions_golden.json` auditado contra `HEAD`: total permaneceu 280 registros; 70 registros mudaram em 5 origens (`KJFK`: 11, `SBJR`: 20, `SBRP`: 15, `SBSJ`: 12, `SDUB`: 12) e 9 origens permaneceram com 0 alterações (`SBGR`, `SBGL`, `SBKP`, `SBMT`, `SDCO`, `SBDN`, `SBFI`, `SWCA`, `SSKW`). Em todas as 5 origens alteradas, a primeira divergência ocorreu exatamente em `cheque` (`KJFK`, índice 49, `Área Fire Island`) ou `instrucao_local` (`SBJR`, índice 100, `Área Praia do Leme`; `SBRP`, índice 85, `Área Lagoa Preta`; `SBSJ`, índice 188, `Área Represa de Paraibuna`; `SDUB`, índice 224, `Área Ilha do Mar Virado`), com as demais mudanças decorrendo do consumo em cadeia do mesmo `Random`.
- [x] Relatório registra explicitamente o que não foi testado no app nem no MSFS.
- [x] Documentação atualizada (`CHANGELOG.md`, `missoes-quadro.md`, `navegacao-instrucao.md`).
- [x] Commit único na branch `feat/visual-ref` com a mensagem `feat(missions): área de instrução ancorada em referência visual (VISUAL-REF)`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros.
- `dotnet test src/FlightCareer.Tests`: 1.876 aprovados, 0 falhas, 0 ignorados (novos em `VisualRefTests`: `VisualRef_SemPoiElegivel_UsaSorteio`, `VisualRef_ComRepresa_AncoraNoPoi`, `VisualRef_IgnoraTipoNaoVisual`, `VisualRef_IgnoraPoiPertoDeAeroporto`, `VisualRef_ForaDaFaixa_Ignora`, `Catalogo_AreaRefKinds`, `VisualRef_SdcoRealPlaces_EncontraItupararangaOuSaoFrancisco`).

## Não testado
- Não testado no app nem no MSFS (geração do quadro/briefing na tela e execução do voo sobre a área no simulador).

## Dúvidas e decisões para o revisor
- `PlacesDataService.FromData(..., trainingAreas: null)` faz fallback ao catálogo estático `s_trainingAreas` se outro teste já carregou os dados de lugares; além disso, em `training_areas.json` existe a área DECEA `SBR806` (Aeroclube de Tatuí) a ~23,2 NM de `SDCO` (dentro do raio padrão de 25 NM). Por isso, o teste `VisualRef_SdcoRealPlaces_EncontraItupararangaOuSaoFrancisco` usa um wrapper local `RealPoisWithoutTrainingAreas` que delega `FindPois` ao `PlacesDataService` real do repositório e retorna vazio em `FindTrainingAreas`, exercitando exatamente o cenário "sem área DECEA na faixa" pedido na spec.
- Na deduplicação por nome em `TryPickVisualReferenceArea`, o descarte de POIs a `< 5 NM` de `nearbyTierAirports` é feito antes do agrupamento por nome para evitar que um ponto descartado oculte outro registro válido de mesmo nome.
