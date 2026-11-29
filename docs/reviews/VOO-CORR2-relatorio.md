# VOO-CORR2 — Oficina agrupada, TGL 1–3 e textos de panes de inspeção

**Branch:** fix/voo-corr2 · **Commit:** `fix(hangar): agrupa a oficina, TGL 1-3 e textos de inspeção (VOO-CORR2)` · **Data:** 2026-11-29

## Plano (antes de codar)
- Criar `HangarComponentGroups` em `Domain/Parts` definindo os 5 grupos da oficina e ajustar `ComponentRowViewModel`, `PilotAircraftWrapper` e `HangarView.xaml` para agrupar somente no modo com peças (`PartComponentBridge.HasParts`), mantendo todos os `AircraftComponent` em `Summary`/`Status`, preservando o `ComponentKind` individual de cada peça para aeronavegabilidade/escopo de inspeção e mantendo o modo clássico inalterado.
- Reduzir `tgl_circuit` em `MissionBoardCore` para `1..3` com singular/plural correto, ajustar a chave `circuito_tgl` em `mission_texts.json` e auditar a regeneração de `missions_golden.json`.
- Corrigir `InspectionDefectPolicy.Title`, implementar `DefectText.CleanTitle` e a classificação "só inspeção" em `DefectText`, adicionar backing field `_title` em `AircraftDefect.Title`, preencher `description` em `brake_high_energy_antiskid` (`wear_rules.json`), atualizar `AirworthinessText`/brush/ícone quando houver panes NO-GO/interdição e adaptar `DefectRowViewModel`, `PilotAircraftWrapper` e `HangarViewModel` para Inspecionar vs Reparar.
- Escrever os testes solicitados + persistência EF Core SQLite em `AircraftDefect`, rodar `dotnet build` e `dotnet test` na solução inteira e atualizar documentação.

## O que foi feito
- `src/FlightCareer.Domain/Parts/HangarComponentGroups.cs`: criado record `HangarComponentGroup` e catálogo ordenado com os 5 grupos (`Engine`, `HotSection`, `Electrical`, `LandingGear`, `Airframe`) + `ForKind`.
- `src/FlightCareer.Domain/Parts/InspectionDefectPolicy.cs`: `Title` não prefixa `"Inspeção: "` quando a descrição já começa com `"Inspeção"` (ignore case) e usa `"Inspeção pendente após uma ocorrência"` quando vazia.
- `src/FlightCareer.Domain/Services/DefectText.cs`: adicionados `CleanTitle` (remove `"Inspeção: "` duplicado e troca códigos `*_INSPECTION`, com texto específico para `HIGH_ENERGY_BRAKING_INSPECTION`) e helpers `IsInspectionOnly`, `AllInspectionOnly`, `ActionButtonLabel` e `AllActionButtonLabel`.
- `src/FlightCareer.Domain/Entities/AircraftDefect.cs`: `Title` passou a usar campo de apoio `_title` retornando `DefectText.CleanTitle(_title, Code)` no getter.
- `src/FlightCareer.Application/Services/MissionBoardCore.cs`: `tgl_circuit` alterado para `random.Next(1, 4)`, título `"Circuito de Tráfego ({tglCount} TGL)"` e descrição com singular/plural.
- `src/FlightCareer.Infrastructure/Data/mission_texts.json`: chave `circuito_tgl` atualizada para `{tgl} TGL` e `{tgl} toque(s) e arremetida(s)`.
- `src/FlightCareer.Infrastructure/Data/wear_rules.json`: adicionada `description` `"Inspeção de freios, rodas e pneus após frenagem de alta energia"` nas duas inspeções de `brake_high_energy_antiskid`.
- `src/FlightCareer.UI/ViewModels/ComponentRowViewModel.cs`: suporte a lista de `Components`/`Definitions`/`Kinds`, overrides de nome/serviço, `IsCritical` por qualquer kind do grupo, `LifeText`/`LifeBrush` unindo `GroupLifeInfo` com `\n` e expondo `PartRowViewModel.ComponentKind`.
- `src/FlightCareer.UI/ViewModels/DefectRowViewModel.cs`: construtor recebe `installedParts` opcional e usa `DefectText.ActionButtonLabel` (`Inspecionar` vs `Reparar`).
- `src/FlightCareer.UI/ViewModels/PilotAircraftWrapper.cs`: agrupa `Components` via `HangarComponentGroups` quando `HasParts`, preserva `_allApplicableComponents` para `Summary`/`Status`, calcula aeronavegabilidade por `ComponentKind` próprio da peça, retorna `"Interditada"` + vermelho + `HangarIcons.Broken` em `AirworthinessText`/`Brush`/`Icon` quando houver panes NO-GO ou interdição/destruição (notificado em `SetOpenDefects`), atualiza `SetFlaggedParts` e `UpdateReplacementPlans` por união dos kinds do grupo mantendo o kind próprio da peça em `PartRowViewModel`, e ajusta `StatusDetail` e `RepairAllDefectsText` para inspeções.
- `src/FlightCareer.UI/ViewModels/HangarViewModel.cs`: `RepairDefectsAsync` usa `"Fazer inspeção"`/`"Fazer inspeções"`, `"Inspeção concluída."`/`"Inspeções concluídas."` e `"INSPEÇÃO: ..."` quando todas as panes selecionadas forem apenas inspeção.
- `src/FlightCareer.UI/Views/HangarView.xaml`: removido `Orientation="Horizontal"` e adicionado `TextWrapping="Wrap"` no `TextBlock` de `LifeText` (modo com peças) para quebra limpa em múltiplas linhas.
- Testes e snapshot:
  - `src/FlightCareer.Tests/Parts/HangarComponentGroupsTests.cs` (novo)
  - `src/FlightCareer.Tests/Missions/MissionGeneratorLocalTests.cs` (`MissionBoard_CircuitoTgl_Entre1e3`)
  - `src/FlightCareer.Tests/Parts/InspectionDefectPolicyTests.cs` (`InspectionDefectPolicy_Title_SemRepetirNemCodigo` + atualização de `Title_WithEmptyDescription_FallsBackToGenericPhraseWithoutCode`)
  - `src/FlightCareer.Tests/Components/DefectTextTests.cs` (`DefectText_CleanTitle_CorrigeRegistrosAntigos` e `DefectText_SoInspecao_ClassificaBotao`)
  - `src/FlightCareer.Tests/Components/ComponentPersistenceTests.cs` (asserção de `Title` limpo em `AircraftDefect` persistido via SQLite/EF Core)
  - `src/FlightCareer.Tests/Missions/Golden/missions_golden.json`: alterados **exclusivamente** os 10 registros com `"Subtype": "circuito_tgl"` (`SBRP`, `SBJR`, `SBMT`, 4× `SDCO`, `SBSJ`, `SBFI`, `SSKW`), mudando apenas `RequiredTouchAndGoes` (de 3–6 para 1–3), `DistanceNm` (`4 × TGL`, de 12–24 para 4–12), `Title` (de `N TGLs` para `N TGL`) e `Reward` proporcional à nova distância.
