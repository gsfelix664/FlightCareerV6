# Spec HANGAR-ZONAS — peças ao lado do avião, por zona

Duas tarefas, uma por sessão/branch/commit: **HANGAR-ZONAS-1** (§ 4 a 7) e, só depois do merge dela, **HANGAR-ZONAS-2** (§ 8).

## 1. Objetivo
Clicar no avião do Hangar mostra as peças daquela zona **ao lado do diagrama**, sem rolar a página, com os problemas primeiro e uma ação clara por peça.

## 2. Fatos já levantados (não redescobrir)
- Decisões do usuário: `docs/plans/hangar-efb.md` § 7 e § 8. Sistema: `docs/sistemas/manutencao-hangar.md`.
- `UI/Views/Controls/AircraftDiagram.xaml(.cs)`: canvas lógico 360×300 em `Viewbox`; 17 botões de 18 px, um por `ComponentRowViewModel` (`DiagramLeft/Top`); evento `GroupClicked`.
- `UI/Views/HangarView.xaml.cs` › `AircraftDiagram_GroupClicked`: expande o grupo, troca o filtro para `All` sem avisar e faz `BringIntoView` na sanfona (a causa da queixa).
- `UI/Views/HangarView.xaml` ~553–735: grade 52|48 (diagrama | walkaround, aviso e 4 barras de revisão). ~736: panes. ~790: sanfona. ~1003: chips `FlaggedParts`.
- `UI/ViewModels/HangarViewModel.cs`: `LoadFleetAsync` **recria todos os `PilotAircraftWrapper`** depois de cada serviço pago; por isso a zona aberta é guardada no `HangarViewModel`. `OnSelectedAircraftChanged` (~160) roda nessa recriação e também na troca de avião.
- `HangarViewModel.RepairComponent` (~538, ramo com peças): modelo a seguir para trocar várias peças (lista, panes resolvidas por `DefectPartLink.ResolvedBy`, `RunPaidServiceAsync`, `downtimeHours`). `ReplacePart` (~486) troca uma peça.
- Comandos de inspeção que já existem: `WalkaroundCommand`, `Perform50hInspectionCommand` (óleo), `Perform100hInspectionCommand` (anual). `PartRowViewModel.SourceInspectionKind` já diz qual é a mais barata que revela a peça (só devolve `Walkaround`, `OilChange` ou `Annual`).
- `ComponentRowViewModel.ReplacementPlan.Items` já traz só as peças que o piloto sabe que precisam de troca. **Use esse plano; nunca leia `part.Health`** (revelaria saúde oculta).
- `PartHangarView.Summarize` / `DiagramTone` dão pior estado, contagens e cor. `PartRowViewModel.IsUninspectedHidden` = peça não inspecionada e não quebrada.
- Preço mostrado = `DifficultyEconomy.ApplyCost` (já usado em `RepairButtonText`).
- Padrão de catálogo JSON com fallback e testes: `Domain/Parts/HangarCategories.cs` + `hangar_categories.json`. O JSON entra na UI por `Data\*.json`; **nos testes precisa de um `<None Include>` novo** em `FlightCareer.Tests.csproj` (igual ao de `hangar_categories.json`, linha 49).
- Todas as 22 silhuetas têm a vista de cima com o nariz à esquerda na faixa y 0–192 e as outras vistas abaixo. Os 4 cantos da vista de cima ficam livres: é onde vão as etiquetas.

## 3. Arquivos
- Novos: `Domain/Parts/HangarZones.cs`, `Infrastructure/Data/hangar_zones.json`, `UI/ViewModels/HangarZoneViewModel.cs`, `UI/Views/Controls/HangarZonePanel.xaml(.cs)`, `Tests/Parts/HangarZonesTests.cs`.
- Mexer: `AircraftDiagram.xaml(.cs)`, `HangarView.xaml(.cs)`, `HangarViewModel.cs`, `PilotAircraftWrapper.cs`, `ComponentRowViewModel.cs`, `FlightCareer.Tests.csproj`, docs.
- **Fora do escopo:** `blueprints.json` e suas âncoras, `hangar_categories.json`, catálogo de peças, desgaste, inspeções, preços, tempo de oficina, banco, colunas esquerda e direita, arquivos quentes do AGENTS.md § 4.3.

