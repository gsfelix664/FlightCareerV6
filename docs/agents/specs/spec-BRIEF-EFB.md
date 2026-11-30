# Spec BRIEF-EFB — Briefing no estilo EFB (2 partes)

> Plano e decisões do usuário: `docs/plans/briefing-efb.md` (§ 2, § 5 e § 6: coluna direita no visual da captura do usuário). Duas tarefas em sequência, um branch e um commit cada:
> - **BRIEF-EFB-1** (`feat/brief-efb-1`): lógica pura no Domain, testes e propriedades novas no `BriefingViewModel`. Sem mudar a tela.
> - **BRIEF-EFB-2** (`feat/brief-efb-2`, sai do `feat/brief-efb-1`): a tela nova (`BriefingView.xaml`) e o destaque da perna no mapa.
> Base: o `feat/quadro-mapa-5d` (ou a base `feat/component-health-system`, se ele já estiver integrado). Ele muda `MainViewModel.cs` e `FlightMapControl`: não saia de um ponto anterior.
> **Arquivos quentes:** `BriefingViewModel.cs` e `MainViewModel.cs`. Leia cada um inteiro antes de editar e mexa só no que esta spec diz.

## 1. Objetivo
Refazer o briefing no layout do protótipo `flightcareer_efb_briefing_despacho_pr_voo.html` (Área de Trabalho do PC de casa), com as decisões do usuário de 2026-11-29.

## 2. Fatos já levantados (não redescobrir)
- Gatekeeper atual: `BriefingViewModel.ValidatePreFlightConditions()` (~linha 617). São 4 itens em `ChecklistItems` (`PreFlightCheckItem`): modelo, localização, payload e combustível. Todos bloqueiam (`CanStartFlight`).
  - Tolerâncias: combustível `|Δ| ≤ max(1 gal, 2 %)`; payload `|Δ| ≤ max(15 lbs, 2 %)`.
  - O payload do simulador é `TOTAL WEIGHT − EMPTY WEIGHT − combustível`.
  - O modelo é conferido por `IsAircraftMatching(simTitle, hangarModel)`.
  - O aeródromo é o mais próximo até 5 NM (`_nearestAirportICAO` / `_nearestAirportMsfsIdent`, texto `NearestAirportInfo` = "IDENT - Nome").
