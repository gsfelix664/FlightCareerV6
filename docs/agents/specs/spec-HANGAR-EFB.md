# Spec HANGAR-EFB — Hangar no estilo EFB (2 partes)

> Plano, decisões do usuário e valores: `docs/plans/hangar-efb.md` (§ 2 a § 4). Duas tarefas em sequência, um branch e um commit cada:
> - **HANGAR-EFB-1** (`feat/hangar-efb-1`): seguro novo (Domain, dados, banco, bloqueio do voo) e as propriedades novas do ViewModel. A tela de hoje continua funcionando (só o cartão do seguro troca de binding).
> - **HANGAR-EFB-2** (`feat/hangar-efb-2`, sai do `feat/hangar-efb-1`): a tela nova (`HangarView.xaml`) com o diagrama e a sanfona.
> **Base:** a HANGAR-EFB-1 sai do `feat/component-health-system` **depois** do merge da BRIEF-EFB-1 (as duas mexem no `MainViewModel.cs`). A HANGAR-EFB-2 usa `Themes/Quadro.xaml`, criado pela BRIEF-EFB-2: se ele não existir na base, **pare e avise** (não copie os estilos de novo).
> **Arquivos quentes:** `MainViewModel.cs` (só a § 3.4) e `AppDbContext.cs` (só a § 3.3). Leia cada um inteiro antes de editar.

## 1. Objetivo
Refazer o Hangar no layout do protótipo `flightcareer_efb_hangar_frota_manuten_o.html` (Área de Trabalho do PC de casa), com o seguro em 3 planos e o RETA obrigatório, sem sumir nada do que o Hangar faz hoje.

## 2. Fatos já levantados (não redescobrir)
- **Seguro hoje** (`Application/Services/EconomyServices.cs:49`, `InsuranceService`): prêmio de 2,5 %/ano ÷ 12 sobre `AircraftType.PurchasePrice` (mínimo 50), franquia de 5 %, cobertura de 70 %, **só na perda total**. `IsInsured(a, clock)` = `InsuranceExpirationDate > clock`. `CalculateNewExpirationDate` soma 30 dias à validade (ou ao relógio, se vencido). `ClaimDenied(a, catalog, out reason)` nega se alguma peça tem `FoundRedAtAnnualAirframeHours`.
  - Uso: `PilotAircraftWrapper.cs:563-574` (`InsurancePremium*`, `InsuranceDeductible`, `InsurancePayout`, `IsInsured`, textos), `HangarViewModel.BuyInsurance` (~1091) e `ClaimInsurance` (~1109). Os simuladores (`CareerSimulator.cs:283`, `CareerProgressionSimulator.cs:1572`) usam `CalculateMonthlyPremium`. Teste: `Tests/Services/CareerClockTests.cs:183-196`.
  - Coluna existente: `PilotAircraft.InsuranceExpirationDate` (`DateTime?`). **Hoje voar sem seguro é permitido** e o avião inicial (`CreatePilotViewModel.cs:87`) e o comprado (`MarketSimulationService.cs:329`, `BuyMarketListingAsync`) nascem sem seguro.
