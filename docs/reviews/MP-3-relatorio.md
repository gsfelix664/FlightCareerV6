# MP-3 — Ordem da rota do manifesto (otimizada + manual)

**Branch:** feat/mp-3-rota · **Commit:** (commit único parcial na branch após este relatório) · **Data:** 2026-12-05 · **Status:** BLOQUEADO

## Plano (antes de codar)
- Na investigação da spec MP-3 foi identificado conflito bloqueante entre a mudança exigida em `BriefingLegPlanner.Plan` (entrega de contrato simples na escala `full_stop`, valendo com e sem lookup) e o teste existente `BriefingLegPlannerTests.Plan_MultiPernaComTrechoCoincidente_NaoAbsorveSimples` (`Ordem 1`, linhas 361–375), além da regra da spec de não editar testes existentes e parar como BLOQUEADO caso algum dependa do comportamento antigo (perna repetida).
- Escopo seguro implementado e commitado nesta rodada (sem quebrar testes existentes nem alterar arquivos de UI/documentação de conclusão):
  1. Adicionar `int? RouteOrder` em `Mission` e a respectiva coluna `ALTER TABLE Missions ADD COLUMN RouteOrder INTEGER NULL;` em `AppDbContext.EnsureSchemaUpdatedAsync`.
  2. Zerar `mission.RouteOrder = null;` em `MultiLegContract.ApplyCancellation` (acionado por `ContractLifecycle.ReturnToBoard` no cancelamento/retorno ao quadro).
  3. Criar `RouteOrderPlanner` (`Domain/Missions/RouteOrderPlanner.cs`) com `ExactLimit = 7`, permutação exata ≤ 7, vizinho mais próximo > 7, preservação de locais/TGL, `RouteOrder` manual, absorção em escala `full_stop` e sem coordenada ao fim.
  4. Criar `RouteOrderPlannerTests.cs` com os 8 testes `Order_*` da spec § 5 mais testes de cancelamento e migração idempotente SQLite.
  5. Parar e relatar as dúvidas ao revisor antes de alterar `BriefingLegPlanner.cs`, testes `Plan_*`, UI (`BriefingViewModel`, `BriefingView.xaml`, `FlightLegModel`, `MainViewModel`) e documentação de encerramento.

## O que foi feito
- `src/FlightCareer.Domain/Entities/Mission.cs`: adicionada propriedade `public int? RouteOrder { get; set; }`.
- `src/FlightCareer.Infrastructure/Persistence/AppDbContext.cs`: adicionada exclusivamente a linha `"ALTER TABLE Missions ADD COLUMN RouteOrder INTEGER NULL;",` em `EnsureSchemaUpdatedAsync` (nenhuma outra alteração no arquivo quente).
- `src/FlightCareer.Domain/Missions/MultiLegContract.cs`: adicionado `mission.RouteOrder = null;` em `ApplyCancellation` (cobre cancelamento no manifesto em `MainViewModel.RemoveMission` e retorno/perda total em `FlightService` via `ContractLifecycle.ReturnToBoard`).
- `src/FlightCareer.Domain/Missions/RouteOrderPlanner.cs` (novo): implementadas todas as 7 regras de `Order(missions, originIcao, airportByIcao)` em lógica pura de domínio (locais/TGL na origem, unidades multi-escala com absorção de simples apenas em escala `full_stop` restante, agrupamento de simples por destino, prioridade de `RouteOrder` manual crescente, otimização exata lexicográfica até `ExactLimit = 7`, vizinho mais próximo acima de 7, unidades sem coordenada ao fim na ordem de entrada).
- `src/FlightCareer.Tests/Missions/RouteOrderPlannerTests.cs` (novo): adicionados 10 testes xUnit cobrindo os 8 cenários `Order_*` da spec § 5, `ReturnToBoard_ZeraRouteOrder` e `EnsureSchemaUpdatedAsync_BancoAntigoSemRouteOrder_AdicionaColunaIdempotente`.
- **Pendente para a próxima rodada após resposta do revisor:** `BriefingLegPlanner.cs` (sobrecarga com lookup + entrega na escala `full_stop`), 4 testes `Plan_*` em `RouteOrderPlannerTests.cs`, UI em `BriefingViewModel`/`BriefingView.xaml`/`FlightLegModel`/`MainViewModel` (botões ▲/▼, "Rota automática", lookup de aeroportos e ordenação no `StartMonitoring`) e atualizações de `docs/CHANGELOG.md`, `docs/sistemas/missoes-quadro.md` e `docs/plans/multipernas-manifesto.md`.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros e `dotnet test src/FlightCareer.Tests` 100 % com todos os testes existentes **sem edição** — verificado após todas as edições (`0 Error(s)`, `1888` aprovados, `0` falhas).
- [x] `missions_golden.json` inalterado — gerador e catálogos intocados.
- [x] `AppDbContext.cs` alterado apenas na linha do `ALTER TABLE`; `MainViewModel.cs` intocado nesta rodada.
- [ ] `BriefingLegPlanner.Plan` (sobrecarga + entrega na escala `full_stop`), 4 testes `Plan_*`, botões ▲/▼ / "Rota automática" na UI, ordem das missões no `StartMonitoring` e atualização de `CHANGELOG`/`missoes-quadro`/`multipernas-manifesto` — **BLOQUEADO** aguardando decisão do revisor na seção de Dúvidas abaixo.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros (`BUILD_EXIT=0`).
- `dotnet test src/FlightCareer.Tests --no-build`: 1.888 aprovados, 0 falhas, 0 ignorados (`TEST_EXIT=0`; 1.878 existentes intactos + 10 novos em `RouteOrderPlannerTests`).

