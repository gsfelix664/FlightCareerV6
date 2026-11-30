# Revisão BRIEF-EFB-2 — rodada 1 (Claude, 2026-11-29)

**Veredito do código: APROVADO**, aguardando o usuário conferir a tela. Commit revisado: `d78b202` em `feat/brief-efb-2`.

Conferido pelo revisor:
- `BriefingViewModel` (quente, linha a linha): `AcceptedContracts` (`BriefingContractItem`) montado depois das pernas e sequencial no contexto; expansão preservada por `Mission.Id`; `IsSelected` nas pernas; propriedades derivadas da barra notificadas em `UpdateSelectedLegWbAndFuel`. Saíram `CopyWandB*` e `IsWandBAlreadySynced`; `ChecklistItems`, `GatekeeperSummary*` e `CopyPreFlightWeightsCommand` ficam, porque o `DebugOverlayWindow.xaml` os usa.
- `FlightMapControl`: DP `SelectedLegNumber`; sem a DP (0), traço, opacidade e enquadramento continuam como antes; trocar a perna não reenquadra.
- XAML: sem "sandbox", sem slider, sem "Novo voo" e sem "Copiar W&B"; `ShowHangarCommand`, `SelectLegCommand`, `RemoveMissionCommand`, `CopyCoordinatesCommand` e `StartFlightCommand` ligados; checagem por `GateItems`; divisores como no quadro. Os estilos de rolagem foram para `Themes/Quadro.xaml` sem mudança (só a indentação).
- Build 0 erros, 1.553 testes (Gemini; o revisor compilou o app).

Decisão do usuário (2026-11-29): o `ScrollBar` implícito juntado no `App.xaml` vale para **o app todo**, e não só para o quadro e o briefing. A barra fina passa a ser o padrão do app.

Não testado: a tela (o usuário confere), o MSFS e o METAR ao vivo.