- **Classe econômica:** `HangarViewModel.ResolveClassKey(a)` (~164) → `AircraftEconomyClass.Resolve(...)` dá "A" a "J" (`economy_targets.json`). O wrapper recebe a classe no construtor.
- **Preços com dificuldade:** `_economy.ApplyCost(x)` no wrapper (`DifficultyEconomy`). Formato de dinheiro: `C0`/`C2` como no Hangar de hoje ("$").
- **Bloqueios do voo:** `MainViewModel.StartFlight()` (~967) confere aeronave ativa, carga perigosa e panes NO-GO (`GetGroundingDefects`, ~1020) antes de `_flightMonitor.StartMonitoring` (~1028). O translado passa pelo mesmo caminho.
- **Cores e estados das peças** (o diagrama e a sanfona usam isto, não inventam limiar):
  - `PartHangarView.DisplayState` + `PartBandSettings` (`component_catalog.json`: `yellowBelowPct` 40, `redBelowPct` 20) + `GoodAbovePct` 80. Estados: `Green` (conhecida ≥ 80 %), `Worn` (40–80 %), `Yellow` (20–40 %), `Red` (< 20 %), `Broken`, `Uncertain` (nunca vista ou pode ter piorado).
  - `PartHangarView.VisualBlocks`: 4 / 3 / 2 / 1 blocos; `Broken` = ✖; `Uncertain` sem leitura = "?"; leitura antiga = blocos da última leitura com opacidade 45 %.
  - `HangarPalette` (`ComponentRowViewModel.cs:17`): Green `#00E676`, Lime `#B2E03A`, Amber `#FFB300`, Red `#FF5252`, Muted `#526375`.
  - Pior estado do grupo: `ComponentRowViewModel.GroupWorstState` (`PartHangarView.Summarize`, prioridade Broken › Red › Yellow › Uncertain › Worn › Green: **a mesma do protótipo**, `getCategoryWorstCondition`).
  - Modo clássico (avião sem peças, `!HasPartsDriven`): `ComponentRowViewModel.Brush` = `HangarPalette.ForHealth(Range.Mid)` (vermelho < 20, âmbar < 40, verde).
  - **Saúde oculta:** o Hangar só mostra o que o addon sabe (`KnownHealth`); `WEAR AND TEAR *` nunca entra. Não mostre % de saúde.
- **Grupos da oficina** (`Domain/Parts/HangarComponentGroups.All`): Motor e lubrificação (`Engine`, `Oil`), Seção quente (`HotSection`, só turbina), Elétrica, ignição e instrumentos (`Electrical`, `Ignition`, `Instruments`), Trem de pouso, pneus e freios (`LandingGear`, `Tires`, `Brakes`), Célula (`Airframe`). Cada card é um `ComponentRowViewModel` em `PilotAircraftWrapper.Components`.
- **Hangar de hoje** (`HangarView.xaml`, 835 linhas): frota em `ListBox` (prefixo, local, ATIVA, modelo, barra de aeronavegabilidade, status); cabeçalho com "Voo de translado" (`OpenFerryWindowCommand` da janela) e "Definir como ativa" (`SetActiveCommand`); chips LOCAL, MOTOR, CÉLULA, POUSOS, PAX, CRUZEIRO, ALCANCE, MTOW, CABINE; faixa de status (`StatusText`/`StatusDetail`); cards "Panes em aberto" (`RepairDefectCommand`, `RepairAllDefectsCommand`), "Componentes" (aeronavegabilidade, condição geral, legenda, filtros `SetPartFilterCommand`, grupos com pílulas, peças em 2 colunas com `ReplaceCommand`, `RepairCommand` por grupo, "Reparar tudo" `RepairAllCommand`); coluna direita com "Inspeções e revisões" (Walkaround, óleo, anual, ignição só pistão, retífica; realce ao passar o mouse por `InspectionRow_MouseEnter` com `Tag`), "Abastecimento" (slider `TargetFuel`, `RefuelCommand`), "Seguro" e "Configuração da cabine" (`ToggleConfigurationCommand`); sobreposição "Perda total" (`ClaimInsuranceCommand`, `ScrapAircraftCommand`) e "Hangar vazio".
- **Combustível:** só o total (`FuelAmount`, `FuelCapacity` em gal, `FuelType`, `FuelPricePerGallon`). `OnTargetFuelChanged` não deixa o alvo descer abaixo do que há nos tanques (**sem drenagem; manter**). lbs por gal: `Domain/ValueObjects/FuelGallons` (6,0 Avgas; 6,7 Jet). Consumo: `AircraftType.FuelConsumptionGPH`.
- **Mercado:** tela própria, `MainViewModel.ShowMarketCommand`. Inspeções: `MaintenancePricing` (intervalos de jogo 12 h óleo, 25 h anual, 125 h ignição; TBO por classe de motor; `RealHours` para o rótulo).
- **Visual de referência:** quadro novo (5A–5D) e briefing (BRIEF-EFB-2): cartões `#141C24` com borda `#263545`, rolagem fina `QuadroScrollThumb` em `Themes/Quadro.xaml`, divisores `GridSplitter` do quadro, JetBrains Mono para números.
- Leitor de JSON a seguir: `Domain/Xp/XpRules.cs:120-135` (caminhos de busca e carga única); o arquivo vai para a saída como os outros de `Infrastructure/Data`.

