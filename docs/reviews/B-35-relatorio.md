# B-35 — Valor de mercado e seguro por ano de fabricação (B-35 + B-39)

**Branch:** feat/b35-valor-por-ano · **Commit:** (commit único da branch) · **Data:** 2026-12-16

## Plano (antes de codar)
- Criar `aircraft_valuation.json` com a curva de idade até 50 anos, taxa de venda imediata (0,80), anos padrão (2012 e 1980) e lista de modelos fora de linha, copiando-o também em `FlightCareer.Tests.csproj`.
- Criar `AircraftValuationRules` (carregamento JSON com fallback e `Debug.WriteLine`) e atualizar `AircraftValuation` com `TableValue`, `ResolveYear`, `InstantSaleNet` e `CalculateBaseMarketValue` sem a sobrecarga por `double purchasePrice`.
- Persistir `PilotAircraft.YearOfManufacture` (`HasDefaultValue(0)` + `ALTER TABLE ... DEFAULT 0` em `AppDbContext.EnsureSchemaUpdatedAsync`), gravando o ano do anúncio na compra e o ano padrão do modelo no C152 inicial.
- Atualizar `HullValue` do seguro em `PilotAircraftWrapper`, a venda imediata (20%) em `PlayerAircraftSaleItem`, `MarketViewModel` e `MarketView.xaml`, e reavaliar anúncios NPC ativos de forma idempotente em `MarketSimulationService.ProcessSimulationTicksAsync`.
- Criar `AircraftValuationTests` cobrindo curva, tabela, ano padrão, JSON vs fallback, venda imediata, compra/migração SQLite, reavaliação NPC/jogador e indenização do seguro.

## O que foi feito
- `src/FlightCareer.Infrastructure/Data/aircraft_valuation.json`: criada a tabela de depreciação por idade, `instantSaleRate: 0.80`, `defaultYear: 2012`, `outOfProductionDefaultYear: 1980` e `outOfProductionModels`.
- `src/FlightCareer.Tests/FlightCareer.Tests.csproj`: adicionada a cópia de `aircraft_valuation.json` para `Data\aircraft_valuation.json`.
- `src/FlightCareer.Domain/Economy/AircraftValuationRules.cs`: criada classe imutável com `Load`, `LoadFromJson`, `CreateFallback`, `DefaultYearFor` e `AgeFactor` (fator `1.0` para modelos fora de linha e interpolação linear nos demais).
- `src/FlightCareer.Domain/Economy/AircraftValuation.cs`: adicionados `TableValue`, `ResolveYear` e `InstantSaleNet`; `CalculateBaseMarketValue` passou a derivar de `TableValue` e recebeu `referenceYear` opcional; sobrecarga por `double purchasePrice` removida.
- `src/FlightCareer.Domain/Entities/PilotAircraft.cs` e `src/FlightCareer.Infrastructure/Persistence/AppDbContext.cs`: adicionada propriedade `YearOfManufacture` (`DEFAULT 0`) e migração idempotente em `EnsureSchemaUpdatedAsync`.
- `src/FlightCareer.Infrastructure/Services/MarketSimulationService.cs`: compra grava `listing.YearOfManufacture`; anúncio do jogador resolve ano via `AircraftValuation.ResolveYear`; `ProcessSimulationTicksAsync` chama `ReevaluateActiveNpcListingsAsync()` dentro do lock antes do retorno por `simulationHours < 1`, reescalando anúncios NPC com variação > 1% sem tocar em anúncios do jogador.
- `src/FlightCareer.UI/ViewModels/CreatePilotViewModel.cs`: C152 inicial recebe `AircraftValuationRules.Default.DefaultYearFor(c152.Model)`.
- `src/FlightCareer.UI/ViewModels/PilotAircraftWrapper.cs`: `HullValue` passa a usar `AircraftValuation.TableValue(Aircraft.AircraftType, AircraftValuation.ResolveYear(Aircraft))`, com fallback para `PurchasePrice` se `AircraftType` for nulo.
- `src/FlightCareer.UI/Models/PlayerAircraftSaleItem.cs`, `src/FlightCareer.UI/ViewModels/MarketViewModel.cs` e `src/FlightCareer.UI/Views/MarketView.xaml`: ano resolvido por `AircraftValuation.ResolveYear`, venda imediata por `AircraftValuation.InstantSaleNet` e rótulos/diálogo atualizados para desconto de venda imediata vindo da regra (20%), preservando os 8% na venda por anúncio no mercado.
- `src/FlightCareer.Tests/Economy/AircraftValuationTests.cs`: criados 18 casos de teste (funções puras com `referenceYear: 2026`, SQLite real, migração legada, reavaliação idempotente e seguro).
- `docs/sistemas/economia-dificuldade.md` e `docs/CHANGELOG.md`: estado do sistema de mercado/seguro e registro da entrega atualizados.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros e `dotnet test` 100% em `FlightCareer.Tests` e `FlightCareer.TestPilot.Tests` — verificados após a última alteração de código.
- [x] `missions_golden.json` inalterado — confirmado em `git status`.
- [x] Testes de economia e progressão verdes sem alterar metas ou simuladores (`CareerProgressionTests` e `CareerSimulatorTests` passaram).
- [x] Relatório registra explicitamente o que não foi testado na tela e no MSFS.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/economia-dificuldade.md` atualizados.
- [x] Commit único na branch `feat/b35-valor-por-ano`.

## Build e testes
- `dotnet build src/FlightCareer.slnx`: 0 erros, 91 avisos pré-existentes.
- `dotnet test src/FlightCareer.Tests`: 2172 aprovados, 0 falhas, 0 ignorados (18 novos em `AircraftValuationTests`).
- `dotnet test src/FlightCareer.TestPilot.Tests`: 185 aprovados, 0 falhas, 0 ignorados.

## Não testado
- A tela do app (WPF: `MarketView`, `HangarView`, diálogos de venda e seguro) não foi aberta nem inspecionada visualmente.
- Nada foi testado no Microsoft Flight Simulator (MSFS).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida.