## 4. Contrato (HANGAR-ZONAS-1)

### 4.1 `hangar_zones.json` e `HangarZones`
`HangarZone(Id, Name, AnchorCategory, AnchorKind?, Slot{X,Y,Width}, CategoryIds, PartGroups, PartIds)`; `HangarZones`: `All`, `Default`, `Load`, `LoadFromJson`, `GetById`, `Resolve(partId, partGroup, categoryId)`.
**Precedência:** `partIds` › `partGroups` › `categoryIds` › `fuselagem` (nenhuma peça some). Sem arquivo ou JSON inválido: lista vazia + `Debug.WriteLine`, e o diagrama fica sem etiquetas (a lista de baixo continua).

| id | nome | âncora (categoria) | slot x,y,largura | categoryIds | partGroups | partIds |
|---|---|---|---|---|---|---|
| motor | Motor | core | 8, 30, 76 | oil, fuel, core, hotsection, ignition | | |
| cabine | Cabine | avionics | 8, 134, 80 | instruments, avionics, electrical, equipment | | |
| trem | Trem | gear | 8, 164, 70 | tires, brakes, gear | | |
| asas | Asas | wings | 222, 8, 66 | | Asa | |
| cauda | Cauda | controls | 290, 8, 66 | | Empenagem | |
| fuselagem | Fuselagem | fuselage | 262, 150, 94 | fuselage, doors, lights, wings, controls | Hidráulico | fuselage.antennas |

Altura do slot: 28 (constante no controle). Com mais de um motor, o nome mostrado é "Motores"; a zona é uma só e `DisplayName` já diz qual motor é (decisão § 8 do plano).
Modo clássico (sem peças): a zona usa `HangarBlueprints.ClassicCategoryId(kind)` como categoria (wings/controls não existem nesse modo; **zona sem conteúdo não aparece**).

### 4.2 Regra pura (Domain, com teste)
- `HangarZoneSummary.Build(IEnumerable<PartDisplayInfo>)` → `Worst`, `ProblemCount` (Broken+Red+Yellow), `UninspectedCount` (Uncertain), `GoodCount` (Green+Worn), `BadgeText`: número de problemas se > 0; senão `?` se houver não inspecionada; senão `✓`.
- `HangarZoneOrder.Rank(PartDisplayState)`: Broken 0, Red 1, Yellow 2, Uncertain 3, Worn 4, Green 5; empate por nome.
- `HangarZoneSummary.StateLabel(PartDisplayState)`: "Quebrada", "Crítica", "Atenção", "Não inspecionada", "Em uso", "Íntegra".
- A cor da etiqueta vem de `DiagramTone(Worst)`.

### 4.3 ViewModels
- `HangarZoneViewModel`: `Id`, `Name`, `SlotX/Y/Width`, `AnchorX/Y` (do blueprint do avião), `BadgeText`, `Brush`, `IsCritical`, `Tooltip` (nome + contagens), `IsSelected`, `IsHighlightedByInspection`, `ProblemSections` (por categoria: nome + `PartRowViewModel` com problema ou não inspecionada), `GoodParts`, `GoodText` ("12 em bom estado"), `IsGoodExpanded` (fechado ao abrir a zona), `RepairPlan`, `RepairText`, `CanRepair`; no modo clássico, `ClassicRows` (`ComponentRowViewModel`).
- Ordem das seções: pela pior peça; dentro delas, `Rank`.
- `PilotAircraftWrapper.Zones`: montada depois de `Components`/`Parts`, com os **mesmos** `PartRowViewModel` (não duplicar VM). `RepairPlan` é recalculado em `UpdateReplacementPlans`: itens dos `ReplacementPlan` das linhas cuja peça está na zona, sem repetir, passados por `PartReplacementPlanner.Plan` como em `RepairAll`.
- `HangarViewModel`: `SelectedZoneId`, `SelectZoneCommand(zone)` (clicar na zona já aberta fecha), `CloseZoneCommand`, `RepairZoneCommand(zone)`, `InspectPartCommand(row)` (encaminha para Walkaround/óleo/anual conforme `SourceInspectionKind`, com as confirmações de hoje).
- **Depois de um serviço, a zona continua aberta** (reaplicar `SelectedZoneId` no wrapper novo). Ao trocar para outro avião (Id diferente), fecha. Compare Ids: a recriação do wrapper não é troca.
- `RepairZone`: extraia de `RepairComponent` um método privado `ReplacePlanAsync(title, plan, ...)` e use nos dois, **sem mudar texto, custo, tempo ou panes resolvidas** de `RepairComponent`.

