# Spec HANGAR-UX — Hangar com decisão no topo (opção A)

Plano e decisões do usuário: `docs/plans/hangar-ux.md`. Sistema: `docs/sistemas/manutencao-hangar.md`.
Três tarefas, nesta ordem, na branch `feat/hangar-ux`: **HANGAR-UX-1** (regra pura, Domain), **HANGAR-UX-2** (ViewModels e coluna central), **HANGAR-UX-3** (colunas laterais e limpeza). Faça **só** a tarefa pedida.

## 1. Objetivo
A tela responde, nesta ordem: **posso voar? o que precisa de atenção? o que faço agora e quanto custa?**

## 2. Fatos já levantados (não redescobrir)
- Hoje o status vem de `AircraftStatusEvaluator.Evaluate` (`Domain/Components/ComponentMaintenance.cs:102`) + peças + panes em `PilotAircraftWrapper.Status` (`:396`), e ao lado aparece `AirworthinessText` (`:245`), que pode contradizê-lo ("PRONTA PARA VOO" junto de "Incerta").
- O que **impede o voo de verdade** (`MainViewModel.cs:1332`, `FlightDispatchCheck.cs`, `FlightPreparation.cs:112`): perda total; `aircraft.IsInterdicted` (anual vencida); peça quebrada com `BlocksFlightWhenBroken` (`PartAirworthiness.GroundingParts`); pane com `IsGrounding`; **seguro vencido** (`InsurancePolicy.IsActive`), que o status de hoje ignora. Mais nada.
- Óleo, ignição, retífica e vida de peça vencidos **não** impedem o voo (`docs/plans/economia-estabilidade.md:54`).
- Os contadores de horas param em 0 no voo (`FlightService.cs:172`): "vencida há 0 h" não informa nada; use só "vencida".
- Quem revela o quê: `PartInspectionScope.CheapestRevealingInspection` / `IsRevealedBy`. Estado exibido: `PartHangarView.DisplayState` (nunca use `part.Health`, só o que `PartDisplayInfo` já diz).
- Escala: 1 h do jogo = 4 h reais (`MaintenancePricing.RealHours`). **Decisão do usuário: na tela, só horas do jogo; o equivalente real só na dica do mouse.**
- Preço exibido = `DifficultyEconomy.ApplyCost(custo)`, formato `:C0`.
- `FlightCareer.Tests` não referencia a UI: por isso a regra fica no Domain. `Tests/UI/TipografiaTests.cs` recusa `FontSize` literal em XAML.
- `StatusText` do wrapper também aparece no HUD (`Views/DebugOverlayWindow.xaml:1142`).

## 3. Fora do escopo (todas)
Regras de desgaste, preços, inspeções, seguro e despacho; catálogos JSON; `AppDbContext`; `SimConnectService`, `FlightMonitor`; diálogos de confirmação dos serviços; tela do Mercado, briefing e translado. Não crie `catch {}` vazio nem `new Random()`.

---

# HANGAR-UX-1 — regra da decisão (Domain)

## Arquivos
- Criar `Domain/Parts/HangarDecision.cs` e `Tests/Parts/HangarDecisionTests.cs`.
- Mexer: `Domain/Components/MaintenanceBar.cs`, `Domain/Parts/PartInspectionFlags.cs` (só `LifeNote`), `Domain/Parts/PartHangarView.cs` (só `GroupLifeInfo`), `Domain/Parts/PartInspectionScope.cs` (só acrescentar), `Domain/Parts/HangarZones.cs` (só acrescentar em `HangarZoneSummary`) e os testes que fixam esses textos.
- **Não** mexer na UI (ela precisa continuar compilando).

