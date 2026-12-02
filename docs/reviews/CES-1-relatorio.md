# CES-1 — Fim de perna parcial: interface nunca presa em "ATIVO", aviso de escala e log de erros em arquivo

**Branch:** fix/ces-1-escala-interface · **Commit:** `fix(voo): interface sai do voo após escala, aviso de escala e log de erros (CES-1)` · **Data:** 2026-12-02

## Plano (antes de codar)
- 1. Criar `AppErrorLog` (`UI/Services/AppErrorLog.cs`) para registrar exceções e mensagens em `logs/app-errors.log` de forma thread-safe e sem lançar exceções, e conectar nos handlers globais de `App.xaml.cs`.
- 2. Proteger `FlightMonitor` (`_stopping` em `StartMonitoring`, `OnSimDataReceived`, `CancelMonitoringAsync` e `FinalizeFlightAsync`) para garantir disparo único de `OnFlightFinished`/`StopMonitoring`, captura e log de exceções (substituindo também o `catch { }` vazio) e emissão de `FlightOutcome` de erro caso `FinalizeFlightAsync` falhe.
- 3. Centralizar a sincronização de estado de monitoramento em `MainViewModel.SyncMonitoringState()`, proteger `OnMonitoringCancelled`/`OnFlightFinished` com `try/catch` + `AppErrorLog.Write`, exibir o overlay `"ESCALA CONCLUÍDA"` com orientações nas pernas parciais, ajustar o texto de cancelamento e melhorar a mensagem de `HangarViewModel.CanOperate` quando o monitor estiver em preparação (`!IsFlightActive`).
- 4. Criar `ContractLegText` (`Domain/Missions/ContractLegText.cs`), adicionar `PartialLegMessages` ao `FlightOutcome` e preenchê-lo em `FlightService.ProcessFlightFinishAsync` nos contratos multi-escala (`multi_stop`, `vfr_triangle`, `round_trip`) após o merge de progresso.
- 5. Adicionar testes unitários (`ContractLegTextTests` e novo caso em `UndeliveredMissionTests`), atualizar `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`, verificar build e testes e commitar em `fix/ces-1-escala-interface`.