### 4.4 Diagrama
- Saem os 17 pontos. Por zona: linha-guia fina do centro da borda mais próxima da etiqueta até a âncora, ponto de 5 px na âncora e etiqueta-botão (slot, altura 28, fundo `#042C53`, borda da cor do estado, nome a 11 px e selo redondo de 16 px com `BadgeText`).
- As linhas não recebem clique e ficam atrás das etiquetas. O ponto da âncora também abre a zona (área de clique 24×24).
- Selecionada: fundo claro `#E6F1FB`, texto escuro, borda 2,5 e linha-guia ciano. Hover e foco de teclado: borda mais grossa (Tab e Enter funcionam). `AutomationProperties.Name` = nome + estado.
- Pulso só no selo de zona crítica, e só quando ela não está selecionada.
- `BlueprintNameText` continua no canto superior esquerdo (y 6); não pode encostar na etiqueta Motor (y 30): se quebrar em 2 linhas, use uma com reticências.
- Remova o `ToolTip` global do `Viewbox`.

### 4.5 Painel (`HangarZonePanel`) na coluna 48*
- Com zona aberta, o painel **substitui** walkaround + barras na mesma célula; sem zona, tudo como hoje.
- Topo: botão "‹ Revisões", nome da zona e "n peças". **Esc** fecha (só quando o foco está no Hangar e não há diálogo).
- Meio: seções com problema; cada linha (altura ≥ 34): ícone de estado + nome (12,5 px) + palavra do estado na cor (11 px) + `StaleAgeText`/`LifeNote` quando houver. Uma ação:
  - `IsUninspectedHidden` → "Inspecionar" (tooltip = `RequiredInspectionText`);
  - demais com problema → `ReplaceText` (comando de hoje).
- Fim: linha "n em bom estado" que expande; nas boas, a troca preventiva fica num botão "⋯" com menu de um item ("Trocar · $"). Sem problemas: "Nada a resolver nesta zona".
- Rodapé fixo, só se `CanRepair`: "Trocar n recomendadas · $" (`HgPrimary`).
- Altura do painel = altura do diagrama, mínimo 300; o meio rola por dentro (rolagem fina de `Themes/Quadro.xaml`). **A página não muda de posição ao abrir ou fechar.**
- Textos de no mínimo 11 px. Estado nunca só pela cor.
- Com `IsMonitoring`/`CanService` falso, as ações seguem as mesmas travas de hoje.

### 4.6 Ligação nos dois sentidos
- Hover numa barra de revisão marca `IsHighlightedByInspection` nas zonas que têm peça revelada por ela (reusar `PartRowViewModel.IsHighlightedByInspection`): etiqueta com borda ciano.
- Hover numa linha do painel não muda o diagrama (fora do escopo).

### 4.7 Limpeza
Remover `AircraftDiagram_GroupClicked`, `GroupClicked`, `DiagramLeft/Top/X/Y`, `DiagramTooltip` e o que mais ficar sem uso (conferir por grep). **`DiagramBrush` fica** (a sanfona usa). A sanfona de baixo não muda nesta tarefa.