- Durante o monitoramento (`IsMonitoring`), o gatekeeper fica todo verde, com textos de voo. **Manter esse comportamento.**
- Pernas: `RouteLegs` (`FlightLegModel`). Cada perna tem `LegNumber`, `OriginICAO` e `DestinationICAO`, `DistanceNM`, `EteFormatted`, `OnboardPax`, `LegPayloadLbs`, `TakeoffWeightLbs`, `MtowPercent`, `ActionSummary`, `InfoCard`, `CoordinatePoints` e `AssociatedMission`. O planejamento fica em `Domain/Missions/BriefingLegPlanner.cs`.
- Contratos: `AcceptedMissions` (`Mission`: `Title`, `SubId`, `OriginICAO`/`DestinationICAO`, `PayloadLbs`, `RewardMoney`, `PassengerCount`, `CargoWeightLbs`). O tipo de voo exibido no quadro é `MissionCatalog.Shared.Get(SubId)?.Name` (`MissionDisplayItem.cs:475`).
- Descartar contrato: `MainViewModel.RemoveMissionCommand` (o "✕" de hoje fica por perna, mas remove a missão).
- Botões de hoje: "Iniciar" (`MainViewModel.StartFlightCommand` + `StartFlightButtonText`, que vira "CANCELAR VOO" durante o monitoramento), "Copiar W&B" (`CopyPreFlightWeightsCommand`) e "Novo voo" (`ShowBriefingCommand`, no cabeçalho).
- XP: `Domain/Xp/XpCalculator.Estimate(...)` (~linha 212) é o voo neutro (realismo e qualidade 1,0, mais o bônus "aceitável" do prazo). Limites em `Infrastructure/Data/xp_rules.json`: `realism.max` 1,2; `quality.max` 1,15. O prazo está em `XpDeadline.Compute(dist, speed, isUrgent, isLocal)` e dá `OnTimeBonusXp` (normal ou urgente). O cálculo do quadro está em `MissionDisplayItem.cs:470-495`: siga a mesma escolha de velocidade, pernas e urgência.
- Despesas do voo: `GroundServiceCalculator.Calculate(FeeContext)` × `DifficultyEconomy.For(pilot.Difficulty).CostMultiplier`, como em `FlightService.cs:377-400`. **O combustível não é despesa** (é pago no Hangar; decisão de 2026-11-21).
- METAR: `UI/Services/MetarService.GetMetarAsync(icao)` → `MetarInfo` (`RawMetar`, `FlightCategory`, `CategoryColor`, `WindDir`, `WindSpeedKt`, `WindGustKt`, `VisibilityStr`, `TempC`, `AltimeterHpa`, `IsNearestStation`, `NearestStationIcao`, `FormattedSummary`). O `MainViewModel` já o recebe (`_metarService`). O `BriefingViewModel` é criado em `MainViewModel.cs:294`.
- Pistas: `Domain/Entities/Runway` tem só `AirportIdent`, `LengthFt`, `WidthFt`, `Surface` e `IsLighted`. **Não tem rumo nem designador**, portanto **não há cálculo de vento cruzado** (fica fora, dito na tela só como vento do METAR).
- SimConnect: **não há SimVar com o nome da vaga** (o SDK 2024 só tem `ATC ON PARKING SPOT`, booleano). O item mostra só o aeródromo. **Não adicione SimVar** (`SimTelemetry`/`SimConnectService` ficam intactos).
- Visual do quadro novo (5A–5D): estilos `QuadroScrollThumb`, `QuadroScrollPage` e `ScrollBar` implícito em `Views/MissionsView.xaml` (~linhas 100-135), cores de cartão `#141C24`/`#263545`, fontes JetBrains Mono para números.
- Mapa: `Utils/FlightMapControl.xaml.cs` já desenha `RouteLegs` (ciano `#00E5FF`) e tem `RangeRingNm`. Não tem perna selecionada.
- O `BriefingViewModel` usa um `AppDbContext` longo (legado). Código novo de leitura usa o mesmo `_context` só para ler pistas e piloto (não grave nada).

## 3. BRIEF-EFB-1 — lógica e ViewModel
### 3.1 Domain (novo, com testes)
1. `Domain/Missions/PreFlightGate.cs`:
   - `enum GateStatus { Ok, Warning, Fail, Pending }`
   - `record GateItem(string Key, string Title, string Detail, GateStatus Status)`
   - `record GateResult(IReadOnlyList<GateItem> Items, int PassedCount, bool CanStart, string BlockReason)`
   - `static GateResult Evaluate(GateInput i)`, com `GateInput`: `Connected`, `AircraftOk`, `HangarModel`, `SimTitle`, `AirportOk`, `ExpectedAirport`, `SimAirportText`, `PayloadOk`, `FuelOk`, `PlannedPayloadLbs`, `SimPayloadLbs`, `PlannedFuelGal`, `SimFuelGal`.
   - **4 itens**, nesta ordem. O SimConnect **não** é item (plano § 6.7): fica só no status do topo da tela principal.
     - `aircraft` ("Aeronave carregada no simulador"): Ok (verde) quando bate com o Hangar, **Fail (vermelho) quando diverge**, Pending sem dados. O detalhe é o `SimTitle`.
     - `airport` ("Posição no pátio"): o detalhe é **só o ICAO** atual (`SimAirportText` passa a ser o ident, ex.: "SBMT"; "Fora de aeródromo" quando não há). Ok, Fail ou Pending.
     - `payload` ("Payload e PAX"): detalhe com o planejado separado e o lido do sim: "PAX 2 (340) · Piloto 170 · Carga/bag. 120 = 630 lbs · sim 630". **Warning** (amarelo) quando diverge, com a diferença no fim ("+40 lbs"). `GateInput` ganha `PlannedPax`, `PlannedPaxLbs`, `PilotLbs` e `PlannedCargoLbs`.
     - `fuel` ("Combustível"): detalhe "Plano 112 gal · sim 110,5 gal". **Warning** (amarelo) quando diverge, com a diferença no fim ("−3,0 gal").
   - Desconectado: os 4 itens = Pending, com o detalhe "Aguardando simulador".
   - `CanStart` só conectado e com os 4 Ok (**payload e combustível amarelos bloqueiam**, decisão do usuário). `PassedCount` = número de Ok.
   - `BlockReason`: a primeira falha, nesta prioridade: desconectado › modelo › aeródromo › combustível › payload. Use textos equivalentes aos de hoje (`GatekeeperBlockedReason`).
   - As tolerâncias continuam no VM (não mude os valores).
