# HANGAR-EFB-3 — Ajustes do usuário na tela do Hangar

**Branch:** `feat/hangar-efb-3` · **Commit:** (único da tarefa na branch) · **Data:** 2026-11-30

## Plano (antes de codar)
- 1. Criar `src/FlightCareer.Infrastructure/Data/hangar_categories.json` e `src/FlightCareer.Domain/Parts/HangarCategories.cs` no padrão de `InsuranceRules`, ligar o JSON em `FlightCareer.Tests.csproj` e remover `HangarComponentGroups.cs`.
- 2. Criar `src/FlightCareer.Domain/Components/MaintenanceBar.cs` com regras puras de título, valor, selo (`OK`/`EM DIA`/`ATENÇÃO`/`VENCIDO`), estado e fração para óleo (crescente com uso), anual, ignição e TBO usando `MaintenancePricing`.
- 3. Atualizar `ComponentRowViewModel`, `PilotAircraftWrapper`, `HangarViewModel` e `AircraftDiagram.xaml` para remover `AirworthinessFill`/`Empty`, agrupar peças e defeitos marcados pelas 17 categorias, exibir `ATA`, restringir texto de vida no topo a `core` e `oil` e ajustar o tamanho dos nós do diagrama.
- 4. Atualizar `HangarView.xaml` para deixar apenas a barra de combustível no cartão da frota, colocar Walkaround + `UninspectedPartsHint` + 4 barras clicáveis ao lado do diagrama (removendo "Serviços no pátio"), aplicar o estilo `HgFuelSlider` âmbar e exibir o selo `ATA` na sanfona com quebra de linha.
- 5. Substituir `HangarComponentGroupsTests` por `HangarCategoriesTests` e adicionar `MaintenanceBarTests`, rodar build/testes filtrados, atualizar `docs/plans/hangar-efb.md`, `docs/sistemas/manutencao-hangar.md` e `docs/CHANGELOG.md`, e commitar.

## O que foi feito
- `src/FlightCareer.Infrastructure/Data/hangar_categories.json`: 17 categorias detalhadas da oficina na ordem da spec, com `id`, `name`, `ata`, `diagram {x,y}`, `icon`, `partGroups` e `partIds`.
- `src/FlightCareer.Domain/Parts/HangarCategories.cs`: leitor JSON + fallback, resolução onde `partIds` vencem `partGroups` e consulta por `Id`.
- `src/FlightCareer.Domain/Parts/HangarComponentGroups.cs`: removido conforme a spec.
- `src/FlightCareer.Domain/Components/MaintenanceBar.cs`: cálculo puro de `Oil`, `Annual`, `Ignition` e `Tbo` usando os intervalos de `MaintenancePricing` e os mesmos limiares anteriores (`1.2 h`, `2.5 h`, `12.5 h`, `12.5 h`).
- `src/FlightCareer.UI/ViewModels/ComponentRowViewModel.cs`: suporte a `HangarCategory`, propriedades `CategoryId`, `AtaBadge`, `HasAtaBadge`, `IconKind`, coordenadas do diagrama via categoria (alinhadas ao nó de 20×20) e texto de vida no topo restrito a `core` (TBO) e `oil` (óleo).
- `src/FlightCareer.UI/ViewModels/PilotAircraftWrapper.cs` e `HangarViewModel.cs`: remoção de `AirworthinessFill`/`AirworthinessEmpty` e propriedades antigas das barras/botões; agrupamento de peças, flagged parts, planos de troca e diagrama pelas 17 categorias (mantendo `ComponentKind` real de cada peça para escopo de inspeção e `TotalRepairCost` sem duplicidade); exposição de `OilBar`, `AnnualBar`, `IgnitionBar`, `TboBar`, preços e `TboTooltip`.
- `src/FlightCareer.UI/Views/Controls/AircraftDiagram.xaml`: redução dos nós para `20×20`, anel `16×16` e ponto `9×9` (`11×11` no hover) para evitar sobreposição com distância mínima de 22 px.
- `src/FlightCareer.UI/Views/HangarView.xaml`: removida a barra de aeronavegabilidade do cartão da frota; substituída a grade de "Serviços no pátio" por Walkaround + `UninspectedPartsHint` + 4 barras clicáveis com hover/ToolTip/quebra de linha; adicionado `HgFuelSlider` âmbar com `IsMoveToPointEnabled="True"` e suporte a teclado; adicionada etiqueta `ATA` no cabeçalho da sanfona.
- `src/FlightCareer.Tests/FlightCareer.Tests.csproj`, `src/FlightCareer.Tests/Parts/HangarCategoriesTests.cs`, `src/FlightCareer.Tests/Components/MaintenanceBarTests.cs` (e remoção de `HangarComponentGroupsTests.cs`).
- `docs/plans/hangar-efb.md`, `docs/sistemas/manutencao-hangar.md` e `docs/CHANGELOG.md`: atualizados com as decisões de 2026-11-30 e o novo estado do sistema.