## 3. HANGAR-EFB-1 — seguro e ViewModel
### 3.1 Dados (`Infrastructure/Data/insurance_plans.json`, novo)
```json
{
  "termDays": 30,
  "hullMinMonthly": 50.0,
  "retaMonthlyByClass": { "A": 35, "B": 55, "C": 65, "D": 55, "E": 110, "F": 220, "G": 600, "H": 1200, "I": 6000, "J": 12000 },
  "retaMonthlyDefault": 55,
  "plans": [
    { "id": "basic",    "name": "Básico (RETA)",          "badge": "RETA BÁSICO", "hullAnnualRate": 0.0,   "hullCoverage": 0.0,  "deductibleRate": 0.0,
      "description": "Obrigatório por lei. Cobre só danos a terceiros; o casco não tem cobertura." },
    { "id": "standard", "name": "Padrão (Casco + RETA)",  "badge": "CASCO+RETA",  "hullAnnualRate": 0.015, "hullCoverage": 0.80, "deductibleRate": 0.05,
      "description": "RETA e 80 % do casco na perda total (acidente ou dano irreparável)." },
    { "id": "total",    "name": "Total (Casco 95 % + RETA)", "badge": "ALL-RISK", "hullAnnualRate": 0.025, "hullCoverage": 0.95, "deductibleRate": 0.02,
      "description": "RETA e 95 % do casco na perda total, com franquia menor." }
  ]
}
```
Valores: recomendação do Claude (plano § 4), ajustáveis só no JSON.

### 3.2 Domain (novo, com testes): `Domain/Economy/InsurancePlans.cs`
- `record InsurancePlan(string Id, string Name, string Badge, string Description, double HullAnnualRate, double HullCoverage, double DeductibleRate)`; `record InsuranceRules(int TermDays, double HullMinMonthly, IReadOnlyDictionary<string,double> RetaMonthlyByClass, double RetaMonthlyDefault, IReadOnlyList<InsurancePlan> Plans)` com `Load(string? directory = null)` / `LoadDefault()` no padrão do `XpRules`.
- `static class InsurancePolicy` (lógica pura, sem dificuldade; quem chama aplica `ApplyCost`):
  - `double MonthlyPremium(InsuranceRules r, string planId, string classKey, double hullValue)` = RETA da classe (ou o padrão) + casco (`hullValue × HullAnnualRate ÷ 12`, mínimo `HullMinMonthly` quando a taxa > 0), arredondado a 2 casas.
  - `double Payout(r, planId, hullValue)` = `hullValue × HullCoverage`; `double Deductible(r, planId, hullValue)` = `hullValue × DeductibleRate` (2 casas). Básico: 0 e 0.
  - `bool IsActive(DateTime? expiration, DateTime clock)` (mesma regra de `IsInsured`).
  - `DateTime NewExpiration(DateTime? currentExpiration, string? currentPlanId, string newPlanId, DateTime clock, int termDays)`: mesmo plano e ativo → validade + 30; plano diferente ou vencido → `clock + 30` (sem reembolso; plano § 3.10).
  - `int DaysLeft(DateTime? expiration, DateTime clock)` (arredonda para baixo; 0 se vencido).
  - `string? BlockReason(DateTime? expiration, DateTime clock, string prefix)`: `null` se ativo; senão "Seguro RETA vencido: a {prefix} não pode voar. Renove no Hangar." 
  - Plano desconhecido ou nulo = `basic`.
- `InsuranceService` (Application): **não mude** `CalculateMonthlyPremium`, `CalculateDeductible`, `CalculatePayout` nem os simuladores (o revisor roda o `career-stab` depois). `ClaimDenied` continua igual.