## O que foi feito
- `src/FlightCareer.UI/Services/AppErrorLog.cs`: criada classe estática com `Write(string where, Exception ex)` e `Write(string where, string message)` gravando em `logs/app-errors.log` sob `lock` estático + `Debug.WriteLine`, sem lançar exceções.
- `src/FlightCareer.UI/App.xaml.cs`: adicionadas as 2 chamadas a `AppErrorLog.Write` nos handlers `DispatcherUnhandledException` e `AppDomain.CurrentDomain.UnhandledException` antes das respectivas `MessageBox`.
- `src/FlightCareer.UI/Services/FlightMonitor.cs`: adicionado `_stopping` (resetado em `StartMonitoring`, verificado em `OnSimDataReceived`, `CancelMonitoringAsync` e `FinalizeFlightAsync`); `CancelMonitoringAsync` envolve todo o salvamento e `ProcessFlightCancellationAsync` em `try/catch` com `AppErrorLog.Write` mantendo `StopMonitoring()`, `OnStatusChanged` e `OnMonitoringCancelled` no pós-`try`; `FinalizeFlightAsync` envolve o corpo em `try/catch` com `AppErrorLog.Write`, garante emissão de `FlightOutcome { Success = false }` se `OnFlightFinished` não foi disparado e substitui `catch { }` por `AppErrorLog.Write` (também adicionado nos demais `catch` do método).
- `src/FlightCareer.UI/ViewModels/MainViewModel.cs`: criado `SyncMonitoringState()` e aplicado em `OnStatusChanged`, `OnMonitoringCancelled`, `StartFlight`, `CancelFlightAsync` e `OnFlightFinished` (`OnTotalLoss` inalterado); `OnMonitoringCancelled` e `OnFlightFinished` envolvidos em `try/catch` com `AppErrorLog.Write`; `OnFlightFinished` inclui `PartialLegMessages` e exibe `"ESCALA CONCLUÍDA"` (`AlertKind.Info`, `sticky: true`) quando `CompletedMissions == 0 && PartialLegMessages.Count > 0`; `CancelFlightAsync` informa que contratos aceitos e escalas já voadas continuam no manifesto.
- `src/FlightCareer.UI/ViewModels/HangarViewModel.cs`: em `CanOperate`, quando `IsMonitoring && _flightMonitor != null && !_flightMonitor.IsFlightActive`, exibe diálogo específico `"Voo em preparação"` orientando a cancelar o monitoramento no briefing antes de usar o hangar.
- `src/FlightCareer.Domain/Missions/ContractLegText.cs`: criada classe pura com `PartialLeg(...)` formatando progresso (`done/total` limitado com `Math.Clamp`/`Math.Max`), aviso de destino fora da escala e instrução de reabastecimento.
- `src/FlightCareer.Application/DTOs/FlightOutcome.cs` e `src/FlightCareer.Application/Services/FlightService.cs`: adicionada propriedade `PartialLegMessages` e preenchimento no ramo de perna intermediária de contratos multi-escala (`multi_stop`, `vfr_triangle`, `round_trip`) com desserialização protegida de `MultiStopContractData`.
- `src/FlightCareer.Tests/Missions/ContractLegTextTests.cs` e `src/FlightCareer.Tests/Missions/UndeliveredMissionTests.cs`: adicionados 3 testes de formatação/limites em `ContractLegTextTests` e 1 teste de integração em memória (`Escala_PousoNaPrimeiraEscala_OutcomeTrazMensagemDeEscala`).
- `docs/sistemas/missoes-quadro.md` e `docs/CHANGELOG.md`: estado atualizado na seção "Progresso entre voos em escalas e pontos de reporte" e entrada registrada no CHANGELOG.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` 0 erros; `dotnet test src/FlightCareer.Tests` 100% — verificado após a última edição (`0` erros, `1663/1663` aprovados).
- [x] `missions_golden.json` igual — confirmado via `git diff --stat` (nenhuma alteração).
- [x] `Select-String -Path src/FlightCareer.UI/Services/FlightMonitor.cs -Pattern "catch \{ \}"` sem ocorrências — verificado, 0 resultados.
- [x] Relatório declara o que não foi testado no MSFS nem na interface e o passo a passo de reprodução — declarado em "Não testado".
- [x] `docs/CHANGELOG.md` e `docs/sistemas/missoes-quadro.md` atualizados conforme a spec.
- [x] Um único commit na branch `fix/ces-1-escala-interface` com a mensagem `fix(voo): interface sai do voo após escala, aviso de escala e log de erros (CES-1)`.

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: 0 erros, 0 avisos novos (apenas avisos pré-existentes de `[Obsolete]` e nulabilidade).
- `dotnet test src/FlightCareer.Tests`: 1663 aprovados, 0 falhas, 0 ignorados (54 s). Novos: `ContractLegTextTests.PartialLeg_Avancou_ComAbastecimento`, `ContractLegTextTests.PartialLeg_NaoAvancou_SemReabastecer`, `ContractLegTextTests.PartialLeg_LimitaContagem` e `UndeliveredMissionTests.Escala_PousoNaPrimeiraEscala_OutcomeTrazMensagemDeEscala`.

## Não testado
- UI (`MainViewModel`, `HangarViewModel`, `FlightMonitor`) sem teste automatizado (o projeto `FlightCareer.Tests` não referencia `FlightCareer.UI`).
- Não testado no MSFS nem na interface do app. Reprodução manual sugerida: voar uma perna de Triângulo VFR, parar o motor na escala; o overlay mostra `"ESCALA CONCLUÍDA"`, o botão volta a `"INICIAR VOO AGORA"` e o Hangar permite abastecer.

## Dúvidas e decisões para o revisor
- Nenhuma dúvida.
