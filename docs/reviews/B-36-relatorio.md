# B-36 — Mercado: último tick no banco, reposição correta e ano de fabricação possível

**Branch:** `fix/b36-mercado-tick` · **Data:** 2026-12-16

## Plano (antes de codar)
- Criar `MarketState` (`Id = 1`, `LastTickUtc`) com tabela `MarketStates` em `AppDbContext` (`DbSet`, `OnModelCreating` e `EnsureSchemaUpdatedAsync` idempotente).
- Injetar `IClock` e `IRandomSource` opcionais em `MarketSimulationService`, removendo `_lastTickUtc` estático, `new Random()` e chamadas diretas a `DateTime.UtcNow`/`Now`.
- Corrigir `ProcessSimulationTicksAsync`: carregar anúncios ativos uma única vez antes do laço de até 72 h, atualizar a lista em memória (vendidos, removidos e repostos), respeitar `ListedAtUtc > horaTick` e gravar vendas, transações, reposições e `MarketState.LastTickUtc` no mesmo `SaveChangesAsync`.
- Adicionar `productionYears` e `productionYearsSource` em `aircraft_valuation.json` e `AircraftValuationRules.ProductionRange(model, currentYear)` (com fallback idêntico), sorteando anos dentro da faixa em novos anúncios e ajustando anúncios NPC ativos fora da faixa em `ReevaluateActiveNpcListingsAsync`.
- Criar testes em `MarketSimulationTickTests.cs`, rodar `dotnet build` e `dotnet test`, atualizar `economia-dificuldade.md` e `CHANGELOG.md` e commitar na branch.

## O que foi feito
- `src/FlightCareer.Domain/Entities/MarketState.cs`: criada entidade `MarketState { int Id = 1; DateTime? LastTickUtc }`.
- `src/FlightCareer.Infrastructure/Persistence/AppDbContext.cs`: adicionados `DbSet<MarketState> MarketStates`, mapeamento para tabela `MarketStates` e `CREATE TABLE IF NOT EXISTS MarketStates` idempotente em `EnsureSchemaUpdatedAsync`.
- `src/FlightCareer.Infrastructure/Data/aircraft_valuation.json`: adicionados `productionYearsSource` ("Estimativas de conhecimento geral, sem fonte conferida.") e `productionYears` com os 46 modelos de `Infrastructure/CSV/aircrafts.csv` (todos presentes e conferidos 1-para-1; nenhum modelo faltou e nenhum nome da spec ficou de fora do CSV).
- `src/FlightCareer.Domain/Economy/AircraftValuationRules.cs`: adicionado `ProductionYearRange`, carregamento/fallback idêntico de `ProductionYears` e método puro `ProductionRange(string? model, int currentYear)` (padrão `1975..currentYear`, `last` nulo/maior limitado a `currentYear`, garantindo `First <= Last`).
- `src/FlightCareer.Tests/Economy/AircraftValuationTests.cs`: atualizada verificação `Json_IgualAoFallback` para comparar `ProductionYears` entre JSON e fallback.
- `src/FlightCareer.Infrastructure/Services/MarketSimulationService.cs`:
  - Construtor atualizado com `IClock? clock = null` e `IRandomSource? random = null` (opcionais, preservando DI em `App.xaml.cs`), removendo `_lastTickUtc` estático, `new Random()` e todas as referências diretas a `DateTime.UtcNow`/`DateTime.Now`. Adicionados `NextInt` e `EnsureUtc`.
  - `EnsureMarketInitializedAsync`: grava `MarketState.LastTickUtc = nowUtc` no mesmo `SaveChangesAsync`.
  - `ProcessSimulationTicksAsync`: lê `MarketState` (`LastTickUtc` ausente -> `nowUtc - 1h`; futuro -> grava `nowUtc` e sai sem simular; `> 72h` -> simula últimas 72 h preservando minutos quebrados), carrega `activeListings` uma vez antes do laço, usa `tickUtc = lastTickUtc.AddHours(h + 1)`, ignora anúncios com `ListedAtUtc > tickUtc`, remove vendidos e encalhados da lista em memória antes da reposição (corrigindo B-37; alvo `95..110`), consolida limpeza de vendidos mantendo até 5 nas últimas 24 h e grava tudo junto com `MarketState.LastTickUtc` em um único `SaveChangesAsync`.
  - `CreateProceduralListing`: sorteia `YearOfManufacture` inclusivo dentro de `ProductionRange`.
  - `ReevaluateActiveNpcListingsAsync`: ajusta `YearOfManufacture` fora da faixa à ponta mais próxima apenas em anúncios NPC ativos, reescalando `BaseMarketValue`, `AskingPrice` e `OriginalAskingPrice` mantendo a razão pedido/avaliação (sem tocar em anúncios do jogador).
- `src/FlightCareer.Tests/Economy/MarketSimulationTickTests.cs`: criados 12 testes cobrindo reinício, janela de 72 h em 30 dias, minutos quebrados, relógio retrocedido, pagamento único em anúncio do jogador, reposição em 72 h, encalhados não contados na reposição, `ListedAtUtc` posterior ao tick, validação dos 46 modelos do CSV, geração dentro da faixa (inclusive pontas), ajuste de ano NPC sem tocar jogador e migração idempotente de banco sem `MarketStates`.
- `docs/sistemas/economia-dificuldade.md` e `docs/CHANGELOG.md`: documentado o novo comportamento e registrada a entrada de 2026-12-16.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100 % — `dotnet build` com 0 erros e 0 avisos novos; `FlightCareer.Tests` 2184/2184 aprovados; `FlightCareer.TestPilot.Tests` 185/185 aprovados.
- [x] `missions_golden.json` igual — confirmado por `git status`/`git diff --stat` (não modificado).
- [x] Nenhum `DateTime.UtcNow`/`DateTime.Now`/`new Random` em `MarketSimulationService.cs` — conferido via `Select-String` (0 ocorrências).
- [x] Não rodar `career-stab` nem simulações longas — respeitado.
- [x] CHANGELOG com entrada exata `## 2026-12-16 - Mercado recupera o tempo com o app fechado e respeita o ano do modelo (B-36) (Gemini)` — conferido.
- [x] Commit único `fix(economy): último tick no banco, reposição e ano de fabricação do mercado (B-36)` na branch `fix/b36-mercado-tick`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)`, `0 Warning(s)` nos arquivos da tarefa (91 avisos pré-existentes na solução).
- `dotnet test src/FlightCareer.Tests --no-build`: `Passed! - Failed: 0, Passed: 2184, Skipped: 0, Total: 2184` (inclui os 12 novos testes em `MarketSimulationTickTests` e `AircraftValuationTests.Json_IgualAoFallback` atualizado).
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: `Passed! - Failed: 0, Passed: 185, Skipped: 0, Total: 185`.
- Observação: em uma execução anterior (`task-85`), `B16ProvisionedPartsAlignmentTests.MigrateAircraftAsync_ComponentsFollowParts_AndPersist(componentsExistBefore: False)` apresentou falha intermitente pré-existente; rodado isoladamente (`4/4` aprovados) e na execução completa seguinte (`task-91`) passou sem falhas (`2184/2184`).

## Não testado
- Execução interativa do aplicativo WPF (telas de mercado) e integração com o MSFS.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida. Todos os 46 modelos de `src/FlightCareer.Infrastructure/CSV/aircrafts.csv` coincidiram exatamente com as 46 faixas fornecidas na especificação.