### 3.3 Banco (`PilotAircraft` e `AppDbContext.cs`, quente)
1. `PilotAircraft`: `public string InsurancePlanId { get; set; } = "basic";`
2. `EnsureSchemaUpdatedAsync`, junto dos `ALTER TABLE PilotAircrafts` (~146): `"ALTER TABLE PilotAircrafts ADD COLUMN InsurancePlanId TEXT DEFAULT 'basic';"`. Nada mais nesse arquivo.
3. Carreiras salvas (plano § 3.9): em `HangarViewModel.LoadFleetAsync`, no laço das aeronaves, se `InsuranceExpirationDate == null` → `InsuranceExpirationDate = pilot.CareerClockUtc.AddDays(30)` e `InsurancePlanId = "basic"` (`changed = true`). Só quando é `null` (quem já teve seguro e deixou vencer continua vencido). Faça o mesmo no `MainViewModel.StartFlight` antes da checagem da § 3.4 (o piloto pode voar sem abrir o Hangar), gravando com contexto curto.

### 3.4 Bloqueio do voo e aeronave nova
1. `MainViewModel.StartFlight()` (quente): depois da checagem das panes NO-GO e antes de `StartMonitoring`, chame `InsurancePolicy.BlockReason(aircraft.InsuranceExpirationDate, pilot.CareerClockUtc, aircraft.Prefix)`. Se não for nulo: `MessageBox` "Seguro vencido (NO-GO)" com o texto e `return`. **Só isso no `MainViewModel`.**
2. Compra no mercado (`MarketSimulationService.BuyMarketListingAsync`, ~329) e avião inicial (`CreatePilotViewModel`, ~87): `InsurancePlanId = "basic"` e `InsuranceExpirationDate = pilot.CareerClockUtc.AddDays(30)` (os primeiros 30 dias de RETA vêm com o avião, sem cobrança).
3. **Sem renovação automática** (decisão do usuário): nada debita sozinho.

### 3.5 `PilotAircraftWrapper` e `HangarViewModel`
- O wrapper recebe `InsuranceRules` (carregado uma vez no `HangarViewModel`) e usa a classe que já recebe.
  - Substitua `InsurancePremium`/`InsurancePremiumPrice`/`InsuranceDeductible`/`InsurancePayout`/`IsInsured` pelo plano atual (`InsurancePolicy`).
  - Novos: `HullValue` (= `PurchasePrice`), `InsurancePlanBadge` ("SEG. VENCIDO" quando vencido), `InsuranceDaysLeft`, `InsuranceStatusText` ("ATIVA (n DIAS)" / "SEM COBERTURA / VENCIDO"), `InsuranceBrush`.
  - `InsurancePlans`: `ObservableCollection<InsurancePlanOptionViewModel>` com `Id`, `Name`, `Description`, `CoverageText` ("80 % do casco · franquia 5 %" / "Sem casco"), `MonthlyText` (com `ApplyCost`), `IsCurrent` (plano atual e ativo), `IsSelected`.
  - `[ObservableProperty] string SelectedPlanId` (começa no plano atual); `SelectInsurancePlanCommand(string id)`.
  - `InsuranceButtonText`: vencido → "Ativar {nome curto} · $"; ativo e mesmo plano → "Renovar 30 dias · $"; ativo e outro plano → "Trocar para {nome curto} · $ (30 dias a partir de hoje)".
  - Custo operacional (plano § 3.2): `DocFuelPerHourText` (`FuelConsumptionGPH × FuelPricePerGallon`, com `ApplyCost`), `DocOverhaulPerHourText` (`CostOverhaul ÷ MaintenancePricing.TboHoursFor(EngineClass)`, com `ApplyCost`), `DocTotalPerHourText` (a soma) e `DocInsuranceMonthlyText` ("+ seguro $/mês"). Sem consumo (`0`): "—".
