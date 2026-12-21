# UI-CARREIRA — Cartão de progresso e painel "Carreira" (nível, XP e fases)

**Branch:** feat/painel-carreira · **Commit:** pendente (commit único desta entrega) · **Data:** 2026-12-18

## Plano (antes de codar)
- Criar `PhaseProgress` (`PhaseRequirement`, `ForTarget`, `Compute`) no `Domain/Career` e os 7 grupos de testes em `PhaseProgressTests`.
- Criar o controle `LevelRing` (anel 52 px com arco de XP e nível centralizado) e `CareerViewModel` (apresentação pura com formatação pela cultura atual e arredondamento defensivo).
- Criar `CareerView` (trilha horizontal de 7 fases clicáveis, detalhe da fase selecionada e botão de homologação), substituir o cartão lateral em `MainWindow.xaml` e integrar `Career` / `ShowCareerCommand` / revalidação de `PromoteCompanyTierAsync` em `MainViewModel.cs`.
- Atualizar `docs/sistemas/xp-fases.md` e `docs/CHANGELOG.md`, validar build/testes filtrados e commitar na branch `feat/painel-carreira`.

## O que foi feito
- `src/FlightCareer.Domain/Career/PhaseProgress.cs`: adicionados `PhaseRequirement`, `PhaseTargetRequirements` e `PhaseProgress` (`ForTarget` e `Compute`), tratando fase 7 máxima, exigido zero e saldo negativo sem `NaN`.
- `src/FlightCareer.Tests/Career/PhaseProgressTests.cs`: adicionados os testes `Fase1_Parcial`, `LimiteExato`, `UmAbaixo`, `Fase7`, `SaldoNegativo`, `ExigidoZero` e `TodasAsFases` (14 casos no total).
- `src/FlightCareer.UI/Views/Controls/LevelRing.xaml(.cs)`: criado indicador circular de 52 px com trilho `#263545`, arco `#FFB300` e número do nível com `FontCardTitle`.
- `src/FlightCareer.UI/ViewModels/CareerViewModel.cs`: criado ViewModel somente de apresentação com requisitos do cartão (arredondando valor atual para baixo e exibindo apenas exigido + `✓` verde quando cumprido), faixa de 7 segmentos, nós da trilha das 7 fases, seleção de fase e detalhes do painel (faltantes arredondados para cima).
- `src/FlightCareer.UI/Views/CareerView.xaml(.cs)`: criado painel `Carreira & Homologação` com `ScrollViewer`, trilha clicável e acessível por teclado das 7 fases, cartão de detalhes, barras de requisitos e botão `Homologar fase N` restrito à próxima fase.
- `src/FlightCareer.UI/MainWindow.xaml`: substituído o cartão do piloto na barra lateral pelo novo layout compacto com `LevelRing`, botão de fase com faixa de 7 segmentos, requisitos da próxima fase (ou botão verde de homologação / "Fase máxima"), saldo, e adicionada a `views:CareerView` para `CurrentView = "Career"`.
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: adicionados `Career`, `ShowCareerCommand`, atualização de `Career` nos `On*Changed` de `ExperiencePoints`, `TotalHours`, `Balance`, `CareerPhase` (e em `InitializeForPilotAsync`), e revalidação de `PromoteCompanyTierAsync` via `PhaseProgress.Compute` sobre o piloto carregado do banco.
- `docs/sistemas/xp-fases.md` e `docs/CHANGELOG.md`: estado atual e registro da tarefa atualizados.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e `dotnet test src/FlightCareer.Tests` 100% — `BUILD_EXIT=0` (0 erros, 0 avisos nos arquivos novos), `TEST_EXIT=0` (2269/2269 aprovados, incluindo `PhaseProgressTests` e `TipografiaTests`).
- [x] `missions_golden.json` igual — verificado via `git status -s` (sem alteração fora do escopo).
- [x] Bindings XAML conferidos — nomes conferidos contra `CareerViewModel` e `MainViewModel`; `Mode=OneWay` aplicado em `ProgressBar.Value` e bindings de leitura.
- [x] Relatório declarando que a tela não foi vista rodando — registrado na seção `## Não testado`.
- [x] `docs/CHANGELOG.md` e `docs/sistemas/xp-fases.md` atualizados conforme spec.
- [x] Commit único `feat(ui): cartão de progresso e painel de carreira (UI-CARREIRA)` na branch `feat/painel-carreira`, sem push.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos nos arquivos criados/editados.
- `dotnet test src/FlightCareer.Tests`: 2269 aprovados, 0 falhas, 0 ignorados (`PhaseProgressTests`: 14 casos; `TipografiaTests`: aprovado).

## Não testado
- A tela (`MainWindow` com o cartão lateral e `CareerView`) **não foi vista rodando** no aplicativo WPF (renderização visual em 800 px de altura, interação de clique/teclado e fluxo completo com `PromoteCompanyTierAsync` no banco real não foram executados em runtime).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante. Para garantir a atualização do `CareerViewModel` também ao carregar um piloto cujo estado inicial coincide com os valores padrão dos campos do `MainViewModel` (ex.: `CareerPhase.Phase1_FlightSchool`, `0 XP`, `0 h`), `UpdateCareerProgress()` também é chamado ao fim das notificações de `InitializeForPilotAsync`.
