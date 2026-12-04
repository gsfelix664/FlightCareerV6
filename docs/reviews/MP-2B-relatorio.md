# MP-2B — Instrução não divide voo (bloqueia) e panorâmico vai para a fase 2

**Branch:** feat/mp-2b-instrucao · **Commit:** (commit único na branch após este relatório) · **Data:** 2026-12-04

## Plano (antes de codar)
- Adicionar `ExclusiveBlocking` em `MissionDefinition.cs`, marcar `"exclusiveBlocking": true` nos 9 IDs de instrução/cheque/`check_flight` em `mission_catalog.json` e alterar `panoramico` para `"phase": 2` (edição cirúrgica).
- Estender `ManifestRules.cs`: `ManifestIssue.IsBlocking`, `IsExclusiveBlocking`, regra 5 de `CheckLoad` priorizando bloqueantes, `Blocking(...)` e ordenação estável de bloqueantes primeiro em `FormatWarning`.
- Atualizar `MainViewModel.cs` em `AcceptSelectedMissionsAsync` e `StartFlight` para bloquear com `"Voo de Instrução (NO-GO)"` quando houver issue bloqueante, deixando no `YesNo` apenas os avisos não bloqueantes.
- Adicionar os testes em `ManifestRulesTests.cs`, ajustar `MissionPhaseOneFitTests.cs` / `Phase1ContractsTests.cs` (com `Fase1_SemContratoComPassageiroPago`), validar build, testes e `missions_golden.json`, atualizar docs e commitar.

## O que foi feito
- `src/FlightCareer.Domain/Missions/MissionDefinition.cs`: adicionada a propriedade `public bool ExclusiveBlocking { get; set; }`.
- `src/FlightCareer.Infrastructure/Data/mission_catalog.json`: inserido `"exclusiveBlocking": true` logo após `"exclusiveCabin": true` nos 9 IDs (`instrucao_local`, `circuito_tgl`, `navegacao_vfr`, `navegacao_vfr_ida`, `instrucao_ifr`, `adaptacao_noturna`, `cheque`, `instrucao_stol`, `check_flight`) e alterado `"phase": 1` para `"phase": 2` em `panoramico` sem alterar `profiles`.
- `src/FlightCareer.Domain/Missions/ManifestRules.cs`: adicionado `bool IsBlocking = false` em `ManifestIssue`, método `IsExclusiveBlocking`, prioridade para bloqueio na regra 5 de `CheckLoad` (com texto de instrução/cheque e `IsBlocking: true`, preservando o aviso de `ExclusiveCabin` para VIP/aeromédico/paraquedismo), método `Blocking` e ordenação estável em `FormatWarning` (bloqueantes primeiro).
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: nos dois blocos (`AcceptSelectedMissionsAsync` e `StartFlight`), verifica `ManifestRules.Blocking(...)` antes do `YesNo` e bloqueia com `"Voo de Instrução (NO-GO)"`; o `YesNo` lista somente os avisos com `!i.IsBlocking`.
- `src/FlightCareer.Tests/Missions/ManifestRulesTests.cs`: adicionados os 8 testes (`CheckLoad_InstrucaoComCarga_Bloqueia`, `CheckLoad_CheckFlightComPax_Bloqueia`, `CheckLoad_VipComOutro_SoAvisa`, `CheckLegs_NavegacaoVfrComCargaParaEscala_Bloqueia`, `CheckLegs_InstrucaoLocalECargaEmRota_NaoBloqueia`, `Blocking_FiltraSoBloqueantes`, `FormatWarning_BloqueantesPrimeiro`, `Catalogo_ExclusiveBlocking_Exatamente9Ids`).
- `src/FlightCareer.Tests/Missions/MissionPhaseOneFitTests.cs`: `Panoramico_TemPerfilDeUmPassageiroNaFase1` ajustado para `Panoramico_TemPerfilDeUmPassageiro_Fase2` e adicionado `Fase1_SemContratoComPassageiroPago`.
- `src/FlightCareer.Tests/Missions/Phase1ContractsTests.cs`: expectativa de fase de `voo_panoramico` ajustada para `CareerPhase.Phase2_SAE`.
- `docs/plans/fases-carreira.md`, `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: atualizados com a mudança de fase do panorâmico e o bloqueio de instrução/cheque.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100 % aprovados (1.861/1.861: base 1.852 + 9 novos).
- [x] `missions_golden.json`: conferido via execução completa de `dotnet test` (`Gerador_SnapshotEquivalencia_GeraEMantemComportamentoIdentico` passou e o arquivo permaneceu inalterado no git, pois o snapshot não armazena `RequiredPhase` nem `ExclusiveBlocking`).
- [x] `git diff --stat` de `src/FlightCareer.Infrastructure/Data/mission_catalog.json`: `1 file changed, 10 insertions(+), 1 deletion(-)` (9 inserções + 1 linha alterada).
- [x] Documentação atualizada (`docs/CHANGELOG.md`, `docs/plans/fases-carreira.md`, `docs/sistemas/missoes-quadro.md`).
- [x] Commit único `feat(missions): instrução não divide voo e panorâmico na fase 2 (MP-2B)` na branch `feat/mp-2b-instrucao` sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 5 avisos pré-existentes (0 avisos novos).
- `dotnet test src/FlightCareer.Tests`: 1.861 aprovados, 0 falhas, 0 ignorados (novos: `CheckLoad_InstrucaoComCarga_Bloqueia`, `CheckLoad_CheckFlightComPax_Bloqueia`, `CheckLoad_VipComOutro_SoAvisa`, `CheckLegs_NavegacaoVfrComCargaParaEscala_Bloqueia`, `CheckLegs_InstrucaoLocalECargaEmRota_NaoBloqueia`, `Blocking_FiltraSoBloqueantes`, `FormatWarning_BloqueantesPrimeiro`, `Catalogo_ExclusiveBlocking_Exatamente9Ids`, `Fase1_SemContratoComPassageiroPago`; ajustados: `Panoramico_TemPerfilDeUmPassageiro_Fase2`, `Phase1ContractsTests.Generator_ContratosFase1_Aeroclube_GeradosCorretamente`).

## Não testado
- Não testado na tela do app nem no MSFS (bloqueio `MessageBox` no aceite/`StartFlight` e filtro visual da fase 2 no quadro).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida. Em `CheckLegs_NavegacaoVfrComCargaParaEscala_Bloqueia`, `BriefingLegPlanner.Plan` com `[navegacao_vfr, carga]` gera perna 1 (`SDCO -> SNZG`), perna 2 (`SNZG -> SDCO`) e perna 3 (`SDCO -> SNZG`), mantendo `carga` a bordo nas pernas 1 e 2; o teste valida que existe o bloqueio na perna 1 (`SDCO -> SNZG`) e que todas as ocorrências retornadas por `Blocking` têm `IsBlocking == true`.