## Contrato (`namespace FlightCareer.Domain.Parts`)
```csharp
public enum HangarVerdict { CanFly, CanFlyWithRemarks, CannotFly, Destroyed }
public enum HangarActionPriority { BlocksFlight = 0, Recommended = 1, CanWait = 2 }
public enum HangarActionKind { RepairDefect, ReplacePart, RepairComponent, Walkaround, OilChange, AnnualInspection, IgnitionRevision, Overhaul, RenewInsurance }

public sealed record HangarDefectInput(Guid Id, string Title, string Detail, string? Tooltip, bool IsGrounding, bool IsInspectionOnly, IReadOnlyCollection<Guid> LinkedPartIds, double Cost);
public sealed record HangarPartInput(Guid Id, string Name, PartDisplayState State, bool BlocksFlightWhenBroken, bool IsCritical, string? LifeNote, HangarInspectionKind RevealedBy, double ReplaceCost);
public sealed record HangarComponentInput(ComponentKind Kind, string Name, double DisplayedHealth, bool CanRepair, double RepairCost);

public sealed record HangarDecisionInput
{
    public bool IsDestroyed { get; init; }
    public bool IsInterdicted { get; init; }
    public string InterdictionReason { get; init; } = "";
    public bool IsInsured { get; init; } = true;
    public EngineClass EngineClass { get; init; }
    public double HoursUntilOil { get; init; }
    public double HoursUntilAnnual { get; init; }
    public double HoursUntilIgnition { get; init; }
    public double HoursUntilOverhaul { get; init; }
    public double OilCost { get; init; }
    public double AnnualCost { get; init; }
    public double IgnitionCost { get; init; }
    public double OverhaulCost { get; init; }
    public double InsuranceCost { get; init; }
    public IReadOnlyList<HangarDefectInput> Defects { get; init; } = [];
    public IReadOnlyList<HangarPartInput> Parts { get; init; } = [];
    public IReadOnlyList<HangarComponentInput> Components { get; init; } = [];   // só no modo clássico (Parts vazio)
}

public sealed record HangarActionItem(HangarActionKind Kind, HangarActionPriority Priority, int Rank, string Title, string Detail, string ButtonLabel, double Cost, Guid? TargetId = null, ComponentKind? Component = null, string? Tooltip = null);

public sealed record HangarDecision(HangarVerdict Verdict, string Title, string ShortTitle, string Reason, string CertaintyText, IReadOnlyList<HangarActionItem> Items)
{
    public HangarActionItem? Main => Items.Count > 0 && Items[0].Priority != HangarActionPriority.CanWait ? Items[0] : null;
}

public static class HangarDecisionPlanner { public static HangarDecision Build(HangarDecisionInput input); }
```

## Itens (`Items`), ordenados por `Priority`, `Rank`, `Title` (OrdinalIgnoreCase)
Cada serviço (`Walkaround`, `OilChange`, `AnnualInspection`, `IgnitionRevision`, `Overhaul`, `RenewInsurance`) aparece **no máximo uma vez**: se houver mais de um motivo, fica a prioridade mais alta (e o rank dela) e o `Detail` junta as frases com um espaço, a do motivo mais grave primeiro.

