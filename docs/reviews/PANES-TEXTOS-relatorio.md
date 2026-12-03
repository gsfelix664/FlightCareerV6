# PANES-TEXTOS — Textos amigáveis de panes e inspeções

**Branch:** fix/panes-textos · **Commit:** `fix(panes): textos amigáveis de panes e inspeções (PANES-TEXTOS)` · **Data:** 2026-12-03

## Plano (antes de codar)
- Auditar todas as chamadas `Record(` em `src/FlightCareer.UI/Services` e confirmar os 37 códigos `*_INSPECTION` em `wear_rules.json` e a presença da feature `tailwheel` em `cap-4.json`.
- Criar `src/FlightCareer.Domain/Services/InspectionTexts.cs` com os 37 códigos `*_INSPECTION` mapeados para `(Title, Event, AtTouchdown)` em português simples, sem siglas, inglês técnico ou IDs.
- Atualizar `src/FlightCareer.Domain/Services/DefectText.cs` (`CleanTitle`, `Friendly`, `Technical`, `CleanCause`, `CleanDescription`, `TranslatePhase`) para normalizar títulos, frases amigáveis, origem, fase, causa e descrição na exibição (sem alterar gravação no banco).
- Adicionar `"appliesTo": { "none": ["tailwheel"] }` na regra `touchdown_tailstrike` em `src/FlightCareer.Infrastructure/Data/wear_rules.json`.
- Atualizar e expandir `src/FlightCareer.Tests/Components/DefectTextTests.cs` (e o título esperado em `ComponentPersistenceTests.cs`), atualizar `docs/sistemas/panes-persistentes.md` e `docs/CHANGELOG.md`, validar build/testes e commitar em `fix/panes-textos`.

## Auditoria realizada (`Record(` e `CAP-4`)
- **Feature do CAP-4:** confirmado em `src/FlightCareer.Infrastructure/Data/aircraft/cap-4.json` (linhas 7–16) que `CAP-4` **já recebe** `"tailwheel"` em `features`.
- **Chamadas `Record(` em `src/FlightCareer.UI/Services` (10 ocorrências) e tratamento na exibição:**
  1. `FlightMonitor.cs:188` — Inspeções (`insp.DefectCode`, `Origin = Addon`, `Cause = "[Inspeção] {insp.RuleId}"`, `Title = InspectionDefectPolicy.Title(insp)`, `Description = insp.Description`): `CleanTitle` retorna o título de `InspectionTexts`; `Friendly` usa `Event` + momento; `Technical` oculta causa `[Inspeção] ...` e omite `Description` de inspeção conhecida.
  2. `FlightMonitor.cs:492` — Panes do addon (`ComponentFlightSession`, `Origin = Addon`, `Cause = "[{failure.Source}] {failure.Title}"` com títulos em MAIÚSCULAS como `EXCEDÊNCIA: ...` ou `PANE: ...`, `Title = failure.Title`, `Description = failure.Description`): `Technical` remove `[Fonte]` e omite causas sem letras minúsculas ou com identificadores em maiúsculas/SimVars; descrições seguem exibidas limpas.
  3. `PersistentFailureService.cs:425` (`EngineFailure`, `Origin = Native`, `Cause = "ENG FAILED:1 passou de 0 para 1 (falha do simulador)"`, `Description = "O simulador reportou o motor #1 como falhado."`): `Technical` detecta SimVar/palavras em maiúsculas (`ENG FAILED:1`), omite a causa e mantém a descrição em português.
  4. `PersistentFailureService.cs:432` (`EngineFire`, `Origin = Native`, `Cause = "ENG ON FIRE:1 ativo"`, `Description = "Fogo no motor reportado pelo simulador."`): `Technical` omite a causa (`ENG ON FIRE:1`) e mantém a descrição.
  5. `PersistentFailureService.cs:439` (`EngineDamage`, `Origin = Native`, `Cause = "GENERAL ENG DAMAGE PERCENT passou do limite de dano"`, `Description = "Dano interno de motor acumulado no simulador."`): `Technical` omite a causa (`GENERAL ENG DAMAGE PERCENT`) e mantém a descrição.
  6. `PersistentFailureService.cs:444` (`FlapDamage`, `Origin = Native`, `Cause = "FLAP DAMAGE BY SPEED (flaps estendidos acima da velocidade)"`, `Description = "O dano de flap do simulador não degrada a aerodinâmica: o addon trava os flaps na posição do dano."`): `Technical` omite a causa (`FLAP DAMAGE BY SPEED`) e mantém a descrição.
  7. `PersistentFailureService.cs:449` (`GearDamage`, `Origin = Native`, `Cause = "GEAR DAMAGE BY SPEED (trem estendido acima da velocidade)"`, `Description = "Trem de pouso danificado por excesso de velocidade."`): `Technical` omite a causa (`GEAR DAMAGE BY SPEED`) e mantém a descrição.
  8. `PersistentFailureService.cs:455` (`BrakesWorn`, `Origin = Native`, `Cause = "BRAKE WEIGHT REMAINING abaixo do limite de serviço"`, `Description = "Pastilhas de freio abaixo do limite de serviço."`): `Technical` omite a causa (`BRAKE WEIGHT REMAINING`) e mantém a descrição.
  9. `PersistentFailureService.cs:499` (wear and tear nativo, `Origin = Native`, `Cause = NativeWearFailureMap.CauseFor(e.ComponentId, e.NativeName)` = `"WEAR AND TEAR IS FAILED:<id> passou de 0 para 1 (<NATIVE_NAME>)"`, `Description = "O desgaste do próprio simulador (wear and tear) quebrou esta peça."`): `Technical` omite a causa (`WEAR AND TEAR IS FAILED:...`) e remove `"(wear and tear)"` da descrição na exibição, resultando em `"O desgaste do próprio simulador quebrou esta peça."`.
  10. `PersistentFailureService.cs:520` (`Vacuum`, `Origin = Native`, `Cause = "SUCTION PRESSURE {s.SuctionPressure:F1} inHg com motor funcionando"`, `Description = "Perda de vácuo detectada pelo efeito (falha do menu do simulador)."`): `Technical` omite a causa (`SUCTION PRESSURE`) e mantém a descrição.