## Não testado
- Não implementado nem testado: sobrecarga `BriefingLegPlanner.Plan` com lookup e entrega na escala `full_stop`, 4 testes `Plan_*`, interface do briefing (botões ▲/▼, "Rota automática", gravação de `RouteOrder`), ordem passada ao `StartMonitoring`, HUD (`NextWaypointResolver`) e execução no MSFS.

## Dúvidas e decisões para o revisor
1. **Conflito bloqueante em `BriefingLegPlannerTests.cs:335-390` (`Plan_MultiPernaComTrechoCoincidente_NaoAbsorveSimples`):**
   - A spec § 4 determina que a entrega de contrato simples na escala `ContractStop` com `stopMode == "full_stop"` **"vale com e sem lookup"**, mas orienta também: *"Confira que os testes atuais continuam passando; se algum teste atual depender do comportamento antigo (perna repetida), pare e relate (BLOQUEADO) em vez de editar o teste."* (e § 3 / § 6.1 reforçam *"todos os testes atuais devem passar sem edição"*).
   - Em `src/FlightCareer.Tests/Missions/BriefingLegPlannerTests.cs:361-375` (`Ordem 1` de `Plan_MultiPernaComTrechoCoincidente_NaoAbsorveSimples`), o teste chama `BriefingLegPlanner.Plan(new[] { mMulti, mSimples }, "SBMT")` (2 argumentos, onde `mMulti` tem escala `full_stop` em `SBSJ` e `mSimples` é `SBMT -> SBSJ`) e afirma explicitamente o comportamento antigo de perna repetida: `plans1.Count == 3`, `Assert.Empty(plans1[0].Delivered)` na perna `ContractStop` `SBMT -> SBSJ`, `plans1[1]` `SBSJ -> SBMT` e a perna repetida `plans1[2]` `SBMT -> SBSJ` entregando `mSimples`.
   - Conferido também `src/FlightCareer.Tests/Missions/ManifestRulesTests.cs:354-382` (`CheckLegs_NavegacaoVfrComCargaParaEscala_Bloqueia`): ele **não** quebra porque `Onboard` na 1ª perna (`SDCO -> SNZG`) continua contendo ambos os contratos.
   - **Pergunta:** qual opção seguir na próxima rodada?
     - **Opção A:** autorizar atualizar `Plan_MultiPernaComTrechoCoincidente_NaoAbsorveSimples` (`Ordem 1`) e a frase correspondente em `docs/sistemas/missoes-quadro.md:43` para refletir o novo comportamento (entrega na escala `full_stop`, 2 pernas, valendo com e sem lookup).
     - **Opção B:** manter `Plan(accepted, origin)` de 2 argumentos com o comportamento antigo (preservando `BriefingLegPlannerTests.cs` sem edição) e aplicar a entrega na escala `full_stop` apenas quando `airportByIcao != null` (adaptando `Plan_SimplesParaEscalaFullStop_EntregueNaEscalaSemPernaRepetida` para passar lookup).
2. **Injeção de `IDbContextFactory<AppDbContext>` no `BriefingViewModel` (confirmação para a próxima rodada):**
   - `BriefingViewModel` hoje recebe apenas `AppDbContext` no construtor (`BriefingViewModel.cs:273-276`), enquanto `MainViewModel` (`MainViewModel.cs:297`, único chamador) já possui `_contextFactory`.
   - Confirmar se podemos adicionar `IDbContextFactory<AppDbContext>` ao construtor de `BriefingViewModel` para gravar `RouteOrder` em contexto curto (conforme `AGENTS.md` › 5/6 e spec § 4), além de copiar `db.RouteOrder = mission.RouteOrder` em `MainViewModel.StageMissionStateAsync` (`MainViewModel.cs:1034`).