| Situação | Kind | Prioridade / Rank | Title | Detail | ButtonLabel |
|---|---|---|---|---|---|
| Pane `IsGrounding` | RepairDefect | Blocks 0 | título da pane | `{Detail} Impede o voo.` | `Reparar` ou `Inspecionar` (só `IsInspectionOnly`) |
| Peça `Broken` e `BlocksFlightWhenBroken`, sem pane ligada | ReplacePart | Blocks 1 | nome | `Quebrada. Impede o voo até a troca.` | `Trocar` |
| `IsInterdicted` | AnnualInspection | Blocks 2 | `Inspeção anual vencida` | `Impede o voo até a inspeção.` | `Fazer inspeção anual` |
| `!IsInsured` | RenewInsurance | Blocks 3 | `Seguro vencido` | `Sem seguro ativo, o voo não é autorizado.` | `Ativar seguro` |
| Peça `Broken` que não bloqueia, sem pane ligada | ReplacePart | Recommended 0 | nome | `Quebrada. Não impede o voo.` | `Trocar` |
| Peça `Red` | ReplacePart | Recommended 1 | nome | `Crítica: chance de pane a cada hora de voo. Não impede o voo.` | `Trocar` |
| Componente clássico, saúde < 20 | RepairComponent | Recommended 1 | nome | igual à linha de cima | `Reparar` |
| Pane não `IsGrounding` | RepairDefect | Recommended 2 | título da pane | `{Detail} Não impede o voo.` | como acima |
| Há peças `Uncertain` com `RevealedBy == Walkaround` | Walkaround | Recommended 3 | `1 peça externa sem inspeção recente` / `{n} peças externas sem inspeção recente` | `O walkaround mostra o estado delas sem custo.` (n = 1: `dela`) | `Fazer walkaround` |
| Anual com 0 < h ≤ `AnnualWarnHours` (e não interditada) | AnnualInspection | Recommended 4 | `Inspeção anual perto do prazo` | `Faltam {h:F1} h de voo; vencida, impede o voo.` | `Fazer inspeção anual` |
| Óleo ≤ 0 | OilChange | Recommended 4 | `Troca de óleo vencida` | `Não impede o voo.` | `Trocar o óleo` |
| Ignição ≤ 0 (só `Piston`) | IgnitionRevision | Recommended 4 | `Revisão da ignição vencida` | `Não impede o voo.` | `Revisar a ignição` |
| Retífica ≤ 0 | Overhaul | Recommended 4 | `Retífica do motor vencida` | `Não impede o voo.` | `Retificar o motor` |
| Peças `Uncertain` com `RevealedBy == OilChange` | OilChange | Recommended 4 se alguma `IsCritical`, senão CanWait 0 | `1 peça do motor sem inspeção recente` / `{n} peças do motor…` | `A troca de óleo mostra o estado do motor e do óleo.` | `Trocar o óleo` |
| Peças `Uncertain` com `RevealedBy == Annual` | AnnualInspection | idem | `1 peça interna…` / `{n} peças internas sem inspeção recente` | `A anual mostra o estado do avião inteiro.` | `Fazer inspeção anual` |
| Peça `Yellow` | ReplacePart | Recommended 5 | nome | `Atenção: perto do limite. Não impede o voo.` | `Trocar` |
| Componente clássico, 20 ≤ saúde < 40 | RepairComponent | Recommended 5 | nome | igual à linha de cima | `Reparar` |
| Óleo, ignição (`Piston`) ou retífica com 0 < h ≤ limite de aviso | o do serviço | CanWait 1 | `Troca de óleo perto do prazo` / `Revisão da ignição perto do prazo` / `Retífica do motor perto do prazo` | `Faltam {h:F1} h de voo.` | o do serviço |

- Limites de aviso: `MaintenanceBar.OilWarnHours`, `AnnualWarnHours`, `IgnitionWarnHours`, `TboWarnHours`. Números com `CultureInfo.InvariantCulture`.
- `LifeNote` da peça, quando houver, vai ao fim do `Detail`: ` {LifeNote}.` (ex.: `Atenção: perto do limite. Não impede o voo. 125 pousos · limite 60 (vencido).`).
- "Sem pane ligada" = o `Id` da peça não está em `LinkedPartIds` de nenhuma pane aberta (a pane já troca a peça).
- `{Detail}` de pane: se não terminar em `.`, `!` ou `?`, acrescente `.` antes da frase seguinte.
- `IsInterdicted` com `HoursUntilAnnual <= 0` vira **um** item de anual, não dois. Peça `Green`/`Worn` nunca vira item.
- No motivo juntado, o `Title` é o do motivo mais grave.
- `IsDestroyed`: `Items` vazio.

## Veredito e textos
| Verdict | Quando | Title | ShortTitle | Reason |
|---|---|---|---|---|
| Destroyed | `IsDestroyed` | `Perda total` | `Perda total` | `A aeronave foi destruída. Acione o seguro ou descarte-a.` |
| CannotFly | há item BlocksFlight | `Não pode voar` | `Não pode voar` | 1: `{Title}.` · n: `{Title do 1º} e mais {n-1} {pendência|pendências} que {impede|impedem} o voo.` |
| CanFlyWithRemarks | há item Recommended | `Pode voar, com ressalvas` | `Com ressalvas` | 1: `{Title}.` · n: `{n} itens recomendados antes do voo.` |
| CanFly | resto | `Pode voar` | `Pode voar` | sem itens: `Nada pendente.` · com itens: `1 item pode esperar.` / `{n} itens podem esperar.` |

