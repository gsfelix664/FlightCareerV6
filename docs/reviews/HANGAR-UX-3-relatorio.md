# HANGAR-UX-3 — Colunas laterais, responsividade e limpeza do Hangar

**Branch:** feat/hangar-ux · **Commit:** (preenchido na resposta final; não editado após commit) · **Data:** 2026-12-23

## Plano (antes de codar)
- Remover símbolos legados no Domain (`DefectText.DefectsPanelTitle`, `PartInspectionScope.RequiredInspectionLabel`/`SourceTooltip`, `AircraftStatusLevel`, `AircraftStatus` e `AircraftStatusEvaluator.Evaluate`, mantendo `IsDestroyed`) e ajustar os testes (`DefectTextTests`, `PartHangarViewTests` e `MaintenanceTests`, adicionando teste direto para `IsDestroyed`).
- Excluir `DefectRowViewModel.cs`, remover `HangarPalette.ForStatus`, `PartRowViewModel.RequiredInspectionText` e propriedades legadas de `PilotAircraftWrapper` (mantendo `PartsConditionSummaryText` usada no HUD). Atualizar textos de `ConfigurationDisplayText` (`passageiros`), `RefuelDeltaLabel` (`Nada a abastecer` / `Abastecer +n gal (+n lb)`) e `InsuranceStatusText` (`Ativo, {n} dia(s)` / `Vencido`).
- Adicionar `IsInsuranceExpanded` e `IsCostsExpanded` (padrão `false`, em memória) em `HangarViewModel.cs`, abrindo `IsInsuranceExpanded` ao selecionar avião sem seguro ativo.
- Tornar responsivas as linhas de peça em `HangarZonePanel.xaml(.cs)` (botão desce se o nome tiver menos de 160 px livres).
- Atualizar `HangarView.xaml(.cs)` para colunas `24* | 12 | 50* | 12 | 26*` (`MinWidth` 230/400/250), refazer colunas esquerda e direita (incluindo acréscimos de não sobreposição do revisor) e aplicar na coluna central apenas as correções A (empilhar diagrama e áreas/zona abaixo de 700 px) e C (2 colunas em `Revisões` abaixo de 560 px e `NoWrap` no `ValueText`).

