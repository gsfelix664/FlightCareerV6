# HANGAR-BLUEPRINT — Blueprint por silhueta no diagrama MRO

**Branch:** `feat/hangar-blueprint` · **Commit:** (único da tarefa na branch) · **Data:** 2026-11-30

## Plano (antes de codar)
- 1. Criar `src/FlightCareer.Domain/Parts/HangarBlueprints.cs` no padrão de `HangarCategories.cs` (leitor de `blueprints.json`, `Resolve` por modelo case-insensitive com fallback por `EngineClass` e blueprint vazio sem exceção se o arquivo faltar) e ligar `blueprints.json` em `FlightCareer.Tests.csproj`.
- 2. Remover `diagram` de `hangar_categories.json`, `HangarDiagramPoint` de `HangarCategories.cs`, `DiagramPositions`/`DiagramPositionFor` de `HangarIcons.cs` e `DiagramaDistanciaMinima` de `HangarCategoriesTests.cs`.
- 3. Integrar `HangarBlueprints` em `ComponentRowViewModel`, `PilotAircraftWrapper` e `HangarViewModel`, usando `anchors[idDaCategoria]` (e mapeamento clássico por `ComponentKind`), ajustando os nós para 18×18 e cinza `#9FB3C8`.
- 4. Atualizar `AircraftDiagram.xaml` e `.xaml.cs` (canvas 360×300 em `Viewbox`, fundo gradiente azul `#0D3478` → `#1854A0` a 45°, grade 10/50, shapes `#E1EEFF` congeladas, nome do blueprint no canto superior esquerdo e nós 18×18) e ajustar `HangarView.xaml`.
- 5. Criar `src/FlightCareer.Tests/Parts/HangarBlueprintsTests.cs`, rodar `dotnet build` (com `OutDir` temporário) e `dotnet test`, atualizar `docs/sistemas/manutencao-hangar.md`, `docs/plans/hangar-efb.md` e `docs/CHANGELOG.md`, e commitar na branch.

## O que foi feito
- `src/FlightCareer.Domain/Parts/HangarBlueprints.cs`: leitor de `blueprints.json` (`BlueprintPoint`, `BlueprintCanvas`, `BlueprintShape`, `AircraftBlueprint`, `HangarBlueprints`), `Resolve(model, engineClass)` case-insensitive com fallback `mono_asa_alta` / `turbo_mono_alta` / `jato_corredor_unico`, `ClassicCategoryId(ComponentKind)` para o modo clássico e retorno de `Empty` com `Debug.WriteLine` caso o arquivo falte.
- `src/FlightCareer.Tests/FlightCareer.Tests.csproj`: ligado `blueprints.json` com `CopyToOutputDirectory=PreserveNewest` em `Data\blueprints.json`.
- `src/FlightCareer.Infrastructure/Data/hangar_categories.json`, `src/FlightCareer.Domain/Parts/HangarCategories.cs`, `src/FlightCareer.UI/ViewModels/HangarIcons.cs` e `src/FlightCareer.Tests/Parts/HangarCategoriesTests.cs`: removidos `diagram`, `HangarDiagramPoint`, `DiagramPositions`/`DiagramPositionFor` e `DiagramaDistanciaMinima`.
- `src/FlightCareer.UI/ViewModels/ComponentRowViewModel.cs`, `PilotAircraftWrapper.cs` e `HangarViewModel.cs`: injeção de `HangarBlueprints`, exposição de `PilotAircraftWrapper.Blueprint`, âncora por categoria (ou `ClassicCategoryId` sem peças), `DiagramLeft`/`DiagramTop` ajustados para nó 18×18 (`-9.0`) e `HangarPalette.DiagramGray` (`#9FB3C8`).
- `src/FlightCareer.UI/Views/Controls/AircraftDiagram.xaml` e `.xaml.cs`: canvas 360×300 em `Viewbox` com cantos arredondados (`RadiusX=10, RadiusY=10`), fundo `#0D3478` → `#1854A0` a 45°, grade branca 10/50 (alfa 22 / 55), renderização sem preenchimento de `shapes` congeladas (`Freeze` + cache por `Id`) com traço `#E1EEFF` por `kind` (`body` 235/1.0, `thin` 165/0.55, `prop` 210/0.9, `dim` 110/0.5), nome do blueprint no canto superior esquerdo (`MaxWidth=112`), tooltip de clique no `Viewbox` e nós 18×18 (anel 15 com `#99081A33`, ponto 9 e 11 no hover com contorno `#081A33`).
- `src/FlightCareer.UI/Views/HangarView.xaml`: binding `Blueprint="{Binding Blueprint}"`, `VerticalAlignment="Top"` (sem `MinHeight="185"`) mantendo proporção 360:300 alinhada às 4 barras, e bolinha da legenda "Não inspecionado" em `#9FB3C8`.
- `src/FlightCareer.Tests/Parts/HangarBlueprintsTests.cs`: 12 casos de teste cobrindo `aircrafts.csv`, âncoras das 17 categorias dentro do canvas com distância mínima 20, `shapes`, fallback por classe/case-insensitive, arquivo ausente e modo clássico.
- `docs/sistemas/manutencao-hangar.md`, `docs/plans/hangar-efb.md` e `docs/CHANGELOG.md`: atualizados conforme a spec.

## Critérios de aceite
- [x] `Domain/Parts/HangarBlueprints.cs` implementado com `Resolve`, fallback por classe e retorno vazio sem exceção se o arquivo faltar — verificado via `HangarBlueprintsTests`.
- [x] `AircraftDiagram` em canvas 360×300 com gradiente blueprint, grade 10/50, shapes `#E1EEFF` congeladas, nome no canto superior esquerdo e nós 18×18 legíveis com `#9FB3C8` — verificado no código XAML/C# e compilado em `FlightCareer.UI`.
- [x] `diagram` removido de `hangar_categories.json`, `HangarCategories`, `HangarIcons.DiagramPositions` e teste antigo — verificado por busca no código e execução dos testes.
- [x] `HangarBlueprintsTests` cobrindo todos os modelos do `aircrafts.csv`, âncoras, shapes e fallback — 12/12 aprovados.
- [x] `dotnet build` com 0 erros (`OutDir` temporário) e `dotnet test` 100 % aprovados (1.621/1.621).
- [x] `missions_golden.json` inalterado, `docs/CHANGELOG.md`, `docs/sistemas/manutencao-hangar.md` e `docs/plans/hangar-efb.md` atualizados.

## Build e testes
- `dotnet build src/FlightCareer.slnx -p:OutDir="$env:TEMP\fc-hangar-blueprint-build\" -v q -nologo`: 0 erros, 0 avisos nos arquivos alterados (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests`: 1.621 aprovados, 0 falhas, 0 ignorados (`HangarBlueprintsTests`: 12 aprovados).

## Não testado
- Renderização visual do `AircraftDiagram` em tempo de execução na tela do Hangar (alinhamento com as 4 barras, legibilidade sobre as 20 silhuetas, hover/pulsar) e integração com o MSFS.

## Dúvidas e decisões para o revisor
- Nenhuma.