`CertaintyText`: sem peças → `""`; todas conhecidas → `Estado de todas as peças conhecido`; senão `{conhecidas} de {total} peças com estado conhecido` (conhecida = estado diferente de `Uncertain`).

## Textos em horas do jogo
- `LifeNote`, horas: vencida → `{horas:F0} h de voo · limite {vida:F0} (vencido)`; ≥ 90 % → `{horas:F0} h de voo · limite {vida:F0} (faltam {r:F0})`. Pousos e calendário não mudam.
- `GroupLifeInfo`: `Retífica do motor em {r:F0} h de voo` / `Retífica do motor vencida`; `Troca de óleo em {r:F0} h de voo` / `Troca de óleo vencida`; `Revisão da ignição em {r:F0} h de voo` / `Revisão da ignição vencida`.
- `MaintenanceBar`: títulos `Óleo e filtros`, `Inspeção anual`, `Ignição`, `Retífica do motor`; `ValueText` de todas: `faltam {r} h` (óleo, anual e ignição com `F1`, retífica com `F0`) ou `vencida` quando ≤ 0. `BadgeText`, `Status`, `Fraction` e `IsElapsedBar` **não mudam** (a barra do óleo continua crescente: decisão do usuário de 2026-11-30).

## Acréscimos
- `PartInspectionScope.ServiceName(kind)`: `Walkaround`, `Troca de óleo`, `Inspeção anual` (Annual), `Revisão da ignição`, `Retífica do motor`, `""` (None).
- `PartInspectionScope.ServiceReach(kind)`: `peças visíveis por fora`, `motor e óleo`, `avião inteiro`, `ignição`, `motor`, `""`.
- `HangarZoneSummary.CountsLabel(IReadOnlyDictionary<PartDisplayState,int>)`: só o que existe, nesta ordem, separado por ` · `: `{n} quebrada(s)` com plural certo (`1 quebrada`, `2 quebradas`), `{n} crítica(s)` (idem), `{n} em atenção`, `{n} sem inspeção recente`; nada disso → `em bom estado`.

## Testes (`HangarDecisionTests`, com valores esperados completos)
1. `AviaoNovo_TudoConhecido_PodeVoarSemItens`.
2. `SoIncertezaExternaNaoCritica_ComRessalvas_MainEhWalkaround` (custo 0).
3. `IncertezaInternaNaoCritica_PodeVoar_ItemPodeEsperar_SemMain`; a mesma peça crítica → ressalvas.
4. `PaneNoGo_NaoPodeVoar_MainEhReparar`; com 2 bloqueios, `Reason` no plural certo.
5. `PecaQuebradaLigadaAPane_NaoDuplica`.
6. `SeguroVencido_NaoPodeVoar` mesmo com todo o resto em ordem.
7. `AnualVencidaEPecasInternasIncertas_UmItemSo` com os dois textos no `Detail` e prioridade Blocks.
8. `OleoVencido_NaoImpedeOVoo`; `Ignicao_Turbina_NaoAparece`.
9. `Ordem_BloqueioRecomendadoPodeEsperar` com um caso de cada rank.
10. `ModoClassico_SaudeBaixaViraReparo` (15, 30 e 45).
11. `PerdaTotal_SemItens`.
12. `NuncaRevelaSaudeOculta`: peça `Uncertain` gera só contagem; nenhum `Title`/`Detail` traz o nome dela nem `%`.
13. `VereditoBateComODespacho`: para interdição, peça quebrada que bloqueia e avião em ordem, `CannotFly` ⇔ `FlightDispatchCheck.Evaluate(...) != null` (seguro ativo e sem panes).
Atualize os testes dos textos trocados; não apague nenhum.