2. `Domain/Missions/BriefingEconomy.cs`: `static BriefingEstimate Estimate(IEnumerable<BriefingContractInput> contracts, IEnumerable<BriefingLandingInput> landings, double costMultiplier)`.
   - `BriefingContractInput(double RewardMoney, int XpNormal, int XpBest)`; `BriefingLandingInput(int Tier, string Icao, double MtowLbs, int PaxDelivered, bool DeliversMission)`.
   - Resultado: `Gross` = Σ recompensas; `Expenses` = Σ por pouso de `GroundServiceCalculator.Calculate(new FeeContext(...){ parkedGameHours: 0 })`, somando só as linhas `Total > 0`, × `costMultiplier`, arredondado a 2 casas como no `FlightService`; `Net = Gross − Expenses`; `XpNormal` = Σ `XpNormal`; `XpBest` = Σ `XpBest`.
3. `XpCalculator.EstimateBest(...)`: mesmos parâmetros de `Estimate` mais `bool isUrgent`. Retorna `baseXP × mType × r.Realism.Max × r.Quality.Max + melhor bônus de pista + bônus "no prazo"` (`OnTimeBonusNormal`/`Urgent` de `r.Bonuses`, os mesmos que `XpDeadline` usa).
   - Em voo local ou circuito, onde `XpDeadline.Compute` devolve `null`, entra o mesmo bônus que `Estimate` usa (`AcceptableTimeBonus`).
   - **Não mude `Estimate`** (o quadro e o snapshot dependem dela).
4. `Domain/Missions/FuelEndurance.cs` (plano § 6.5): `static FuelEnduranceResult Compute(double fuelGal, double tankGal, double gph, double cruiseKts, double legNm, double pricePerGal)`.
   - Sem consumo ou cruzeiro, use `MissionDispatchEstimator.DefaultFuelGph` / `DefaultCruiseKts`.
   - `EnduranceHours = fuelGal / gph`; `RangeNm = EnduranceHours × cruiseKts`; `TankPercent = fuelGal / tankGal` (0 sem tanque).
   - `LegFuelGal = (legNm / cruiseKts) × gph`; `FuelCost = LegFuelGal × pricePerGal` (custo do combustível gasto na perna; decisão do usuário, plano § 6.9).
   - `LegFitsWithReserve = fuelGal ≥ LegFuelGal + gph × MissionDispatchEstimator.ReserveHours`.

### 3.2 `BriefingViewModel.cs` (quente)
1. Construtor: novo parâmetro `MetarService metarService` no fim. Em `MainViewModel.cs:294`, passe `_metarService` (é a única linha a mudar no `MainViewModel`).
2. Em `ValidatePreFlightConditions()`, no caso de despacho:
   - Depois de calcular `connectionOk`, `aircraftOk`, `locationOk`, `fuelOk` e `payloadOk` (sem mudar as contas), monte o `GateInput`, chame `PreFlightGate.Evaluate` e preencha `GateItems` (nova `ObservableCollection<GateItemView>` com `Title`, `Detail`, `Status`, `IconText` ✓/!/✕/…, `Color`) e `GateCounterText` ("n / 4 OK").
   - `CanStartFlight = result.CanStart` e `GatekeeperBlockedReason = result.BlockReason`.
   - Mantenha `ChecklistItems` e as demais propriedades até a parte 2 (a tela de hoje ainda as usa).
   - No caso de monitoramento: os 4 `GateItems` Ok, com os detalhes de voo de hoje.
3. Economia e XP: em `RebuildItineraryAndValidateAsync`, depois de montar `RouteLegs`, calcule com `BriefingEconomy.Estimate` e exponha `FooterGrossText`, `FooterExpensesText`, `FooterNetText`, `FooterXpText` ("≈ 140 XP") e `FooterXpBestText` ("até ≈ 200 XP").
   - Os textos de dinheiro seguem o formato usado no quadro.
   - O XP de cada contrato usa a mesma regra do `MissionDisplayItem`; o "melhor" usa `EstimateBest`.
   - Pousos: uma entrada por perna, com `Tier` do aeroporto de destino (padrão 4), `PaxDelivered` da perna e `DeliversMission` quando a perna entrega contrato.
   - O piloto e a dificuldade vêm do `_context` (leitura).
