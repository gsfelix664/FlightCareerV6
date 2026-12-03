# HANGAR-ZONAS-1 — Peças por zona ao lado do avião

**Branch:** feat/hangar-zonas-1 · **Commit:** `feat(hangar): peças por zona ao lado do avião (HANGAR-ZONAS-1)` · **Data:** 2026-12-03

## Plano (antes de codar)
- Criar `Infrastructure/Data/hangar_zones.json` e `Domain/Parts/HangarZones.cs` com as 6 zonas (`motor`, `cabine`, `trem`, `asas`, `cauda`, `fuselagem`), precedência `partIds > partGroups > categoryIds > fuselagem`, resumo `HangarZoneSummary` e ordenação `HangarZoneOrder`, além de incluir o JSON em `FlightCareer.Tests.csproj`.
- Criar `UI/ViewModels/HangarZoneViewModel.cs`, atualizar `ComponentRowViewModel.cs` (removendo propriedades antigas de diagrama, mantendo `DiagramBrush`), `PilotAircraftWrapper.cs` (montando `Zones` reutilizando os mesmos `PartRowViewModel` e calculando `RepairPlan` sem ler `part.Health`) e `HangarViewModel.cs` (`SelectedZoneId`, comandos `SelectZone`/`CloseZone`/`RepairZone`/`InspectPart` e método compartilhado `ReplacePlanAsync`).
- Substituir os 17 pontos de `AircraftDiagram.xaml(.cs)` pelas 6 etiquetas + linhas-guia + âncoras 24×24, criar `HangarZonePanel.xaml(.cs)` e integrá-lo em `HangarView.xaml(.cs)` na coluna `48*` sem alterar a altura/rolagem da página e com suporte a `Esc`.
- Implementar os 9 testes especificados em `Tests/Parts/HangarZonesTests.cs`, atualizar `docs/sistemas/manutencao-hangar.md`, `docs/sistemas/README.md` e `docs/CHANGELOG.md`, validar build/testes e commitar na branch.

## O que foi feito
- `src/FlightCareer.Infrastructure/Data/hangar_zones.json`: catálogo JSON das 6 zonas, slots no canto livre da vista superior (y ≤ 192), `anchorCategory`, `categoryIds`, `partGroups` e `partIds`.
- `src/FlightCareer.Domain/Parts/HangarZones.cs`: records `HangarZoneSlot` (com `ClosestEdgeCenter`), `HangarZone`, catálogo `HangarZones` (`Load`, `LoadFromJson`, `GetById`, `TryResolveExact`, `Resolve`, lista vazia sem exceção quando ausente/inválido), `HangarZoneSummary` (`Build`, `StateLabel`) e `HangarZoneOrder` (`Rank`, `Compare`).
- `src/FlightCareer.Tests/FlightCareer.Tests.csproj`: adicionado `<None Include="..\FlightCareer.Infrastructure\Data\hangar_zones.json">` com `CopyToOutputDirectory=PreserveNewest`.
- `src/FlightCareer.UI/ViewModels/ComponentRowViewModel.cs`: removidos `_diagramAnchor`, `DiagramLeft`, `DiagramTop`, `DiagramX`, `DiagramY`, `DiagramTooltip` e `IsDiagramCritical`; mantidos `DiagramTone` e `DiagramBrush`; adicionados `ZoneStateLabel` e `ZoneStateBrush` em `PartRowViewModel`.
- `src/FlightCareer.UI/ViewModels/HangarZoneViewModel.cs`: ViewModel por zona com geometria de slot/linha-guia/âncora, resumo e selo, seções de problema ordenadas (`ProblemSections`), peças boas recolhidas (`GoodParts`/`IsGoodExpanded`), linhas clássicas (`ClassicRows`), `RepairPlan`/`CanRepair`/`RepairText`, `ShouldPulse` e destaque por inspeção (`IsHighlightedByInspection`).
- `src/FlightCareer.UI/ViewModels/PilotAircraftWrapper.cs`: coleção `Zones` atualizada em `RebuildZones()` ao fim de `UpdateReplacementPlans()`, reaproveitando os mesmos `PartRowViewModel`, renomeando `motor` para `"Motores"` quando `_engineCount > 1`, omitindo zonas vazias no modo clássico e propagando hover de inspeção para as zonas.
- `src/FlightCareer.UI/ViewModels/HangarViewModel.cs`: adicionados `SelectedZoneId`, `SelectedZone`, `HasSelectedZone`, `SelectZoneCommand`, `CloseZoneCommand`, `RepairZoneCommand`, `InspectPartCommand` e extração de `ReplacePlanAsync` de `RepairComponent`; preservação de `SelectedZoneId` quando `LoadFleetAsync` recria o wrapper do mesmo avião e fechamento ao trocar para outro avião.
- `src/FlightCareer.UI/Views/Controls/AircraftDiagram.xaml(.cs)`: removidos `Groups`, `GroupClicked`, `Hotspot_Click` e `ToolTip` global; adicionados `Zones` e `SelectZoneCommand` com 3 camadas (linhas-guia atrás, pontos 5 px com área 24×24 nas âncoras, etiquetas altura 28 com foco/Tab/Enter, `AutomationProperties.Name` e pulso no selo só quando crítica e não selecionada) e `BlueprintNameText` em linha única com reticências.
- `src/FlightCareer.UI/Views/Controls/HangarZonePanel.xaml(.cs)`: painel lateral com topo (`‹ Revisões`, nome e contagem), meio rolável com seções com problema (ação única `Inspecionar` ou `ReplaceText`), expansor de peças boas com botão `"⋯"` abrindo `ContextMenu` de item único (`Trocar · $`), estado vazio `"Nada a resolver nesta zona"`, suporte ao modo clássico e rodapé fixo `RepairZoneCommand`.
- `src/FlightCareer.UI/Views/HangarView.xaml(.cs)`: removida ligação `GroupClicked`; coluna `48*` passa a alternar `ReviewsPanel` (`Visibility.Hidden` para manter a altura e posição de rolagem idênticas) e `HangarZonePanel` com altura sincronizada ao diagrama/revisões (mínimo 300) e atalho `Esc` quando o foco está no Hangar sem diálogos abertos.
- `src/FlightCareer.Tests/Parts/HangarZonesTests.cs`: 9 testes (24 execuções) cobrindo catálogo, precedência, casos reais, limites/sobreposição de slots, âncoras em todas as 22 silhuetas, fallback de arquivo ausente/inválido, modo clássico, badges/rótulos e ordenação.
- `docs/sistemas/manutencao-hangar.md`, `docs/sistemas/README.md` e `docs/CHANGELOG.md`: documentação atualizada.

