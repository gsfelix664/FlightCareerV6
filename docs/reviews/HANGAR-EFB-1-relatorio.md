# HANGAR-EFB-1 — Seguro em 3 planos, RETA obrigatório e ViewModel do Hangar

**Branch:** `feat/hangar-efb-1` · **Commit:** (único da parte 1 na branch) · **Data:** 2026-11-30

## Plano (antes de codar)
- 1. Criar `src/FlightCareer.Infrastructure/Data/insurance_plans.json` conforme § 3.1 da spec e incluí-lo com `CopyToOutputDirectory` em `FlightCareer.Tests.csproj`.
- 2. Criar `src/FlightCareer.Domain/Economy/InsurancePlans.cs` com `InsurancePlan`, `InsuranceRules` (`Load`/`LoadDefault` no padrão `XpRules`) e `InsurancePolicy` (cálculos por plano/classe, validade, renovação/troca, dias restantes, `BlockReason` e `EnsureInitialRetaIfUnset`), mantendo `InsuranceService` intacto para os simuladores.
- 3. Adicionar `PilotAircraft.InsurancePlanId` (`"basic"`), configurar `.HasDefaultValue("basic")` em `AppDbContext.OnModelCreating` (preservando os `INSERT` brutos de `ComponentPersistenceTests`) e adicionar `ALTER TABLE PilotAircrafts ADD COLUMN InsurancePlanId TEXT DEFAULT 'basic';` em `EnsureSchemaUpdatedAsync`.
- 4. Dar RETA básico de 30 dias em `CreatePilotViewModel` e `MarketSimulationService.BuyMarketListingAsync`; em `MainViewModel.StartFlight()`, conceder RETA inicial para aeronaves sem data (`null`) via `IDbContextFactory` e bloquear voo se `InsurancePolicy.BlockReason != null`.
- 5. Criar `InsurancePlanOptionViewModel` e atualizar `PilotAircraftWrapper`, `HangarViewModel` (`ReadyCountText`, `MaintenanceCountText`, `BalanceText`, `BuyInsurance`, `ClaimInsurance`, concessão inicial em `LoadFleetAsync`) e o cartão de seguro em `HangarView.xaml`.
- 6. Criar `InsurancePolicyTests`, `InsuranceRulesTests` e `InsurancePersistenceTests` (banco SQLite temporário), rodar build e testes, atualizar documentação e commitar.