4. Seleção de perna: `[ObservableProperty] FlightLegModel? SelectedLeg`. Ao reconstruir as pernas, seleciona a 1ª (ou mantém a de mesmo `LegNumber`). Comando `SelectLegCommand(FlightLegModel)`.
5. Meteorologia da perna selecionada: ao mudar `SelectedLeg`, busque `GetMetarAsync` da origem e do destino (cancele a busca anterior com `CancellationTokenSource`) e exponha `OriginWeather` e `DestWeather` (`LegWeatherView`).
   - `LegWeatherView` tem `Icao`, `RawMetar`, `Category`, `CategoryColor`, `WindText` ("240° 12 kt G20"), `VisibilityText`, `QnhText` ("QNH 1013") e `RunwayText`.
   - `RunwayText` é a pista mais longa do aeródromo em `Runways` (`AirportIdent`): "Pista 4.200 ft · asfalto · iluminada"; sem pista, "Pista sem dados".
   - Sem METAR: "METAR indisponível". Erro: `Debug.WriteLine`, nunca `catch {}` silencioso.
7. W&B da perna e combustível (plano § 6.2 a 6.5), recalculados ao mudar `SelectedLeg` ou o combustível do Hangar:
   - `WbLegTitle` ("Cálculo para LEG 1 (SBSJ ➔ SBSP)"), `WbTowLbs` (`SelectedLeg.TakeoffWeightLbs`), `WbMtowPercent`, `WbOewLbs`, `WbPayloadLbs` (`SelectedLeg.LegPayloadLbs`), `WbFuelLbs` e as frações de cada segmento (0–1, sobre o MTOW) para a barra.
   - `WbEnvelopeOk` (TOW ≤ MTOW) e `WbEnvelopeText` ("DENTRO DO ENVELOPE" / "ACIMA DO MTOW"). **Não entra no `CanStartFlight`.**
   - Combustível: `FuelOnboardText` ("750 lbs (112 gal)"), `FuelTypeText` ("Jet-A1"/"Avgas"), `FuelTankFraction`, `EnduranceText` ("02h 02m"), `RangeText` ("355 NM"), `FuelCostText` (formato de dinheiro do quadro) e `FuelRangeWarning` (texto quando `!LegFitsWithReserve`, senão vazio).
   - Fontes: `HangarAircraftFuel`, o `AircraftType` da aeronave ativa (`FuelTankGallons`, `FuelConsumptionGPH`, `CruiseSpeedKts`, `FuelType`), o preço por `FuelPriceService.GetCurrentPrice(fuelType, tier da origem)`.
   - Para o item `payload` da checagem: os pesos separados da perna 1 (PAX × 170, piloto 170, carga + bagagem), os mesmos números de hoje.
8. Remova `CopyPreFlightWeightsCommand` e as propriedades `CopyWandB*` / `IsWandBAlreadySynced` **só na parte 2**, junto com o botão.

### 3.3 Testes (parte 1)
- `PreFlightGateTests`:
  - `Evaluate_Desconectado_QuatroPendingNaoPodeIniciar` (motivo "desconectado"; nenhum item de SimConnect)
  - `Evaluate_TudoOk_QuatroOkPodeIniciar`
  - `Evaluate_PayloadDivergente_WarningBloqueia` (com `CanStart == false` e o motivo do payload)
  - `Evaluate_CombustivelDivergente_WarningComDiferenca`
  - `Evaluate_ModeloErrado_FailComPrioridadeSobreAeródromo`
  - `Evaluate_ContagemPassed`
  - `Evaluate_PayloadSeparadoNoDetalhe` e `Evaluate_AeroportoSoIcao`
- `FuelEnduranceTests`:
  - `Compute_AutonomiaEAlcance` (112 gal, 55 GPH, 175 kt → 2,04 h e ≈ 356 NM)
  - `Compute_SemConsumo_UsaPadrao`
  - `Compute_PernaSemReserva_NaoCabe`
  - `Compute_CustoDaPerna`
