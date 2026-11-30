# ESCALAS-PROG — Revisão (Claude, 2026-11-30)

## Rodada 1: CORRIGIR
Build e testes ok (1.574). Escopo e arquivos quentes conferidos.

1. **Violações se perdem entre voos.** Se a violação de reabastecimento (`RefuelViolationDetected`) ou de ordem (`OrderViolationDetected`) acontece num voo que termina em pouso intermediário, o `ProgressData` não a guarda: o voo seguinte começa limpo (e a base de combustível já é a reabastecida), e a missão paga no pouso final.
   - `MissionProgress` ganha, **no fim**, campos opcionais `bool RefuelViolation = false`, `bool OrderViolation = false`, `string? FailureReason = null` (JSON antigo continua válido).
   - `Merge`: violação nunca é esquecida (OU com o anterior; mantém o primeiro motivo). Só missões multi-escala recebem os valores do tracker.
   - `FailureReason` guardado **somente** quando há violação, e com o motivo da violação (não o texto calculado "Escala X não visitada").
   - `MultiStopTracker.RestoreProgress` aceita os três como parâmetros opcionais e restaura `_refuelViolation`, `_orderViolation` e `_failureReason`; `FlightMonitor` passa-os (só essa chamada muda).
   - Testes: `Merge_ViolacaoNuncaEsquecida`, `RestoreProgress_ViolacaoDoVooAnterior_Persiste` (as duas violações), e um em `UndeliveredMissionTests` (pouso intermediário com violação grava no `ProgressData`).
2. No relatório, preencha o commit e acrescente em "Dúvidas" estas pendências (**não corrigir agora**): (a) duas missões multi-escala aceitas juntas usam o mesmo `MultiStopTracker`, e o progresso de uma é gravado na outra; (b) ponto restaurado de uma missão também conta para outra missão aceita com o mesmo identificador.

Commit novo (sem amend): `fix(missions): violações de escala guardadas entre voos (ESCALAS-PROG)`.

## Rodada 2: APROVADO (2026-11-30)
Correções conferidas no diff (`3b04e82`); arquivos quentes mexidos só nos pontos pedidos; build ok e 1.577 testes.
**Não testado no MSFS** (voo real em partes). Falta a conferência do usuário antes do merge.
Pendências: `DistanceNM` do pouso intermediário é reta até o destino; duas missões multi-escala juntas dividem o mesmo rastreador (o progresso de uma é gravado na outra); ponto restaurado vale para outra missão com o mesmo identificador.
