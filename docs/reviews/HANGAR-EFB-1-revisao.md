# HANGAR-EFB-1 — Revisão (Claude, 2026-11-30)

## Rodada 1: APROVADO
- Commit `e030636`. Build ok, 1.573 testes (base 1.557 + 16 novos).
- `MainViewModel.cs` e `AppDbContext.cs` lidos no diff: só a injeção da fábrica de contexto, a checagem do RETA depois das panes NO-GO, a coluna nova e o `HasDefaultValue("basic")` (aceito: mantém os `INSERT` brutos dos testes antigos).
- Dados da checagem são frescos (`PilotRepository.GetAllAsync` limpa o cache do contexto). Prêmio com dificuldade aplicado uma vez só (`RunPaidServiceAsync`), igual ao texto do botão.
- `InsuranceService` e simuladores de carreira intactos; por isso o `career-stab` não foi rodado.
- **Não testado:** cartão de seguro na tela, diálogo "Seguro vencido (NO-GO)" e início de voo com o MSFS. Falta a conferência do usuário antes do merge.
