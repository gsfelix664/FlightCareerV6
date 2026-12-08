# H-4a — Revisão (Claude, 2026-12-08)

**Veredito: APROVADO** (commit `f25c6f8`, merge `a5abcf3`).

- `FlightService`: só `virtual` em `ProcessFlightFinishAsync`. `RecordingFlightService` guarda os mesmos objetos da chamada do monitor (lista de missões e `qualityService`) e repete pela base, sem regravar.
- `CareerSnapshot`: pagamentos por missão numa consulta agrupada; custo de manutenção com `PartReplacementPlanner.Plan` e `ComponentMaintenance.RepairCost`; classe econômica igual à do `HangarViewModel`; exceção registrada em `Invalid`.
- `FlightAuditor`: `saldo` com meio centavo (`<`), `horimetro_logbook` (1e-7 h; perda total exige só o piloto), `pecas_limites` e `custo_manutencao` com a regra "já estava no banco", `contrato_pago_uma_vez`, `contrato_falho`, `cenario_refinish`. Conferido linha a linha.
- Build 0 erros; `FlightCareer.TestPilot.Tests` 42 OK + 1 Skip (achado), rodado pelo revisor. Voos reais: 09h14 e 06h33 com 24 OK; 23h16 só as FALHA do B-12.
- `DisableTestParallelization` no assembly de testes: justificado (mesmo nome de blackbox entre classes).
- **Achado:** `--chaos refinish` mostra que a 2ª finalização paga o contrato de novo, grava outro voo e soma horas (voo de 09h14: +R$ 1.124,44, +0,62 h). Aberto como B-13.
- Não testado no MSFS ao vivo.