- `BriefingEconomyTests`:
  - `Estimate_SomaRecompensasEXp`
  - `Estimate_TaxasPorPousoComMultiplicador` (o valor esperado vem de `GroundServiceCalculator`)
  - `Estimate_SemPousos_DespesaZero`
- `XpCalculatorTests`:
  - `EstimateBest_MaiorQueEstimate`
  - `EstimateBest_UrgenteDaMaisQueNormal`
  - `EstimateBest_VooLocal_SemPrazo`

## 4. BRIEF-EFB-2 — tela
### 4.1 Layout (`BriefingView.xaml`, reescrever)
- Linhas: conteúdo `*` e rodapé `Auto`. **Sem cabeçalho**: o "Novo voo" sai (decisão do usuário), e o resumo de rota, NM e ETE vai para o cabeçalho do roteiro.
- Colunas `25* | 45* | 30*`, com os divisores `GridSplitter` iguais aos do quadro (5D), se forem simples de copiar. Se não forem, colunas fixas, dito no relatório.
- **Esquerda**, em 2 painéis empilhados, cada um com rolagem fina:
  - **(A) "Contratos aceitos (n)"**, em cartões:
    - Linha 1: `#n` + selo do tipo de voo + "Descartar ✕" (`RemoveMissionCommand`).
    - Linha 2: caixa com `ORIGEM ➔ DESTINO` (origem âmbar `#FFB300`, destino branco) e o peso em lbs à direita.
    - Linha 3: título ou carga à esquerda e o pagamento em verde `#00E676` à direita.
    - Clicar no cartão expande o cartão "Informação" (`InfoCard`) e as coordenadas copiáveis (`CopyCoordinatesCommand`), que **continuam existindo**.
  - **(B) "Roteiro multi-leg"**, com o total de NM e o ETE no cabeçalho. Por perna:
    - Selo `LEG n` (ciano quando é a `SelectedLeg`), rota e `NM • ~ETE`.
    - Caixa com `ActionSummary` (desembarque e embarque) e "Payload na etapa: X lbs (n PAX)".
    - Nó final "Destino final".
    - Clicar seleciona (`SelectLegCommand`). Sem "✕" por perna (o descarte fica no contrato).
- **Centro:** o mapa em cima (`*`) e "Meteorologia & pista" embaixo, **baixa** (Auto, ~170 px, para o mapa ficar mais quadrado).
  - Em "Meteorologia & pista", dois cartões lado a lado (origem | destino da perna selecionada): ICAO + selo da categoria colorido, METAR cru em mono e pequeno (até 2 linhas, com tooltip), vento, visibilidade, QNH e `RunwayText`.
- **Direita** (visual da captura do usuário, plano § 6; sem a faixa de status do topo da captura):
  - Painéis: fundo `#111A24`, borda `#223041`, cantos 12, título em caixa alta com uma barra de acento vertical à esquerda (âmbar `#FBBF24` no W&B, verde `#34D399` na checagem); números em JetBrains Mono.
  - **"Weight & Balance"**:
    - Subtítulo `WbLegTitle` com a rota em ciano; à direita, o selo `WbEnvelopeText` (contorno e texto verdes `#34D399` ou vermelhos `#F87171`). Só informa: não bloqueia.
    - Linha "Peso total decolagem (TOW):" com `WbTowLbs` grande e "/ MTOW lbs (n %)" (o % em verde, ou vermelho acima de 100).
    - Barra segmentada arredondada (altura ~10): OEW `#4B5563`, payload `#22D3EE`, combustível `#FBBF24`, fundo escuro até o MTOW; legenda embaixo "■ OEW 4.730 · ■ PAY 960 lbs · ■ FOB 750 lbs".
    - Sub-cartão "Combustível a bordo (`FuelTypeText`)" com `FuelOnboardText` em âmbar à direita; barra fina do nível do tanque (`FuelTankFraction`, **só leitura**, sem slider); botão contornado "Ir ao Hangar · abastecer ou trocar aeronave" (`DataContext.ShowHangarCommand` com `RelativeSource AncestorType=Window`, mesmo padrão do `RemoveMissionCommand`); divisor; 3 colunas com rótulo pequeno em caixa alta e valor em mono: AUTONOMIA (branco), ALCANCE EST. (ciano), CUSTO COMB. (âmbar). `FuelRangeWarning`, quando houver, numa linha âmbar embaixo.
  - **"Telemetry gatekeeper (SimConnect)"**, subtítulo "Validação pré-voo em tempo real com o MSFS"; contador `GateCounterText` num selo (verde em 4/4, âmbar no resto). Uma linha-cartão por `GateItems`: círculo com ✓ verde, ! âmbar ou ✕ vermelho, título em branco e detalhe em mono pequeno colorido; borda e fundo tingidos pela cor do status (o item amarelo fica com borda âmbar, como na captura).
