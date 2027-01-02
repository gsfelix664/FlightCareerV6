# HUD-UNICO — Objetivos e avisos dentro do HUD

**Branch:** feat/hud-unico · **Commit:** (commit único desta tarefa) · **Data:** 2027-01-02

## Plano (antes de codar)
- Criar regras puras `HudMessageRules` em `FlightCareer.Domain/Utils/` e o estado compartilhado `HudPresence` na UI (singleton).
- Estender `WindowPositionStore` para lembrar `mode` sem criar posição `0,0` falsa nem perder posição/modo.
- Extrair `AlertToastList` e `ObjectiveList` para `Views/Controls/` (comandos via `AncestorType=UserControl`) e reutilizá-los nas janelas separadas e no HUD.
- Atualizar `AlertOverlayService` e `ObjectiveCardService` para ceder espaço ao HUD quando visível e fixado, mantendo segurança no encerramento do app e fallback `AppMessageBox`.
- Integrar faixa de avisos, lista de objetivos (Expandido e aba VOO do Tablet), opacidade mínima de `0,90` com aviso, hook `WM_MOUSEACTIVATE` sobre a faixa, modo lembrado e reutilização da janela do HUD (`ShowOrActivate`).
- Adicionar testes unitários em `FlightCareer.Tests` e `FlightCareer.TestPilot.Tests`, atualizar `docs/sistemas/hud.md` e `docs/CHANGELOG.md`, validar build/testes e commitar.