- `HangarViewModel.BuyInsurance`: usa `SelectedAircraft.SelectedPlanId`; preço `ApplyCost(MonthlyPremium(...))`; grava `InsurancePlanId` e `InsuranceExpirationDate = NewExpiration(...)`; mesma `RunPaidServiceAsync` de hoje (categoria "Seguro", saldo insuficiente tratado lá).
- `ClaimInsurance`: `Payout`/`Deductible` do plano. Plano básico: diálogo "O RETA não cobre o casco. Descarte a aeronave." e `return`.
- Cabeçalho da frota (para a parte 2): `ReadyCountText` (aeronaves com `StatusLevel == Ready`, seguro ativo e sem pane NO-GO), `MaintenanceCountText` (o resto) e `BalanceText` (saldo do piloto, lido no `LoadFleetAsync`).
- Tela de hoje: troque só os bindings do card "Seguro" para os nomes novos (lista simples dos planos com `RadioButton`). Ela é reescrita na parte 2.

### 3.6 Testes (parte 1)
- `InsurancePolicyTests`:
  - `MonthlyPremium_Basico_SoRetaDaClasse` (classe B → 55)
  - `MonthlyPremium_Padrao_RetaMaisCasco` (US$ 400 mil, B → 555)
  - `MonthlyPremium_CascoAbaixoDoMinimo_Usa50`
  - `MonthlyPremium_ClasseDesconhecida_UsaPadrao`
  - `Payout_Basico_Zero` / `Payout_Total_95`
  - `NewExpiration_MesmoPlanoAtivo_Soma30`
  - `NewExpiration_TrocaDePlano_ComecaHoje`
  - `NewExpiration_Vencido_ComecaHoje`
  - `BlockReason_Vencido_Bloqueia` / `BlockReason_Ativo_Nulo` / `BlockReason_SemData_Bloqueia`
  - `DaysLeft_Vencido_Zero`
- `InsuranceRulesTests.LoadDefault_TresPlanosEClassesAteJ`.
- Os testes de `CareerClockTests` continuam passando sem mudança.

## 4. HANGAR-EFB-2 — tela
### 4.1 Layout (`HangarView.xaml`, reescrever)
- Colunas `26* | 44* | 30*` com os divisores do quadro; cada coluna com rolagem fina própria. Cartões no visual do quadro (§ 2). A sobreposição "Perda total" e o "Hangar vazio" continuam como hoje.
- **Esquerda, "Frota própria (n)":**
  - Cabeçalho: título, `CareerDateText` e 3 chips em mono: "Prontas" (verde, `ReadyCountText`), "Manut./AOG" (âmbar, `MaintenanceCountText`) e "Saldo" (verde, `BalanceText`). Sem faixa de perfil do piloto.
  - Cartões (`ListBox` de hoje, outro template): linha 1 = prefixo + selo ATIVA (ciano) + selo do status (`StatusText`, cor `StatusBrush`); linha 2 = modelo; linha 3 = caixa "Pátio {Location} · TTAF {AirframeHours:N1} h"; linha 4 = "FOB {FuelAmount:F1} gal" (vermelho abaixo de 25 % da capacidade) + `InsurancePlanBadge` (vermelho quando vencido) e a barra de combustível. Mantenha a barra de aeronavegabilidade fina embaixo (informação de hoje). Selecionado: borda ciano.
  - Rodapé: "+ Adquirir aeronave (mercado de usados)" → `ShowMarketCommand` da janela.
- **Centro, cartão técnico:**
  - Cabeçalho: prefixo em selo ciano, modelo, subtítulo mono "Pátio · Célula {h} · {EngineClassText} · {LandingsCount} pousos" e uma 2ª linha mono com PAX, cruzeiro, alcance, MTOW e cabine (os chips de hoje). À direita: "✈ Translado" (`OpenFerryWindowCommand`) e "Definir para despacho" / "✓ Ativa no despacho" (`SetActiveCommand`, `IsActive`).
  - Faixa de status fina (`StatusText` + `StatusDetail`, borda `StatusBrush`), como hoje.
  - Grade 7 | 5: **diagrama** (§ 4.3) à esquerda; à direita, barras com rótulo, horas restantes e cor do vencimento (`Brush50h`...): óleo (`HoursUntilNext50hInspection` ÷ 12), anual (÷ 25), ignição (÷ 125, só `IsPiston`) e TBO (`EngineTboRemainingHours` ÷ TBO da classe). Rótulos de hoje (`OilChangeLabel` etc.).
  - "Serviços no pátio": aviso à direita ("n componentes não inspecionados" = `FilterUninspectedCount`, ou "Todas as peças inspecionadas") e uma grade de botões em 3 colunas: Walkaround (grátis), Troca de óleo, Inspeção anual, Revisão de ignição (só pistão) e Retífica, com os textos e comandos de hoje (`TextWalkaround`, `Text50h`...). Cada botão mantém `Tag` e `MouseEnter`/`MouseLeave` do realce das peças.