## O que foi feito
- `src/FlightCareer.Domain/Services/DefectText.cs`: removidas as duas sobrecargas de `DefectsPanelTitle` (mantido `ClassifyDefects`, usado por `ServiceAllLabel`).
- `src/FlightCareer.Domain/Parts/PartInspectionScope.cs`: removidos `RequiredInspectionLabel` e `SourceTooltip` (mantidos `ServiceName` e `ServiceReach`).
- `src/FlightCareer.Domain/Components/ComponentMaintenance.cs`: removidos `AircraftStatusLevel`, `AircraftStatus` e `AircraftStatusEvaluator.Evaluate`; mantido `AircraftStatusEvaluator.IsDestroyed`.
- `src/FlightCareer.Tests/Components/DefectTextTests.cs`: removido `DefectText_DefectsPanelTitle_TresCasos`.
- `src/FlightCareer.Tests/Parts/PartHangarViewTests.cs`: removidas asserções de `RequiredInspectionLabel` e `SourceTooltip`.
- `src/FlightCareer.Tests/Components/MaintenanceTests.cs`: removidos `Fresh()`, `Status_pronta_atencao_risco_interditada_e_perda_total`, `Status_avisa_manutencao_proxima` e `Status_usa_a_faixa_exibida_e_nao_revela_o_valor_real`; adicionado `IsDestroyed_so_quando_motor_e_celula_zerados`.
- `src/FlightCareer.UI/ViewModels/DefectRowViewModel.cs`: arquivo removido.
- `src/FlightCareer.UI/ViewModels/ComponentRowViewModel.cs`: removidos `HangarPalette.ForStatus` e `PartRowViewModel.RequiredInspectionText`.
- `src/FlightCareer.UI/ViewModels/PilotAircraftWrapper.cs`: removidos `Summary`, `IsAirworthinessInterdicted`, `AirworthinessText`, `ConditionText`, `AirworthinessMid`, `AirworthinessBrush`, `_partsAirworthinessState`, `PartsAirworthinessState`, `PartsAirworthinessIconGeometry`, `PartsAirworthinessBrush`, `_uninspectedCount`, `UninspectedPartsHint`, `UninspectedPartsHintBrush`, `Status`, `StatusLevel`, `DefectRows` e `DefectsPanelTitle` (e notificações correspondentes); mantidos `PartsConditionSummaryText` e `LatestCheckText`. Textos atualizados: `ConfigurationDisplayText` (`passageiros`), `RefuelDeltaLabel` (`Abastecer +n gal (+n lb)` / `Nada a abastecer`) e `InsuranceStatusText` (`Ativo, {n} dia(s)` / `Vencido`).
- `src/FlightCareer.UI/ViewModels/HangarViewModel.cs`: adicionadas `IsInsuranceExpanded` e `IsCostsExpanded` (padrão `false`, em memória); `OnSelectedAircraftChanged` define `IsInsuranceExpanded = true` se `!value.IsInsured`.
- `src/FlightCareer.UI/Views/Controls/HangarZonePanel.xaml(.cs)`: nos 3 templates de linha de peça/componente (`ProblemSections`, `GoodParts`, `ClassicRows`), adicionadas 2 linhas ao `Grid` e handler `PartRowGrid_SizeChanged` que move o botão para baixo do texto quando a largura livre do nome é `< 160 px` (guardando estado em `grid.Tag` para evitar laço de layout).
- `src/FlightCareer.UI/Views/HangarView.xaml(.cs)`:
  - Grade principal em `24* | 12 | 50* | 12 | 26*` (`MinWidth` 230, 400, 250).
  - Coluna esquerda: cabeçalho empilhado (`Frota ({n})` e `CareerDateText` na linha abaixo), chips `PODEM VOAR`, `PARADAS` e `SALDO` com `FleetChipsGrid_SizeChanged` (2 linhas abaixo de 228 px úteis para não cortar a 230 px), selo `StatusBadgeText`, `Célula`, `Combustível` e botão `+ Comprar aeronave (Mercado)`.
  - Coluna central (apenas A e C): `DiagramAreasGrid_SizeChanged` empilha diagrama (`MaxWidth="420"`) e `AreasPanel`/`ZonePanel` abaixo de 700 px úteis (com `AreasColumns = 2` e `ZonePanel.Height = 420`); `ReviewsUniformGrid_SizeChanged` alterna para 2 colunas abaixo de 560 px úteis; `TextWrapping="NoWrap"` nos 4 `ValueText` de revisão; `DecisionMainGrid_SizeChanged` também protegido por `_isDecisionStacked`.
  - Coluna direita: cartões em caixa normal (`Combustível` sempre aberto com `Nos tanques`, `Planejado / máx.` e custo/botão empilhados; `Seguro` recolhível com cabeçalho `*`/`Auto` e planos em `*`/`Auto` sem sobreposição; `Custo por hora` recolhível em cartão próprio sem sigla DOC; `Configuração da cabine` empilhada sem sobreposição).
- `docs/sistemas/manutencao-hangar.md`: atualizado para refletir `HANGAR-UX-1/2/3`.
- `docs/CHANGELOG.md`: entrada `HANGAR-UX-3` adicionada ao fim.

