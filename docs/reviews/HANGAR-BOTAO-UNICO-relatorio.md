# HANGAR-BOTAO-UNICO — Botão único de reparo e inspeção no Hangar

**Branch:** feat/hangar-botao-unico · **Commit:** `feat(hangar): botão único de reparo e inspeção (HANGAR-BOTAO-UNICO)` · **Data:** 2026-12-03

## Plano (antes de codar)
- Substituir `DefectText.AllActionButtonLabel` por `DefectText.ServiceAllLabel` (cobrindo só inspeções, só panes, panes+inspeções, combinação com peças/componentes, só peças, só componentes e nada a reparar) e adicionar `DefectText.DefectsPanelTitle` (`INSPEÇÕES PENDENTES`, `PANES EM ABERTO`, `PANES E INSPEÇÕES`).
- Atualizar `PilotAircraftWrapper` removendo `DefectsRepairTotal` e `RepairAllDefectsText`, expondo `DefectsPanelTitle`, `ShowTopRepairAllButton`, `RepairAllLabel`, `HasExtraPartsToReplace`, corrigindo `TotalRepairCost` (no ramo legado inclui panes abertas sem contar duas vezes; no ramo com peças usa o mesmo cálculo unificado do diálogo) e garantindo `HasRepairs` verdadeiro quando há pane aberta mesmo com custo zero.
- Atualizar `HangarView.xaml` para usar um único botão (`RepairAllCommand` / `RepairAllText`), ocultando o botão do topo quando há panes abertas ou nada a reparar, mantendo `HgDanger` no painel com título dinâmico (`DefectsPanelTitle`) e texto de ajuda curto.
- Remover `RepairAllDefectsCommand` de `HangarViewModel.cs` e adaptar `RepairAll` (diálogo, transação e mensagem de sucesso coerentes com o conteúdo, corrigindo o ramo legado para incluir panes abertas, `IsResolved` e `RevealInspectedParts`).
- Atualizar e expandir `DefectTextTests.cs`, atualizar `docs/sistemas/manutencao-hangar.md` e `docs/CHANGELOG.md`, e validar `dotnet build` e `dotnet test`.

## O que foi feito
- `src/FlightCareer.Domain/Services/DefectText.cs`: removido `AllActionButtonLabel`; adicionados `ClassifyDefects`, `ServiceAllLabel` (duas sobrecargas) e `DefectsPanelTitle` (duas sobrecargas).
- `src/FlightCareer.UI/ViewModels/PilotAircraftWrapper.cs`: removidos `DefectsRepairTotal` e `RepairAllDefectsText`; adicionados `DefectsPanelTitle`, `HasExtraPartsToReplace`, `RepairAllLabel` e `ShowTopRepairAllButton` (`HasRepairs && !HasOpenDefects`); corrigido `TotalRepairCost` no ramo legado (soma componentes + panes abertas sem duplicação) e unificado o cálculo com peças (`PartReplacementPlanner.Plan` sobre a união deduplicada de peças recomendadas e peças ligadas às panes); atualizado `HasRepairs` (`HasOpenDefects || HasExtraPartsToReplace || TotalRepairCost > 0`) e `RepairAllText`; notificações atualizadas em `SetOpenDefects` e nos dois caminhos de `UpdateReplacementPlans`.
- `src/FlightCareer.UI/Views/HangarView.xaml`: botão do topo ligado a `ShowTopRepairAllButton` (oculto com pane aberta ou sem reparos); painel de panes/inspeções com título `{Binding DefectsPanelTitle}`, texto `"Itens NO-GO impedem o voo; DIFERIDA permite voar."` e botão `HgDanger` ligado a `RepairAllText` / `RepairAllCommand`.
- `src/FlightCareer.UI/ViewModels/HangarViewModel.cs`: removido `RepairAllDefects`; adicionado `BuildServiceAllMeta` para alinhar título do diálogo (igual ao rótulo do botão), descrição da transação, tipo de diálogo e mensagem de sucesso em todos os cenários; corrigido `RepairAll` no ramo legado para incluir panes abertas (lista, custo, `IsResolved`, `RevealInspectedParts`, `getFlaggedCount` e downtime) e no ramo com peças para resolver panes com custo zero e calcular `hasExtraParts` sem duplicação.
- `src/FlightCareer.Tests/Components/DefectTextTests.cs`: atualizadas asserções de `DefectText_SoInspecao_ClassificaBotao` para `ServiceAllLabel` e adicionados `DefectText_ServiceAllLabel_TodasAsCombinacoes` (13 casos) e `DefectText_DefectsPanelTitle_TresCasos`.
- `docs/sistemas/manutencao-hangar.md` e `docs/CHANGELOG.md`: documentado o botão único geral, ocultação condicional, título dinâmico do painel e correção do ramo legado.

## Critérios de aceite
- [x] Build 0 erros — `dotnet build src/FlightCareer.slnx -v q -nologo` encerrou com `BUILD_EXIT=0` (0 erros, 0 avisos novos nos arquivos alterados).
- [x] Testes 100% — `dotnet test src/FlightCareer.Tests` aprovou 1.772 de 1.772 testes (0 falhas, 0 pulados), incluindo `DefectTextTests` e `MissionCatalogEquivalenceTests`.
- [x] Golden igual — `src/FlightCareer.Tests/Missions/Golden/missions_golden.json` não foi alterado e `MissionCatalogEquivalenceTests` passou.
- [x] Escopo e docs — apenas os arquivos da spec alterados; `docs/CHANGELOG.md` (`(HANGAR-BOTAO-UNICO) (Gemini)`) e `docs/sistemas/manutencao-hangar.md` atualizados.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests`: 1.772 aprovados, 0 falhas, 0 pulados (`TEST_EXIT=0`; novos/atualizados em `DefectTextTests`: `DefectText_SoInspecao_ClassificaBotao`, `DefectText_ServiceAllLabel_TodasAsCombinacoes` [13 casos] e `DefectText_DefectsPanelTitle_TresCasos`).

## Não testado
- Não conferido visualmente na tela do app (`HangarView` em execução): visibilidade/posicionamento do botão único no topo e no painel, título dinâmico do painel, diálogos reais de confirmação/sucesso no modo com peças e no modo legado, e comportamento no MSFS.

## Dúvidas e decisões para o revisor
- Nenhuma.