- **Centro, "Panes em aberto"**: o card de hoje no visual novo, entre o cartão técnico e a sanfona, só com `HasOpenDefects` (texto, NO-GO/DIFERIDA, botões).
- **Centro, "Subsistemas & componentes":**
  - Cabeçalho: título, legenda de 5 cores (íntegro verde, desgaste leve lima, atenção âmbar, crítico vermelho, não inspecionado cinza), `AirworthinessText`, filtros de hoje, "Expandir todas" / "Recolher todas" e "Reparar tudo" (`RepairAllText`).
  - Uma sanfona por grupo (`Components`): ponto da cor do grupo (§ 4.3), ícone e nome, pílulas de resumo (`SummaryPills`), "Serviço do grupo · $" (`RepairCommand`, se `CanRepair`) e a seta. `ComponentRowViewModel` ganha `[ObservableProperty] bool IsExpanded`: abre sozinho se o pior estado for `Broken`, `Red` ou `Yellow`; senão, fechado (o 1º grupo aberto se todos estiverem bons).
  - Peças em **1 coluna** (`FilteredParts`), como no protótipo: 4 blocos (lógica de hoje: ✖, "?", opacidade 45 %), nome + micro-ícone de origem, linha 2 mono com `LifeNote` / idade incerta / "Quebrada", e à direita "Trocar · $" (`ReplaceCommand`) ou a pílula "Requer ...". **Sem "Reparar" parcial e sem %.**
  - Avião sem peças (modo clássico): a sanfona mostra a barra por faixa de hoje dentro do grupo.
- **Direita, "Abastecimento no pátio":**
  - Aeródromo (`Location`), preço `FuelPricePerGallon`/gal e selo do `FuelType` (âmbar Jet, azul Avgas).
  - **Um tanque** com barra, gal e lbs (`FuelGallons`); "Planejado / máx." e o slider de hoje.
  - Atalhos +10 %, 50 % e Cheio (comando `SetFuelTargetCommand(string)` no wrapper; respeita o mínimo de hoje).
  - Custo e o botão de hoje (`RefuelButtonText`, `RefuelCommand`). Sem drenar.
- **Direita, "Seguro aeronáutico & casco"**: valor segurado (`HullValue`), selo `InsuranceStatusText`, os 3 planos clicáveis (rádio, nome, selo ATUAL, descrição, cobertura em ciano, $/mês em âmbar), botão `InsuranceButtonText` (`BuyInsuranceCommand`) e o cartão "Custo operacional estimado / hora" (`DocTotalPerHourText`, embaixo "Comb. $ + Retífica $" e `DocInsuranceMonthlyText`). Sem $/h de seguro.
- **Direita, "Configuração da cabine"**: o card de hoje, só com `HasConvertibleCabin`.
- Não usar "sandbox", não ter faixa de perfil do piloto e não ter modal de mercado.

### 4.2 Onde fica o que já existe (nada some)
| Hoje | Na tela nova |
|---|---|
| Data da carreira, contagem da frota | Cabeçalho da frota |
| Barra de aeronavegabilidade no cartão da frota | Barra fina no cartão |
| Chips da ficha técnica | Subtítulo e 2ª linha do cartão técnico |
| Voo de translado | Botão no cartão técnico |
| Faixa de status | Abaixo do cabeçalho técnico |
| Panes em aberto | Card entre o técnico e a sanfona |
| Aeronavegabilidade, condição geral, legenda, filtros, "Reparar tudo" | Cabeçalho da sanfona (a barra de condição geral vira o resumo de pontos do diagrama) |
| Ignição e retífica | Barras e botões do cartão técnico |
| Realce das peças pela inspeção | Mantido nos botões novos |
| Cabine conversível | Card na coluna direita |
| Perda total, hangar vazio | Sem mudança |