## O que foi feito
- `src/FlightCareer.Infrastructure/Data/insurance_plans.json`: tabela com `termDays: 30`, `hullMinMonthly: 50.0`, `retaMonthlyByClass` (`A`–`J`), `retaMonthlyDefault: 55` e planos `basic`, `standard` e `total`.
- `src/FlightCareer.Tests/FlightCareer.Tests.csproj`: link de `insurance_plans.json` para `Data\insurance_plans.json`.
- `src/FlightCareer.Domain/Economy/InsurancePlans.cs`: `InsurancePlan`, `InsuranceRules` e `InsurancePolicy` (`ResolvePlan`, `NormalizePlanId`, `MonthlyPremium`, `Payout`, `Deductible`, `IsActive`, `NewExpiration`, `DaysLeft`, `BlockReason`, `EnsureInitialRetaIfUnset`).
- `src/FlightCareer.Domain/Entities/PilotAircraft.cs`: propriedade `InsurancePlanId` com padrão `"basic"`.
- `src/FlightCareer.Infrastructure/Persistence/AppDbContext.cs`: `.HasDefaultValue("basic")` em `PilotAircraft.InsurancePlanId` e migração idempotente `ALTER TABLE PilotAircrafts ADD COLUMN InsurancePlanId TEXT DEFAULT 'basic';` em `EnsureSchemaUpdatedAsync`.
- `src/FlightCareer.UI/ViewModels/CreatePilotViewModel.cs` e `src/FlightCareer.Infrastructure/Services/MarketSimulationService.cs`: aeronave inicial e comprada no mercado nascem com `InsurancePlanId = "basic"` e 30 dias de validade a partir de `pilot.CareerClockUtc`.
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: injeção de `IDbContextFactory<AppDbContext>`; em `StartFlight()`, garante RETA inicial se `InsuranceExpirationDate == null` e bloqueia a decolagem com `MessageBox` `"Seguro vencido (NO-GO)"` se vencido.
- `src/FlightCareer.UI/ViewModels/InsurancePlanOptionViewModel.cs`: item selecionável para os 3 planos (`Id`, `Name`, `Badge`, `Description`, `CoverageText`, `MonthlyPrice`, `MonthlyText`, `IsCurrent`, `IsSelected`).
- `src/FlightCareer.UI/ViewModels/PilotAircraftWrapper.cs`: cálculo por plano atual/selecionado (`HullValue`, `CurrentInsurancePlan`, `SelectedInsurancePlan`, `InsurancePlanBadge`, `InsuranceDaysLeft`, `InsuranceStatusText`, `InsuranceBrush`, `InsurancePlans`, `SelectedPlanId`, `SelectInsurancePlanCommand`, `InsuranceButtonText`) e propriedades de custo operacional (`DocFuelPerHourText`, `DocOverhaulPerHourText`, `DocTotalPerHourText`, `DocInsuranceMonthlyText`).
- `src/FlightCareer.UI/ViewModels/HangarViewModel.cs`: carga única de `InsuranceRules`, concessão de RETA inicial para aeronaves `null` em `LoadFleetAsync`, `ReadyCountText`/`MaintenanceCountText`/`BalanceText`, `BuyInsurance` (passando prêmio base para `RunPaidServiceAsync` e atualizando `InsuranceExpirationDate` antes de trocar `InsurancePlanId`), e `ClaimInsurance` tratando plano sem cobertura de casco (`"O RETA não cobre o casco. Descarte a aeronave."`).
- `src/FlightCareer.UI/Views/HangarView.xaml`: atualização exclusiva do cartão `<!-- Seguro -->` para lista com `RadioButton` dos planos e novos bindings.
- `src/FlightCareer.Tests/Economy/InsurancePolicyTests.cs`: 13 testes em `InsurancePolicyTests`, 1 em `InsuranceRulesTests` e 2 em `InsurancePersistenceTests`.
- `docs/sistemas/economia-dificuldade.md`, `docs/sistemas/manutencao-hangar.md` e `docs/CHANGELOG.md`: atualizados com o estado da parte 1.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e 0 avisos novos nos arquivos editados.
- [x] `dotnet test src/FlightCareer.Tests` 100 % (1.573 aprovados, 0 falhas), incluindo todos os testes da § 3.6 (`InsurancePolicyTests` e `InsuranceRulesTests`) e `CareerClockTests`.
- [x] `missions_golden.json` inalterado (`git diff --name-only` não lista `missions_golden.json`).
- [x] Critério 3 (§ 6) validado sem tocar em `C:\PROJETOS\FLIGHTCAREERV6`, via teste automatizado em banco SQLite temporário (`InsurancePersistenceTests`):
  ```
  Passed FlightCareer.Tests.Economy.InsurancePersistenceTests.BancoLegado_PrimeiraAberturaDaReta30DiasSemData_EMantemVencidoBloqueado [1 s]
  Passed FlightCareer.Tests.Economy.InsurancePersistenceTests.CompraMercado_NovaAeronaveRecebeReta30Dias [177 ms]
  ```
  O teste remove `InsurancePlanId`, insere aeronaves legadas (`PT-NEW` com `InsuranceExpirationDate = NULL` e `PT-EXP` vencida), executa `EnsureSchemaUpdatedAsync()` 2x e `EnsureInitialRetaIfUnset(...)`: `PT-NEW` recebe `basic` + 30 dias (`BlockReason == null`), enquanto `PT-EXP` segue bloqueada (`"Seguro RETA vencido: a PT-EXP não pode voar. Renove no Hangar."`).
- [x] `docs/CHANGELOG.md`, `docs/sistemas/economia-dificuldade.md` e `docs/sistemas/manutencao-hangar.md` atualizados.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `Build succeeded.` (0 erros; 0 avisos novos no build `--no-incremental`).
- `dotnet test src/FlightCareer.Tests --no-build`: `Passed! - Failed: 0, Passed: 1573, Skipped: 0, Total: 1573` (novos: 16 testes em `InsurancePolicyTests`, `InsuranceRulesTests` e `InsurancePersistenceTests`).

## Não testado
- Conferência visual na tela do app (`HangarView` — cartão de seguro com os 3 `RadioButton`, `DebugOverlayWindow` e diálogo de bloqueio `"Seguro vencido (NO-GO)"` no `MainViewModel.StartFlight`).
- Início real do voo com o MSFS conectado (`SimConnect` / `FlightMonitor.StartMonitoring`).

## Dúvidas e decisões para o revisor
- **Decisão em `AppDbContext.OnModelCreating`:** foi adicionado `.HasDefaultValue("basic")` para `PilotAircraft.InsurancePlanId` (além do `ALTER TABLE` da § 3.3), porque `ComponentPersistenceTests` executa `INSERT INTO PilotAircrafts (...)` em SQL bruto sem listar `InsurancePlanId`; sem `DEFAULT 'basic'` no `EnsureCreatedAsync()`, a coluna `TEXT NOT NULL` rejeitaria os inserts legados do teste.
- Sem dúvidas impeditivas para a parte 2 (`HANGAR-EFB-2`).
