# HANGAR-UX-1 — Regra de decisão do Hangar (Domain)

**Branch:** feat/hangar-ux · **Commit:** (preenchido no resumo final; não editado após commit) · **Data:** 2026-12-22

## Plano (antes de codar)
- Criar `src/FlightCareer.Domain/Parts/HangarDecision.cs` com o contrato exato da seção `HANGAR-UX-1` da spec (`HangarVerdict`, `HangarActionPriority`, `HangarActionKind`, records de entrada/saída e `HangarDecisionPlanner.Build`).
- Atualizar apenas os textos e helpers de Domain pedidos: `MaintenanceBar.cs`, `PartInspectionFlags.cs` (`LifeNote` em horas), `PartHangarView.cs` (`GroupLifeInfo`), `PartInspectionScope.cs` (`ServiceName`/`ServiceReach`) e `HangarZones.cs` (`HangarZoneSummary.CountsLabel`).
- Não alterar nenhum arquivo em `src/FlightCareer.UI`.
- Criar `src/FlightCareer.Tests/Parts/HangarDecisionTests.cs` cobrindo os 13 cenários obrigatórios (mais casos complementares) e atualizar os testes que fixavam os textos antigos.
- Rodar `dotnet build src/FlightCareer.slnx` e `dotnet test src/FlightCareer.Tests`, atualizar `docs/CHANGELOG.md` e fazer um único commit na branch `feat/hangar-ux`.

## O que foi feito
- `src/FlightCareer.Domain/Parts/HangarDecision.cs`: criado com enums, records e `HangarDecisionPlanner.Build` consolidando panes, peças (evitando duplicidade com panes ligadas), componentes clássicos, revisões (fundindo motivos por serviço e mantendo prioridade/rank do motivo mais grave), seguro, perda total, `CertaintyText`, `Main` e veredito/razões com singular/plural corretos.
- `src/FlightCareer.Domain/Components/MaintenanceBar.cs`: títulos trocados para `Óleo e filtros`, `Inspeção anual`, `Ignição` e `Retífica do motor`; `ValueText` trocado para `faltam {rem} h` (`F1` para óleo/anual/ignição, `F0` para retífica) ou `vencida` quando `<= 0`. `BadgeText`, `Status`, `Fraction` e `IsElapsedBar` preservados (barra de óleo continua crescente).
- `src/FlightCareer.Domain/Parts/PartInspectionFlags.cs`: `LifeNote` de horas atualizado para `{horas:F0} h de voo · limite {vida:F0} (vencido)` / `(faltam {r:F0})` com `CultureInfo.InvariantCulture`. Pousos e calendário preservados.
- `src/FlightCareer.Domain/Parts/PartHangarView.cs`: `GroupLifeInfo` atualizado para `Retífica do motor em {r:F0} h de voo` / `Retífica do motor vencida`, `Troca de óleo em {r:F0} h de voo` / `Troca de óleo vencida` e `Revisão da ignição em {r:F0} h de voo` / `Revisão da ignição vencida`.
- `src/FlightCareer.Domain/Parts/PartInspectionScope.cs`: adicionados `ServiceName` e `ServiceReach`; `RequiredInspectionLabel` e `SourceTooltip` mantidos.
- `src/FlightCareer.Domain/Parts/HangarZones.cs`: adicionado `HangarZoneSummary.CountsLabel` na ordem quebradas → críticas → em atenção → sem inspeção recente, com plurais e fallback `em bom estado`.
- `src/FlightCareer.Tests/Parts/HangarDecisionTests.cs`: criado com os 13 testes da spec mais `LifeNote_EPaneDeInspecao_EOleoComPecaIncerta` (14 testes).
- Testes atualizados sem apagar casos: `MaintenanceBarTests.cs`, `PartInspectionFlagsTests.cs`, `PartDisplayStateTests.cs`, `PartHangarViewTests.cs` (incluindo asserções para `ServiceName`/`ServiceReach`), `PartHealthBandsAndFailuresTests.cs`, `HangarZonesTests.cs` (incluindo `HangarZoneSummary_CountsLabel_OrdemEPlurais`).
- `docs/CHANGELOG.md`: entrada `HANGAR-UX-1` adicionada ao fim.

## Critérios de aceite
- [x] Contrato de `HangarDecision.cs` e regras de prioridade/fusão/veredito conforme spec — conferido em `HangarDecisionTests` (14/14 aprovados).
- [x] Textos em horas do jogo sem "vida real" em `MaintenanceBar`, `LifeNote` e `GroupLifeInfo` — conferido nos testes atualizados.
- [x] Acréscimos `ServiceName`, `ServiceReach` e `CountsLabel` — conferido nos testes.
- [x] `src/FlightCareer.UI` não alterado e continua compilando — conferido com `git diff --name-only -- src/FlightCareer.UI` (vazio) e `dotnet build src/FlightCareer.slnx` (0 erros).
- [x] `missions_golden.json` intacto; `career-stab` não executado — conferido via `git status`.
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100 % aprovados.
- [x] `docs/CHANGELOG.md` atualizado com `## 2026-12-22 - Regra de decisão do Hangar e textos em horas do jogo (HANGAR-UX-1) (Gemini)`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 91 avisos pré-existentes (0 avisos nos arquivos novos ou alterados).
- `dotnet test src/FlightCareer.Tests --no-restore`: `Passed! - Failed: 0, Passed: 2355, Skipped: 0, Total: 2355` (15 testes novos: 14 em `HangarDecisionTests` + `HangarZoneSummary_CountsLabel_OrdemEPlurais`).
- Observação: na primeira execução dos testes, `PerdaTotal_SemItens` falhou porque a peça estava `Broken` (que conta como estado conhecido, logo `Estado de todas as peças conhecido`, e não `0 de 1`). A asserção do teste foi corrigida e a suíte inteira passou na segunda execução.

## Não testado
- Não testado no app nem no MSFS (a UI não foi alterada nesta tarefa; a integração visual fica para HANGAR-UX-2 e HANGAR-UX-3).

## Dúvidas e decisões para o revisor
- `docs/reviews/HANGAR-UX-spec.md` e a atualização de `docs/plans/hangar-ux.md` não estavam na branch `feat/hangar-ux` (HEAD `872970d`), apenas no commit `5b3fc4b` (fora da ancestralidade da branch). A spec foi lida diretamente via `git show 5b3fc4b:docs/reviews/HANGAR-UX-spec.md`, sem trocar de branch nem fazer merge. Recomenda-se incluir `5b3fc4b` antes de executar HANGAR-UX-2 se o executor esperar o arquivo na árvore de trabalho.
- No caso `PerdaTotal_SemItens`, a peça `Broken` foi considerada de estado conhecido em `CertaintyText` ("conhecida = estado diferente de `Uncertain`"). Confirmar se essa leitura bate com o esperado quando a aeronave está em perda total.