- **Rodapé:** à esquerda, Bruto, Despesas (vermelho), Líquido (verde) e XP. O XP mostra `FooterXpText` com `FooterXpBestText` menor embaixo, e um tooltip: "Estimativa de voo normal. O máximo exige pouso suave, realismo completo e chegada no prazo; partida automática tira 10 %."
  - À direita, **só** o botão "Iniciar monitoramento de voo" (`StartFlightCommand`, texto `StartFlightButtonText`): verde com `CanStartFlight`, cinza com cadeado e o `GatekeeperBlockedReason` ao lado quando bloqueado; durante o monitoramento, o texto de hoje ("CANCELAR VOO").
- Remover da tela: o card da aeronave ativa, a comparação plano × simulador em 2 colunas, o botão "Copiar W&B" e o "Novo voo". No VM, remova `CopyPreFlightWeightsCommand`, `CopyWandB*` e `IsWandBAlreadySynced`, e também `ChecklistItems`/`GatekeeperSummary*` se não sobrar uso (confira com grep).
- **Não usar a palavra "sandbox"** nem a faixa de simulação de estados. Sem a faixa de perfil e aeronave no topo.
- Estilos de rolagem: mova `QuadroScrollThumb`, `QuadroScrollPage` e o `ScrollBar` do quadro para `Themes/Quadro.xaml`, junte em `App.xaml` e tire de `MissionsView.xaml`. O quadro tem de ficar **idêntico**: confira com o app aberto.

### 4.2 Mapa (`FlightMapControl.xaml.cs`)
- Nova DP `SelectedLegNumber` (int, padrão 0 = nenhuma). Ao mudar, redesenha: a perna com esse `LegNumber` fica com traço 3,5 e opacidade 1; as outras, 1,8 e opacidade 0,45.
- Quem não usa a DP (os outros usos do controle) não muda. No briefing: `SelectedLegNumber="{Binding SelectedLeg.LegNumber}"`.

### 4.3 Testes (parte 2)
Não há lógica nova de Domain. Os testes existentes passam 100 %.

## 5. Fora do escopo
`SimTelemetry.cs`, `SimConnectService.cs`, `FlightMonitor.cs`, `ComponentFlightSession.cs`, `SimFailureActuator.cs`, `FlightService.cs`, `XpCalculator.Estimate`, `BriefingLegPlanner`, as tolerâncias de peso e combustível, o abastecimento (continua no Hangar), o quadro (`MissionsView`, exceto mover os estilos) e o banco (sem coluna nova). Fora também os extras do protótipo: perfil do piloto, aeronave designada, sandbox, vento cruzado por pista e anel de alcance pelo combustível.

## 6. Critérios de aceite
1. `dotnet build src/FlightCareer.slnx` com 0 erros; `dotnet test src/FlightCareer.Tests` 100 %, com os testes da § 3.3 na parte 1.
2. `missions_golden.json` **igual** nas duas partes.
3. Parte 2: capturas da tela do briefing (com e sem simulador, ou com o modo Debug) e do quadro antes e depois de mover os estilos, no relatório.
4. O relatório diz o que não foi testado no MSFS (os itens da checagem com o simulador real e o METAR ao vivo).
5. `docs/CHANGELOG.md` (`## AAAA-MM-DD - Briefing EFB parte N (BRIEF-EFB-N) (Gemini)`); `docs/sistemas/missoes-quadro.md` (briefing) e `xp-fases.md` (`EstimateBest`) atualizados.
6. Um commit por parte: `feat(briefing): ... (BRIEF-EFB-1)` / `(BRIEF-EFB-2)`. `git add` só dos arquivos da tarefa.