## O que foi feito
- `src/FlightCareer.Domain/Utils/HudMessageRules.cs`: regras puras `HostsMessages`, `DecideCard` (com enum `ObjectiveCardAction`) e `EffectiveOpacity` (`AlertMinOpacity = 0.90`).
- `src/FlightCareer.UI/Services/HudPresence.cs`: singleton da thread da UI com `IsHosting`, `Changed` (disparado só na mudança) e `Update(visible, topmost)`.
- `src/FlightCareer.UI/Services/WindowPositionStore.cs`: `WindowPositionItem.Left`/`Top` tornaram-se `double?` (omitidos se nulos) e ganhou `Mode` (`"mode"`, omitido se nulo); adicionados `TryGetMode` e `SaveMode` preservando posição sem criar `0,0` falsa; `Save` preserva `Mode`; escrita atômica extraída para `PersistLocked`.
- `src/FlightCareer.UI/Services/AlertOverlayService.cs`: expõe `ViewModel`, recebe `HudPresence?` opcional, centraliza visibilidade em `SyncWindowVisibility` (mostra só se há avisos e o HUD não hospeda), reavalia em `HasToastsChanged` e `HudPresence.Changed` via `Dispatcher.BeginInvoke` ignorando shutdown e mantém o fallback `AppMessageBox`.
- `src/FlightCareer.UI/Services/ObjectiveCardService.cs`: expõe `ViewModel`, recebe `HudPresence?` opcional, usa `HudMessageRules.DecideCard` apenas no timer de 1 s (não assina `HudPresence.Changed`), chama `SetEmpty` ao fim do voo e atualiza o VM quando monitorando e (janela visível ou HUD hospedando).
- `src/FlightCareer.UI/Views/Controls/AlertToastList.xaml(.cs)` e `ObjectiveList.xaml(.cs)`: extraídos sem alteração visual; comandos do aviso ajustados para `AncestorType=UserControl`; cabeçalho do aviso em `Grid` (`Auto`/`*`/`Auto`) para ellipsis em 340 px mantendo visual no 460 px.
- `src/FlightCareer.UI/Views/AlertOverlayWindow.xaml` e `ObjectiveCardWindow.xaml`: passam a reutilizar `AlertToastList` e `ObjectiveList` (único template de cada no projeto).
- `src/FlightCareer.UI/ViewModels/DebugOverlayViewModel.cs`: recebe `AlertOverlayService?` e `HudPresence?` opcionais; carrega modo salvo no construtor (fallback `Expanded`) e grava em `OnDisplayModeChanged`; expõe `AlertOverlayViewModel`, `ObjectiveCardViewModel`, `HasAlerts`, `IsHostingMessages`, `ShowAlertBanner` e `EffectiveWindowOpacity`; `SetWindowVisible` e `OnIsTopmostChanged` atualizam `HudPresence`; em `OnSimDataReceived` notifica mudanças de `IsMonitoring`.
- `src/FlightCareer.UI/Views/DebugOverlayWindow.xaml(.cs)`: opacidade ligada a `EffectiveWindowOpacity`; nova linha `Auto` entre cabeçalho e conteúdo para `AlertBannerHost`/`AlertScrollViewer` (no Tablet `MaxHeight` 170 com rolagem até o aviso mais novo); Expandido e aba `VOO` do Tablet usam `ObjectiveList` no bloco `CONTRATO` (visível só em voo monitorado), Compacto mantido; hook `WM_MOUSEACTIVATE` → `MA_NOACTIVATE` apenas com cursor sobre `AlertBannerHost` (sem `WS_EX_NOACTIVATE` na janela inteira); `MainBorder_MouseLeftButtonDown` ignora cliques em `AlertToastList`/`ButtonBase` e `FindVisualParent` trata `self` e árvore lógica; método estático `ShowOrActivate` reutiliza a janela aberta.
- `src/FlightCareer.UI/App.xaml.cs`: registrado `services.AddSingleton<Services.HudPresence>();` (única mudança).
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs` (`ShowOverlay`) e `src/FlightCareer.UI/ViewModels/DebugViewModel.cs` (`OpenOverlay`): passam a chamar `DebugOverlayWindow.ShowOrActivate`.
- `src/FlightCareer.Tests/UI/TipografiaTests.cs`: adicionados `Views/Controls/AlertToastList.xaml` e `Views/Controls/ObjectiveList.xaml` em `XamlExcecoes` (controles extraídos dos overlays já excecionados).
- `docs/sistemas/hud.md` e `docs/CHANGELOG.md`: documentado o comportamento atual.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros; `FlightCareer.Tests` e `FlightCareer.TestPilot.Tests` 100 % — ver seção "Build e testes".
- [x] `missions_golden.json` igual — `git diff -- src/FlightCareer.Tests/Missions/missions_golden.json` vazio.
- [x] Um só template de aviso e um só de lista de objetivos no projeto — busca em `src/FlightCareer.UI/*.xaml` retornou apenas `Views/Controls/AlertToastList.xaml` (`Toasts`) e `Views/Controls/ObjectiveList.xaml` (`Missions` e `Objectives`).
- [x] Não abrir o app nem o simulador; declarado "não testado no MSFS e não visto no app aberto".
- [x] `docs/CHANGELOG.md` (`## 2027-01-02 - Objetivos e avisos dentro do HUD (HUD-UNICO) (Gemini)`) e `docs/sistemas/hud.md` atualizados.
- [x] Um commit: `feat(hud): junta objetivos e avisos no HUD (HUD-UNICO)`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0 Error(s)`, 0 avisos novos nos arquivos da tarefa (avisos pré-existentes apenas em código legado não tocado).
- `dotnet test src/FlightCareer.Tests --no-build`: `2518` aprovados, `0` falhas, `0` ignorados. Novos testes em `src/FlightCareer.Tests/Utils/HudMessageRulesTests.cs`:
  - `HostsMessages_ReturnsTrueOnlyWhenVisibleAndTopmost` (4 casos)
  - `DecideCard_FlightStart_RespectsHosting`
  - `DecideCard_FlightEnd_AlwaysHides`
  - `DecideCard_DuringFlight_ReactsToHostingTransitions`
  - `DecideCard_NotMonitoring_IgnoresHostingChanges`
  - `EffectiveOpacity_EnforcesMinimumOnlyWithAlerts` (3 casos)
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: `219` aprovados, `0` falhas, `0` ignorados. Novos testes:
  - `WindowPositionStoreTests`: `Save_AfterSaveMode_PreservesMode`, `SaveMode_AfterSave_PreservesPosition`, `LegacyJsonWithoutMode_LoadsPositionAndReportsNoMode`, `SaveModeOnly_DoesNotCreateFakeZeroPosition`
  - `HudPresenceTests`: `Changed_FiresOnlyWhenHostingStateChanges`

## Não testado
- Não testado no MSFS e não visto no app aberto.
- Comportamento visual da faixa de avisos nos três modos (quebra de linha em 340 px, `ScrollViewer` de 170 px e rolagem automática no Tablet).
- Hook `WM_MOUSEACTIVATE` → `MA_NOACTIVATE` sobre a faixa de avisos com foco no MSFS e foco normal nos campos de texto fora da faixa.
- Transição real das janelas separadas (`AlertOverlayWindow` e `ObjectiveCardWindow`) ao abrir/fechar/desafixar o HUD e durante o encerramento do aplicativo.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante.
- Nota: em `AlertToastList.xaml`, o cabeçalho do toast trocou `StackPanel Orientation="Horizontal"` + `MaxWidth="320"` no título por `Grid HorizontalAlignment="Left"` com colunas `Auto`/`*`/`Auto` para que o título trunque com reticências corretamente tanto no HUD (340 px) quanto na janela separada (460 px), sem mudar cores, fontes ou espaçamentos.