- Documentação: atualizados `docs/sistemas/manutencao-hangar.md`, `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 % — verificado após última edição de código (0 erros, 0 avisos, 1.396/1.396 aprovados).
- [x] `missions_golden.json` mudou apenas em contratos `circuito_tgl` — verificado via `git diff`, exatamente os 10 contratos `circuito_tgl` alterados nos campos `Reward`, `DistanceNm`, `Title` e `RequiredTouchAndGoes`.
- [x] Relatório declara que a tela não foi testada visualmente nem no MSFS — declarado abaixo.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/manutencao-hangar.md` / `missoes-quadro.md` atualizados — verificado.
- [x] Commit único `fix(hangar): agrupa a oficina, TGL 1-3 e textos de inspeção (VOO-CORR2)` na branch `fix/voo-corr2`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos (`Build succeeded.`).
- `dotnet test src/FlightCareer.Tests`: 1.396 aprovados, 0 falhas, 0 pulados (novos/atualizados: `HangarComponentGroups_CadaKind_EmExatamenteUmGrupo`, `HangarComponentGroups_Agrupamento_MotorEletricaTrem`, `MissionBoard_CircuitoTgl_Entre1e3`, `InspectionDefectPolicy_Title_SemRepetirNemCodigo`, `Title_WithEmptyDescription_FallsBackToGenericPhraseWithoutCode`, `DefectText_CleanTitle_CorrigeRegistrosAntigos`, `DefectText_SoInspecao_ClassificaBotao`, além de persistência EF Core em `Banco_antigo_recebe_tabela_de_panes_persistentes_com_o_mesmo_mapeamento_do_EF`).

## Não testado
- A tela do Hangar (`HangarView.xaml` / `HangarViewModel` / `PilotAircraftWrapper`) **não foi testada visualmente** (layout dos cards agrupados, quebra de `LifeText` com `\n`, rótulos dos botões e diálogos em tempo de execução).
- O comportamento completo **não foi testado no MSFS** (geração de inspeções em voo e resolução após retorno à oficina).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante.
- Decisão de detalhe: no getter de `PilotAircraftWrapper.AirworthinessText` / `AirworthinessBrush`, a verificação `IsAirworthinessInterdicted` (`HasGroundingDefects || Status.Level is AircraftStatusLevel.Interdicted or AircraftStatusLevel.Destroyed`) foi colocada antes do ramo `HasPartsDriven` / clássico para garantir consistência nos dois modos quando há pane NO-GO ou interdição/destruição.