---

# HANGAR-UX-2 — ViewModels e coluna central

## Arquivos
- `UI/ViewModels/PilotAircraftWrapper.cs`, `UI/ViewModels/HangarViewModel.cs`, `UI/ViewModels/HangarZoneViewModel.cs`, novo `UI/ViewModels/HangarActionRowViewModel.cs`, `UI/Views/HangarView.xaml` (**só** a coluna central, `Grid.Column="2"`), `UI/Views/HangarView.xaml.cs`, `UI/Views/Controls/HangarZonePanel.xaml(.cs)`, `UI/Views/DebugOverlayWindow.xaml` (só o binding da linha 1142).

## ViewModels
1. `HangarActionRowViewModel(HangarActionItem item, DifficultyEconomy economy)`: `Item`, `Title`, `Detail`, `Tooltip`, `PriorityLabel` (`Impede o voo` / `Recomendado` / `Pode esperar`), `PriorityBrush` (`HangarPalette.Red` / `Amber` / `Secondary`), `ButtonText` = `{ButtonLabel} · {preço:C0}`, ou `{ButtonLabel} · grátis` para `Walkaround`.
2. `PilotAircraftWrapper`:
   - `HangarDecision Decision` guardada em campo e refeita por `RebuildDecision()`, chamado no fim de `UpdateReplacementPlans` (nos dois caminhos), em `SetOpenDefects`, em `Refresh`, no setter de `CareerClock` e em `OnSelectedPlanIdChanged`. Leitura antes da primeira montagem monta na hora (nunca `null`).
   - Entrada: peças = `Components.SelectMany(c => c.Parts)` (`Row.Display.State`, `SourceInspectionKind`, `IsCritical` pelos `ComponentKind` com `Critical` no catálogo, como em `RecalculateTopBoxes`; custo = plano de troca da peça sozinha, o mesmo do `ReplaceText` — guarde o custo no `PartRowViewModel` em vez de replanejar); panes = `OpenDefects` com `DefectText.Friendly`, `DefectText.Technical` (Tooltip), `DefectText.IsInspectionOnly`, `DefectPartLink.LinkedBrokenParts` e `DefectRowRepairCost`; componentes só sem peças (`Range.Mid`, `CanRepair`, `RepairCost`); seguro = `IsInsured` e `SelectedPlanPremium`; perda total = `AircraftStatusEvaluator.IsDestroyed(_allApplicableComponents)`.
   - `StatusText` = `Decision.Title`, `StatusBadgeText` = `Decision.ShortTitle`, `StatusDetail` = `Decision.Reason`, `StatusBrush` = Green / Amber / Red / Red, `IsCrashed` = `Verdict == Destroyed`, `CertaintyText`.
   - `Actions` (todas), `VisibleActions` (4 primeiras, ou todas com `ShowAllActions`), `HasActions`, `HasMoreActions`, `ToggleActionsText` (`Mostrar mais {n}` / `Mostrar menos`), `ToggleActionsCommand`, `MainAction`, `HasMainAction`.
   - `ShowTopRepairAllButton` = `HasRepairs` e 2 ou mais ações `RepairDefect`/`ReplacePart`/`RepairComponent`.
   - `PartsLine` = `CertaintyText` + ` · ` + `LatestCheckText` (sem peças: vazio).
3. `HangarViewModel`:
   - `RunActionCommand(HangarActionRowViewModel?)`: chama o fluxo que já existe para cada `Kind` (`RepairDefectsAsync`, `ReplacePart` com a linha da peça, `RepairComponent` com a linha do componente, `Walkaround`, `Perform50hInspection`, `Perform100hInspection`, `Perform500hInspection`, `PerformOverhaul`, `BuyInsurance`). Nenhum fluxo novo de cobrança.
   - `RunInspectionCommand(HangarInspectionKind)`: walkaround, óleo ou anual. Substitui `InspectPartCommand` (remova-o).
   - `ReadyCountText` = aviões com veredito `CanFly` ou `CanFlyWithRemarks`; `MaintenanceCountText` = os demais.
   - Trocar de avião volta `ShowAllActions` a falso; recarregar a frota depois de um serviço mantém a zona aberta (já funciona: não quebre).