### 4.3 Diagrama (`Views/Controls/AircraftDiagram.xaml`, novo `UserControl`)
- `Viewbox` com um `Canvas` 320×170: grade de 20 px, eixo tracejado e a silhueta do protótipo (asa, fuselagem, estabilizador, hélice). Copie os `path` do SVG do protótipo (linhas 230-246) como `Path.Data`; traço `#38BDF8` a 45 %, preenchimento `#0F172A` a 85 %. **Uma silhueta para todos os modelos.**
- Um ponto por grupo presente em `Components` (DP `Groups`): anel r 9 + ponto r 5,5 na cor do grupo, com tooltip "nome · resumo" (`GroupCountsSummary`). Posições (do protótipo): Motor e lubrificação (64, 85); Seção quente (84, 85); Elétrica, ignição e instrumentos (105, 85); Trem (142, 116); Célula (155, 42). As posições ficam numa tabela em `HangarIcons.cs` (UI).
- **Cor do ponto:** `Broken`/`Red` → Red; `Yellow` → Amber; `Uncertain` → **Muted** (cinza, como o protótipo; diferente do ícone de hoje, que usa âmbar); `Worn` → Lime; `Green` → Green. Modo clássico: `Brush` do grupo. Exponha como `DiagramBrush` no `ComponentRowViewModel`.
- Clique no ponto: `IsExpanded = true` no grupo e `BringIntoView` do card dele.
- Anel pulsando só no vermelho (animação de opacidade simples); opcional.

### 4.4 Testes (parte 2)
- `HangarDiagramTests` (Domain ou UI sem janela): `DiagramState_UncertainViraCinza`, `DiagramState_PiorEstadoDoGrupo` (usa `Summarize`). Se a cor ficar só na UI, crie `PartHangarView.DiagramTone(PartDisplayState)` no Domain (enum `Green/Lime/Amber/Red/Gray`) e teste ali.
- Os testes existentes passam 100 %.

## 5. Fora do escopo
`SimTelemetry.cs`, `SimConnectService.cs`, `FlightMonitor.cs`, `ComponentFlightSession.cs`, `SimFailureActuator.cs`, `FlightService.cs`, `BriefingViewModel.cs`, o desgaste e as regras das peças (`PartWearEngine`, catálogos), preços de manutenção e de peças, `InsuranceService.CalculateMonthlyPremium` e os simuladores de carreira, a tela do Mercado, o quadro e o briefing. Fora também: dano parcial coberto pelo seguro, resgate AOG, prêmio por hora voada, renovação automática, "Reparar" parcial de peça, drenagem, tanques LH/RH, desenho por modelo de avião e a faixa de perfil do piloto.

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` com 0 erros; `dotnet test src/FlightCareer.Tests` 100 %, com os testes da § 3.6 (parte 1) e da § 4.4 (parte 2).
2. `missions_golden.json` **igual** nas duas partes.
3. Parte 1: num banco copiado de carreira salva, a 1ª abertura dá RETA de 30 dias aos aviões sem data; avião com seguro vencido (edite a data no banco de teste) não inicia o voo e mostra o motivo. Cole no relatório.
4. Parte 2: capturas do Hangar com avião com peças (C152) e um sem peças, com seguro ativo e vencido, grupo vermelho e grupo não inspecionado.
5. O relatório diz o que não foi testado no MSFS (início do voo com o simulador conectado).
6. `docs/CHANGELOG.md` (`## AAAA-MM-DD - Hangar EFB parte N (HANGAR-EFB-N) (Gemini)`); `docs/sistemas/economia-dificuldade.md` (seguro) e `manutencao-hangar.md` (tela) atualizados.
7. Um commit por parte: `feat(hangar): ... (HANGAR-EFB-1)` / `(HANGAR-EFB-2)`. `git add` só dos arquivos da tarefa.