## O que foi feito
- `src/FlightCareer.Domain/Services/InspectionTexts.cs`: criada tabela `InspectionTexts` com os 37 códigos únicos `*_INSPECTION` de `wear_rules.json`, incluindo os 6 exemplos obrigatórios, sem siglas/inglês técnico e com `AtTouchdown = true` para `TAILSTRIKE_INSPECTION`, `WINGTIP_STRIKE_INSPECTION`, `CROSSWIND_LANDING_LOAD_INSPECTION` e `HARD_LANDING_INSPECTION`.
- `src/FlightCareer.Domain/Services/DefectText.cs`:
  - `CleanTitle`: retorna sempre `known.Title` para código de inspeção conhecido (independente do título antigo salvo); fallback anterior preservado para desconhecidos.
  - `Friendly`: usa `Event` da tabela; para `AtTouchdown`, usa `" no pouso"` apenas quando `Event` já não contém `"toque"`, `"tocou"` ou `"pista"`, evitando `"em voo"` mesmo quando `FlightPhase` foi salvo como `"VOANDO"`.
  - `Technical`: formata `Origem: Simulador|Add-on`, traduz `Fase` (`Em voo`, `No pouso`, `Em solo`, `No acidente`; ajusta `Em voo` → `No pouso` para inspeções de toque; omite desconhecida), remove `[Fonte]`, oculta `[Inspeção]` e causas com `_`, `INSPECTION`, `WEAR AND TEAR`, SimVars indexadas, sequências em MAIÚSCULAS ou sem minúsculas, omite `Description` em inspeção conhecida e limpa `(wear and tear)` nas descrições restantes.
- `src/FlightCareer.Infrastructure/Data/wear_rules.json`: adicionada restrição `"appliesTo": { "none": ["tailwheel"] }` na regra `touchdown_tailstrike`.
- `src/FlightCareer.Tests/Components/DefectTextTests.cs` e `src/FlightCareer.Tests/Components/ComponentPersistenceTests.cs`: testes antigos atualizados para o novo título de `HIGH_ENERGY_BRAKING_INSPECTION` e novo formato de `Friendly`/`Technical`; adicionados `InspectionTexts_CobreTodosOsCodigosDasRegras`, `Textos_SemIdInterno`, `Friendly_ToqueSalvoComoVoando_NaoDizEmVoo` e `Tailstrike_NaoSeAplicaABequilha`.
- `docs/sistemas/panes-persistentes.md` e `docs/CHANGELOG.md`: atualizados com `DefectText`/`InspectionTexts` e registro da entrega `(PANES-TEXTOS) (Gemini)`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros — verificado após a edição final (`0 Error(s)`, `3 Warning(s)` pré-existentes).
- [x] `dotnet test src/FlightCareer.Tests` 100 % aprovados — `1.722` aprovados, `0` falhas, `0` ignorados (incluindo os novos testes exigidos pela spec).
- [x] `missions_golden.json` inalterado — confirmado via `git status --short` / `git diff --stat`.
- [x] `docs/CHANGELOG.md` atualizado no fim com `(PANES-TEXTOS) (Gemini)` e `docs/sistemas/panes-persistentes.md` atualizado.
- [x] Commit único `fix(panes): textos amigáveis de panes e inspeções (PANES-TEXTOS)` na branch `fix/panes-textos` sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)` (apenas 3 avisos pré-existentes em `MissionCatalog69Tests.cs` e `MissionCatalogEquivalenceTests.cs`).
- `dotnet test src/FlightCareer.Tests`: `1722` aprovados, `0` falhas, `0` ignorados (`Duration: 46 s`).
  - Novos/atualizados em `DefectTextTests`: `InspectionTexts_CobreTodosOsCodigosDasRegras`, `Textos_SemIdInterno`, `Friendly_ToqueSalvoComoVoando_NaoDizEmVoo` (4 teorias), `Tailstrike_NaoSeAplicaABequilha`, `DefectText_Friendly_Inspecao`, `DefectText_Technical_OmiteVazios`, `DefectText_CleanTitle_CorrigeRegistrosAntigos`.

## Não testado
- Exibição visual na tela do Hangar / tooltips WPF do app em execução.
- Detecção e registro em voo real no MSFS 2020/2024 (inclusive pouso de bequilha com CAP-4 no simulador).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. Nota menor: em `ComponentPersistenceTests.Banco_antigo_recebe_tabela_de_panes_persistentes_com_o_mesmo_mapeamento_do_EF`, as duas assertivas de `Title` legado para `HIGH_ENERGY_BRAKING_INSPECTION` foram atualizadas para `"Inspeção de freios, rodas e pneus"` conforme o contrato da spec.