4. `HangarZoneViewModel`: `StateSummaryText` (`HangarZoneSummary.CountsLabel`; no clássico `{n} em atenção` ou `em bom estado`) e `InspectionServices`: um item por `SourceInspectionKind` entre as peças `Uncertain` da zona, com `Kind`, `ButtonText` = `{ServiceName} · {preço ou grátis}` e `Detail` = `Mostra {n} {peça|peças} desta área; verifica {ServiceReach}.`

## Coluna central, de cima para baixo
1. **Cartão de decisão** (borda esquerda de 3 na cor `StatusBrush`):
   - Linha 1: matrícula (pílula), modelo, `Pátio {ICAO}`; à direita `Translado` e o botão de despacho (`Usar no despacho` / `✓ No despacho`), ambos `HgSecondary` quando há `MainAction`; sem `MainAction`, o de despacho é `HgPrimary`.
   - Linha 2: `StatusText` (`FontSection`, negrito, `StatusBrush`) e, abaixo, `StatusDetail` (`FontBody`, `HgText`, quebra de linha). À direita, `MainAction.ButtonText` em `HgPrimary` (some sem `MainAction`; é o único botão ciano cheio do cartão). Em coluna estreita o botão desce para a linha de baixo em vez de cortar (use `WrapPanel` ou `DockPanel` com largura mínima; texto nunca cortado a 420 px de coluna).
   - Linha 3: `PartsLine` (`FontCaption`, `HgText2`).
   - `Ficha técnica` recolhida por padrão (`ToggleButton` simples com ▸/▾): célula, classe do motor, pousos, passageiros, cruzeiro, alcance, peso máximo de decolagem, cabine. Por extenso, sem siglas.
   - Saem: a faixa de status antiga, o selo de aeronavegabilidade e o cartão vermelho de panes.
2. **Cartão "O que fazer"**: título e, à direita, `RepairAllText` (`HgSecondary`, só com `ShowTopRepairAllButton`). Linhas de `VisibleActions`: `PriorityLabel` na cor, `Title` (`FontBody`, seminegrito), `Detail` (`FontCaption`, `HgText2`, quebra), botão `HgSecondary` com `ButtonText`; `Tooltip` na linha. `ToggleActionsText` embaixo, se `HasMoreActions`. Sem ações: `Nada pendente.` com o check verde.
3. **Diagrama (52\*) e painel ao lado (48\*)**, como hoje. Sem zona escolhida, o painel mostra **"Áreas do avião"**: uma linha clicável por zona (ponto na cor `Brush`, `Name`, `StateSummaryText`), com o mesmo `SelectZoneCommand`. Com zona: `HangarZonePanel`, com o botão de voltar `‹ Áreas` (dica `Voltar às áreas (Esc)`).
4. **Faixa "Revisões"**, sempre visível, abaixo do diagrama: título com a dica `1 h de voo no jogo equivale a 4 h reais de desgaste.` e, à direita, `Walkaround · grátis`. Embaixo, `UniformGrid Rows="1"` com 4 blocos clicáveis (`HgMaintenanceBarTile`): óleo, anual, ignição (some em turbina) e retífica: `Title`, `ValueText` na cor do selo, preço e a barra. Mantenha `Tag` e `MouseEnter`/`MouseLeave` (destaque no diagrama), `IsEnabled="{Binding CanService}"` e, na dica, os rótulos longos de hoje (com a hora da vida real) mais `Verifica: {ServiceReach}.`