## 5. Testes
- `HangarZones_TodaPecaDoCatalogo_TemZona`: cada peça de `parts_catalog.json` resolve para uma zona existente sem usar o fallback.
- `HangarZones_Precedencia_PartIdVenceGrupoQueVenceCategoria`.
- `HangarZones_CasosReais` (Theory): `wing.ailerons`→asas, `airframe.flaps`→asas, `empennage.stabilizers`→cauda, `hydraulic.pump`→fuselagem, `engine.carburetor`→motor, `fuselage.antennas`→fuselagem, `gear.wheels_bearings`→trem, `lights.nav`→fuselagem, `emergency.windshield_wipers`→fuselagem, `cabin.galley`→cabine.
- `HangarZones_SlotsDentroDoCanvasESemSobreposicao` (altura 28, canvas 360×300, e y ≤ 192).
- `HangarZones_AncorasExistemEmTodasAsSilhuetas`.
- `HangarZones_ArquivoAusenteOuInvalido_ListaVazia`.
- `HangarZones_ModoClassico_TodoComponentKindTemZona`.
- `HangarZoneSummary_Badge` (Theory): problemas → número; só incertas → `?`; tudo bom → `✓`; vazio → sem zona.
- `HangarZoneOrder_OrdemDosEstados`.

## 6. Critérios de aceite
1. Build 0 erros; testes 100 % (base: 1.683 + novos).
2. `missions_golden.json` **igual**.
3. `git diff --stat` sem arquivos fora do § 3.
4. Sem `part.Health` novo na UI (`git diff | grep "^+.*\.Health\b"` vazio).
5. O relatório declara o que não foi conferido no app nem no MSFS.
6. CHANGELOG, `docs/sistemas/manutencao-hangar.md` e `docs/sistemas/README.md` (classes novas).
7. Um commit: `feat(hangar): peças por zona ao lado do avião (HANGAR-ZONAS-1)`.

## 7. Conferência visual (revisor/usuário, no app)
C152, bimotor, A320, 747 e um avião sem peças: etiquetas legíveis e sem cobrir o avião; clicar em zonas seguidas não move a página; trocar uma peça mantém a zona aberta; trocar de avião fecha; Esc fecha; coluna central estreita (arrastar o divisor) não corta botões.

## 8. HANGAR-ZONAS-2 — lista completa e prioridades da tela
1. **Panes em aberto sobem**: cartão logo abaixo da faixa de status, antes do diagrama (dentro do cartão técnico ou imediatamente acima, sem mudar conteúdo nem comandos).
2. **Sanfona vira "Todas as peças"**: cabeçalho recolhível, **recolhida por padrão** para aviões com peças; aberta no modo clássico. Link "Ver todas as peças" no painel da zona e abaixo do diagrama expande e rola até ela (único rolar automático). O estado sobrevive à recriação do wrapper (guardar no `HangarViewModel`).
3. **Uma categoria aberta por vez** (abrir uma fecha as outras), exceto com filtro diferente de "Todas", busca ativa ou depois de "Expandir todas". `ApplyDefaultGroupExpansion`: só a primeira categoria com o pior estado.
4. **Busca** por nome da peça, sem diferenciar acento e maiúscula, combinada com o filtro; limpar (×). A regra de comparação fica no Domain, com teste.
5. **Chips `FlaggedParts`**: remover da tela. Manter TBO e contadores. Conferir por grep antes de tirar do VM. **Atenção:** `SetFlaggedParts` termina chamando `UpdateReplacementPlans()`; essa chamada tem de continuar acontecendo após a carga.
6. **Troca preventiva**: na lista completa, peça boa (Green/Worn) usa o mesmo "⋯" do painel.
7. **"Requer ..."** vira o botão "Inspecionar" (`InspectPartCommand`).
8. **Legibilidade**: no cartão técnico, nas panes e na lista, fonte mínima 11 px; barras das peças ganham a palavra do estado (§ 4.2) e a legenda de 5 cores sai.
9. "Reparar tudo" continua o único `HgPrimary` fora do painel de zona.
- Testes: busca sem acento; busca + filtro; uma aberta por vez (regra pura); `UpdateReplacementPlans` preservado (por revisão).
- Aceite: os do § 6, com commit `feat(hangar): lista de peças recolhida, busca e panes no topo (HANGAR-ZONAS-2)`.
