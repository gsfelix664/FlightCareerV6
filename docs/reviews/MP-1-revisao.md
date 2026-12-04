# MP-1 — Revisão (Claude, 2026-12-04)

**Veredito: APROVADO** (com uma correção do revisor, commit `56519da`).

- `ManifestScope`: conforme a spec (Trim, sem caixa, local vazio = todos a bordo, ignora não aceitos, ordem preservada, aviso singular/plural com no máximo 3 itens). 9 testes com textos exatos.
- `MainViewModel.StartFlight`: só as 4 travas e o `StartMonitoring` passaram a usar `flightMissions`. Nada mais mudou.
- `BriefingViewModel`: origem, divisão, totais, roteiro, economia e cartões usam `_flightMissions`; `LoadPilotAndAircraftContextAsync` continua com `AcceptedMissions`.
- **Correção do revisor:** no aceite, `ActiveMissions.Add` vinha antes de `IsAccepted = true`. O `Add` reconstrói o briefing, e o `Split` ignorava o contrato recém-aceito (o async do SQLite costuma terminar sem ceder a vez). A ordem foi invertida.
- Limites conhecidos: quando todos os contratos estão em outro aeródromo, o briefing mostra "Nenhum contrato aceito" junto do aviso amarelo; a rota que o overlay mostra antes do voo (`DebugOverlayViewModel`) ainda usa todos os aceitos.
- Não testado no app nem no MSFS.