## Critérios de aceite
- [x] Build 0 erros; testes 100 % — `dotnet build src/FlightCareer.slnx -v q -nologo` com 0 erros; `dotnet test src/FlightCareer.Tests` com 1.707/1.707 aprovados (1.683 base + 24 novos casos).
- [x] `missions_golden.json` igual — verificado com `git diff -- src/FlightCareer.Tests/Fixtures/missions_golden.json` (vazio).
- [x] `git diff --stat` sem arquivos fora do § 3 — apenas arquivos previstos na § 3, docs e relatório.
- [x] Sem `part.Health` novo na UI — `git diff -- src/FlightCareer.UI | Select-String -Pattern '^\+.*\.Health\b'` vazio.
- [x] Relatório declara o que não foi conferido no app nem no MSFS — seção "Não testado" abaixo.
- [x] CHANGELOG, `docs/sistemas/manutencao-hangar.md` e `docs/sistemas/README.md` atualizados.
- [x] Um commit: `feat(hangar): peças por zona ao lado do avião (HANGAR-ZONAS-1)`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros.
- `dotnet test src/FlightCareer.Tests`: 1.707 aprovados, 0 falhas, 0 ignorados (novos em `HangarZonesTests`: `HangarZones_TodaPecaDoCatalogo_TemZona`, `HangarZones_Precedencia_PartIdVenceGrupoQueVenceCategoria`, `HangarZones_CasosReais` [10 casos], `HangarZones_SlotsDentroDoCanvasESemSobreposicao`, `HangarZones_AncorasExistemEmTodasAsSilhuetas`, `HangarZones_ArquivoAusenteOuInvalido_ListaVazia`, `HangarZones_ModoClassico_TodoComponentKindTemZona`, `HangarZoneSummary_Badge` [7 casos], `HangarZoneOrder_OrdemDosEstados`).

## Não testado
- Não conferido visualmente na interface do app WPF (C152, bimotor, A320, 747, avião sem peças, rolagem, coluna estreita, menu `"⋯"` e atalho `Esc`).
- Não testado no MSFS.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida pendente.
