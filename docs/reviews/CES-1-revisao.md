# Revisão CES-1 — Fim de perna parcial: interface, aviso de escala e log de erros

**Veredito: APROVADO** (Claude, 2026-12-02, 1ª rodada). Branch `fix/ces-1-escala-interface`, commit `1c45a35`.

## Conferido
- Escopo: só os arquivos da spec. `FlightMonitor.cs` tem 582 linhas no diff por causa da indentação do `try`; ignorando espaços, são 44 linhas, todas da spec (§ 4.3).
- `FlightMonitor`: `_stopping` zerado em `StartMonitoring`, checado em `OnSimDataReceived`, `CancelMonitoringAsync` e `FinalizeFlightAsync`. `FinalizeFlightAsync` inteiro em `try`; `OnFlightFinished` de falha só se o normal não saiu. O `catch { }` virou log. `CancelMonitoringAsync`: `StopMonitoring`, status e `OnMonitoringCancelled` sempre rodam, inclusive se `ProcessFlightCancellationAsync` lançar.
- `MainViewModel`: `SyncMonitoringState` nos 5 pontos da spec; `OnTotalLoss` intacto; `try/catch` com `AppErrorLog` nos dois `Dispatcher.Invoke(async ...)`; títulos "CONTRATO NÃO CUMPRIDO" / "ESCALA CONCLUÍDA" / "VOO CONCLUÍDO"; texto novo do cancelamento.
- `HangarViewModel.CanOperate`: mensagem "Voo em preparação" quando o monitor está ativo sem voo ativo.
- `App.xaml.cs`: só as 2 linhas de log.
- `FlightService`: mensagem de escala só no ramo de pouso parcial multi-perna, depois do `Merge`; JSON inválido com `Debug.WriteLine`.
- Testes testam texto e valores (`ContractLegTextTests` ×3; `Escala_PousoNaPrimeiraEscala_OutcomeTrazMensagemDeEscala`).
- Build 0 erros; 1.663 testes aprovados (rodados pelo revisor via `review-pack.sh`). `missions_golden.json` igual.

## Observações (sem correção)
- Pouso fora da rota depois de cumprir todas as escalas mostra "fora da próxima escala (2/2 cumpridas)": texto aceitável.
- `logs/app-errors.log` não tem rotação; só recebe erros.

## Não testado
Interface e MSFS: voar uma perna do Triângulo VFR, cortar o motor na escala e conferir o overlay "ESCALA CONCLUÍDA", o botão "INICIAR VOO AGORA" e o abastecimento no hangar.