## Critérios de aceite
- [x] Build com 0 erros (`dotnet build src/FlightCareer.slnx -v q -nologo --no-incremental -p:OutDir="$env:TEMP\fc_build_efb3\"`: `0 Error(s)`).
- [x] Testes 100 % aprovados (`1610/1610`), incluindo `HangarCategoriesTests` (29 casos contando teorias) e `MaintenanceBarTests` (4 testes).
- [x] `missions_golden.json` e arquivos fora do escopo (desgaste, SimConnect, `FlightMonitor`, `MainViewModel`, `AppDbContext`, seguro) inalterados.
- [x] Conferência estática de `HangarView.xaml`: 32 `StaticResource` usados e todos definidos; bindings conferidos nos ViewModels.
- [x] `docs/plans/hangar-efb.md`, `docs/sistemas/manutencao-hangar.md` e `docs/CHANGELOG.md` atualizados.
- [ ] Conferência visual na tela do app (1280 px, barras clicáveis, slider âmbar, diagrama com até 17 nós e sanfona com etiquetas ATA) — não executada para não abrir o app nem alterar o banco local.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo --no-incremental -p:OutDir="$env:TEMP\fc_build_efb3\"`: `0 Error(s)`, `85 Warning(s)` (pré-existentes; usado `-p:OutDir` temporário porque havia uma instância de `FlightCareer.UI` em execução travando as DLLs em `bin\Debug`).
- `dotnet test src/FlightCareer.Tests --no-build --filter "FullyQualifiedName~HangarCategoriesTests|FullyQualifiedName~MaintenanceBarTests"`: `Passed: 32, Failed: 0` (28 casos em `HangarCategoriesTests` e 4 em `MaintenanceBarTests`).
- `dotnet test src/FlightCareer.Tests`: `Passed! - Failed: 0, Passed: 1610, Skipped: 0, Total: 1610`.

## Não testado
- Conferência visual na tela do app (largura de 1280 px sem corte de texto, interação/hover/clique nas 4 barras e Walkaround, slider de abastecimento âmbar com mouse/teclado, diagrama MRO com nós de 16 px).
- Não testado no MSFS (`SimConnect`).

## Dúvidas e decisões para o revisor
- **`ÓLEO {{SPEC}} FILTROS` na spec:** no prompt recebido pelo executor, `&` foi expandido por `tools/agents/gemini-task.sh` (`${PROMPT//\{\{SPEC\}\}/$SPEC}`) para `{{SPEC}}`. Conferido no protótipo HTML (linha 270) que o texto pretendido é `ÓLEO & FILTROS (CICLO 12H)`.
- **Build com `-p:OutDir` temporário:** uma instância do `FlightCareer.UI` (PID 4204) estava aberta travando a cópia de DLLs para `src/FlightCareer.UI/bin/Debug`; conforme `docs/agents/LICOES.md`, a compilação completa da solução foi validada em pasta temporária e limpa em seguida.