## Substituição dos testes de `MaintenanceTests`
| Teste removido em `MaintenanceTests` | Cobertura equivalente |
|---|---|
| `Status_pronta_atencao_risco_interditada_e_perda_total` — Ready | `HangarDecisionTests.AviaoNovo_TudoConhecido_PodeVoarSemItens` |
| `Status_pronta_atencao_risco_interditada_e_perda_total` — Attention (sem `%`) | `HangarDecisionTests.ModoClassico_SaudeBaixaViraReparo` (saúde 30) |
| `Status_pronta_atencao_risco_interditada_e_perda_total` — FailureRisk (sem `%`) | `HangarDecisionTests.ModoClassico_SaudeBaixaViraReparo` (saúde 15) |
| `Status_pronta_atencao_risco_interditada_e_perda_total` — Interdicted | `HangarDecisionTests.AnualVencidaEPecasInternasIncertas_UmItemSo` e `VereditoBateComODespacho` |
| `Status_pronta_atencao_risco_interditada_e_perda_total` — Destroyed | `HangarDecisionTests.PerdaTotal_SemItens` e `MaintenanceTests.IsDestroyed_so_quando_motor_e_celula_zerados` |
| `Status_avisa_manutencao_proxima` (óleo em 1,0 h) | `HangarDecisionTests.Ordem_BloqueioRecomendadoPodeEsperar` (óleo em 0,5 h → `CanWait`, `Troca de óleo perto do prazo`) |
| `Status_usa_a_faixa_exibida_e_nao_revela_o_valor_real` | `HangarDecisionTests.NuncaRevelaSaudeOculta` e `IncertezaInternaNaoCritica_PodeVoar_ItemPodeEsperar_SemMain` |

## Critérios de aceite
- [x] Colunas laterais conforme spec e acréscimos 1–6 do revisor — `HangarView.xaml(.cs)` e `PilotAircraftWrapper.cs`.
- [x] Correções A, B e C aplicadas sem alterar o restante da coluna central — `HangarView.xaml(.cs)` e `HangarZonePanel.xaml(.cs)`.
- [x] Limpeza completa confirmada por busca em `src/` — 0 ocorrências de `AirworthinessText`, `AirworthinessMid`, `AirworthinessBrush`, `PartsAirworthiness`, `UninspectedPartsHint`, `DefectsPanelTitle`, `DefectRows`, `DefectRowViewModel`, `ForStatus`, `RequiredInspectionLabel`, `RequiredInspectionText`, `SourceTooltip`, `AircraftStatusEvaluator.Evaluate`, `AircraftStatusLevel`, `AircraftStatus` e `StatusLevel`; 0 ocorrências de `ConditionText` em `FlightCareer.UI` fora de `Market*`/`PlayerAircraftSaleItem`; `PartsConditionSummaryText` e `AircraftStatusEvaluator.IsDestroyed` preservados.
- [x] Sem siglas proibidas nem `FontSize` literal em `HangarView.xaml` — busca retornou 0 ocorrências e `TipografiaTests` passou.
- [x] `HangarDecision.cs`, `MaintenanceBar.cs` e `missions_golden.json` não alterados; `career-stab` não rodado — conferido em `git diff --name-only`.
- [x] `docs/sistemas/manutencao-hangar.md` e `docs/CHANGELOG.md` atualizados.
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100 % aprovados — ver seção abaixo.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s), 91 Warning(s)` (avisos pré-existentes da solução; nenhum erro).
- `dotnet test src/FlightCareer.Tests --no-build --verbosity minimal`: `Passed! - Failed: 0, Passed: 2356, Skipped: 0, Total: 2356, Duration: 1 m 25 s` (4 testes removidos com código morto e 1 novo: `IsDestroyed_so_quando_motor_e_celula_zerados`; inclui `TipografiaTests`, `HangarDecisionTests`, `MaintenanceTests`, `DefectTextTests` e `PartHangarViewTests`).

## Não testado
- Não testado no app nem no MSFS: renderização real nas larguras mínimas (230, 400, 250 px) e na janela padrão (1400 px), ausência de sobreposição/cortes visuais, ausência de laços de layout nos eventos `SizeChanged` em execução, clique nos cabeçalhos recolhíveis (`Seguro` e `Custo por hora`), abertura automática de `Seguro` sem cobertura, HUD (`DebugOverlayWindow`) e ausência de erros de binding no `Output`.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. Os gatilhos de layout usados foram `FleetChipsGrid.ActualWidth < 228`, `DiagramAreasGrid.ActualWidth < 700` e `ReviewsUniformGrid.ActualWidth < 560` (e `< 160` livre para o nome da peça em `HangarZonePanel`). Em `HangarView.xaml`, `DiagramAreasGrid` usa `MinHeight="300"` e mantém `ZonePanel.Height = 420` quando empilhado; os testes de renderização em tela real devem confirmar se algum texto de célula longa no `Fleet` ou nos cartões da direita pede ajuste fino de margem.
