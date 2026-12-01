# Revisão HANGAR-REDESENHO — APROVADO (1ª rodada, 2026-11-28, Gemini Neon)

Commit revisado: `d2e121e` (`feat/hangar-redesenho`).

- Escopo conforme `docs/plans/correcoes-voo-forcado-sdco.md` (E5 e sugestões 1–9); sem alterações de schema/banco de dados, sem novos pacotes e mantendo `missions_golden.json` inalterado.
- Domínio (`PartInspectionScope.cs`, `PartHangarView.cs`) e testes (`PartHangarViewTests.cs`):
  - Correção E5 validada: peças não quebradas com `KnownAtAirframeHours == null` retornam `PartDisplayState.Uncertain` / `PartKnownBand.Unknown` (`"—"`, `"nunca inspecionada"`), nunca `✓` verde.
  - `PartInspectionScope`, `PartVisualBlocks`, `StaleAgeText`, `LatestCheckText` e `HangarPartFilter`/`MatchesFilter` com 5 novos testes unitários determinísticos e ajuste de `BuildList_OrdemPorGravidade` para o contrato de E5.
- UI e ViewModels (`HangarIcons.cs`, `ComponentRowViewModel.cs`, `PilotAircraftWrapper.cs`, `HangarViewModel.cs`, `HangarView.xaml`, `HangarView.xaml.cs`):
  - Zero `%` de condição adicionado (`SEM-PORCENTO` preservado) e modo clássico (`!HasPartsDriven`) intacto.
  - Barra de 4 blocos (45% opacidade em leitura antiga, `?` para desconhecida, `✖` para quebrada), micro-ícone de origem, pílula `"Requer ..."`, grade de 2 colunas com 2ª linha condicional, `LatestCheckText`, barra segmentada em `CONDIÇÃO GERAL`, filtros no topo, pílulas de resumo por sistema e `Walkaround · $0` no card `INSPEÇÕES E REVISÕES` com realce ciano no hover.
- Build 0 erros; **1.348/1.348** testes aprovados (`dotnet test src/FlightCareer.Tests`).
- Docs atualizados (`CHANGELOG.md`, `manutencao-hangar.md`, `correcoes-voo-forcado-sdco.md`).
- **Não conferido com o app aberto nem no MSFS.**