## `HangarZonePanel`
- No topo da lista, um bloco por `InspectionServices`: `Detail` e botão `ButtonText` (`ZpInspectButton`, `RunInspectionCommand` com o `Kind`).
- Linha de peça não inspecionada: **sem botão "Inspecionar"**; o botão `Trocar` das demais não muda (inclusive "Inspeção antiga").
- `LifeNote` com dica: `Passou ou está perto da vida recomendada. É um aviso: não impede o voo; o risco de pane vem do estado da peça.`
- `DiagramOrReviews_SizeChanged` passa a usar o painel de áreas no lugar de `ReviewsPanel`.

## Critérios de aceite
1. Nenhum texto da coluna central tem AOG, FOB, TTAF, MRO, TBO, NO-GO, DIFERIDA ou "vida real" fora de dica.
2. Nunca aparecem dois status diferentes para o mesmo avião.
3. A tela não mostra `Health` real de peça não inspecionada.
4. Sem erro de binding novo no `Output`; nomes de `AutomationProperties` nos botões só com ícone.
5. Esc fecha a zona, como hoje.

---

# HANGAR-UX-3 — colunas laterais e limpeza

## Coluna esquerda (frota)
- Colunas da tela: `24* | 12 | 50* | 12 | 26*`, `MinWidth` 230, 400 e 250.
- Chips: `PODEM VOAR`, `PARADAS`, `SALDO`. Cartão do avião: selo com `StatusBadgeText`; `TTAF` → `Célula`; `FOB` → `Combustível`. Botão do rodapé: `+ Comprar aeronave (Mercado)`.

## Coluna direita
- **Combustível** (sempre aberto): título `Combustível`; `TANQUE PRINCIPAL (TOTAL)` → `Nos tanques`. Controles, cálculos e comandos não mudam.
- **Seguro**: cabeçalho clicável (▸/▾, nome do plano atual e `InsuranceStatusText`); recolhido mostra só isso e `InsuranceExpiryText`; aberto, o conteúdo de hoje (valor segurado, 3 planos, botão).
- **Custo por hora**: cartão próprio, recolhível; recolhido mostra `DocTotalPerHourText`; aberto, combustível, retífica e seguro por mês. Sem a sigla DOC.
- `HangarViewModel.IsInsuranceExpanded` (falso) e `IsCostsExpanded` (falso), só em memória. Ao escolher um avião sem seguro ativo, `IsInsuranceExpanded` vira verdadeiro; com seguro ativo, mantém o que o usuário deixou.
- **Cabine**: não muda (só o título sem caixa alta).
- Títulos de cartão em caixa normal, não alta. Perda total e hangar vazio: não mudam.

## Limpeza (confirme com `grep` que não há mais uso, na UI, no HUD e nos testes)
- `PilotAircraftWrapper`: `AirworthinessText`, `ConditionText`, `AirworthinessMid`, `AirworthinessBrush`, `PartsAirworthiness*`, `UninspectedPartsHint*`, `DefectsPanelTitle`, `DefectRows`, `StatusLevel`, `Status`. `PartsConditionSummaryText` **fica** (HUD).
- `DefectRowViewModel`, `HangarPalette.ForStatus`, `DefectText.DefectsPanelTitle`, `PartInspectionScope.RequiredInspectionLabel` e `SourceTooltip`, com os testes deles.
- `AircraftStatusEvaluator.Evaluate`, `AircraftStatus` e `AircraftStatusLevel` (o `IsDestroyed` **fica**); os casos de `MaintenanceTests` que o testavam já estão em `HangarDecisionTests`: confira caso a caso antes de apagar e diga no relatório qual substitui qual.
- Atualize `docs/sistemas/manutencao-hangar.md`: textos e nomes que mudaram.

---

# Aceite comum às três tarefas
1. `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100 % (saída filtrada).
2. `missions_golden.json` igual. Não rode `career-stab`.
3. Relatório `docs/reviews/<ID>-relatorio.md` declara: não testado no app nem no MSFS.
4. `docs/CHANGELOG.md`: uma entrada no fim (`## AAAA-MM-DD - Título (<ID>) (Gemini)`).
5. Um commit por tarefa: `feat(hangar): descrição (<ID>)`. Sem `--amend`.
