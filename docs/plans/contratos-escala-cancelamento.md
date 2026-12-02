# Contratos com escala: pouso parcial, cancelamento e bug de interface

> **Estado (2026-12-02, sessão 59): entregue e integrado na base** (CES-1 e CES-2, revisões em `docs/reviews/CES-1-revisao.md` e `CES-2-revisao.md`). Falta só a conferência no app/MSFS. Do § 5.7 ficou fixo "`DistanceNM` após parada vira reta"; seguem pendentes "duas multi-escala dividem o rastreador" e "ponto restaurado vale para outra missão com o mesmo ICAO".
>
> Decisões do usuário em 2026-12-02 (sessão 58). Spec, arquitetura e arquivos quentes → Opus; implementação pode ir ao Gemini com spec detalhada (`docs/agents/MODELO-SPEC.md`). Nada disto foi testado no MSFS.

## 1. Cenário que originou a tarefa (teste do usuário, C152 PT-UPO)
Contrato `navegacao_vfr` SBSJ → SBJD → SBST → SBSJ (aceito no quadro). Voo da perna 1 (SBSJ → SBJD), pouso em SBJD, motor desligado, freio puxado.

**Evidências (a conferir de novo, se ainda estiverem no disco):**
- Blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/flight_20261202_071148_SBSJ_SBSJ_PT-UPO.csv`: toque 07:30:12 (121 fpm), `FINALIZANDO (5s)` 07:30:33, encerrado `VOO_CONCLUIDO` 07:30:37, 4,71 gal.
- Banco (`flightcareer.db`): `Flights` ganhou SBSJ→SBJD (1,5 h, XP 358, receita 0). `Missions`: contrato continua aceito, `OriginICAO=SBJD`, `ProgressData={"CompletedStops":1,"VisitedWaypoints":["Ponto de Reporte VFR"],"LastSegmentFuelGal":4.71,...}`, `ContractData.RequireNoRefuel=false`.
- REC do HUD (`%LocalAppData%\FlightCareer\sensor-logs\20261202-0711-Cessna_C152.csv`, UTC): de 07:31 a 07:39 avião parado, motor desligado, combustível constante em 4,71 gal.
- Conclusão: o backend fechou a perna certo. O que ficou preso foi a interface.

## 2. Bug da interface (primeira tarefa, é bug, não regra nova)
**Sintoma:** depois de a perna ser gravada, o app continuou com voo "ATIVO": botão vermelho "CANCELAR VOO" no briefing (`StartFlightButtonText`) e o hangar recusou abastecer ("Serviços do hangar não podem ser feitos durante um voo", `HangarViewModel.CanOperate`, `IsMonitoring`).

**O que já foi lido (sem achar a causa):**
- `FlightMonitor.FinalizeFlightAsync` (`FlightMonitor.cs:1867`) chama `StopMonitoring()` (zera `IsMonitoring` e `IsFlightActive`, dispara `OnStatusChanged("MONITORAMENTO PARADO")`) e, no fim, `OnFlightFinished`, que em `MainViewModel.OnFlightFinished` (≈ linha 1165) zera `IsMonitoring` do `MainViewModel`, do Briefing e do Hangar.
- É chamado como `_ = FinalizeFlightAsync(data)` (fire and forget, linha 1578): exceção depois do primeiro `await` some sem registro. O app só escreve avisos com `Debug.WriteLine`; não há log em arquivo.
- `FlightService.ProcessFlightFinishAsync` tem `try/catch` e devolve `outcome.Success=false` com `ex.Message`; neste teste gravou o voo, então passou do `SaveChanges`.
- O texto "ATIVO" do cartão do briefing (`BriefingViewModel.cs:865-892`) só aparece quando `IsMonitoring` é verdadeiro.

**Hipóteses a testar:** (a) estado atrasado: o `OnStatusChanged` do monitor reatribui `IsMonitoring` a partir de `_flightMonitor.IsMonitoring`, e `OnFlightFinished`/`InitializeForPilotAsync` roda em `Dispatcher.Invoke(async ...)` (exceção ali não derruba nada e não aparece); (b) corrida entre `StopMonitoring` e pacotes de telemetria já na fila; (c) `InitializeForPilotAsync` lançando exceção com contrato parcial; (d) a janela mostrando estado de antes do `OnFlightFinished`. Perguntar ao usuário qual mensagem o overlay mostrou ("VOO CONCLUÍDO", "CONTRATO NÃO CUMPRIDO", "VOO NÃO REGISTRADO" ou nenhuma) e se reiniciar o app resolve.
**Entregável:** reproduzir (pode ser com replay/teste de `MainViewModel` ou do evento), corrigir a causa, e **registrar em arquivo** exceções de `FinalizeFlightAsync` e de `OnFlightFinished` (sem `catch {}` silencioso, `AGENTS.md` › 5). Teste que prove que, depois de um voo parcial, `IsMonitoring` é falso no Main, no Briefing e no Hangar.

## 3. Regra nova: pouso parcial e cancelamento de contrato com escalas

**Decisão do usuário (2026-12-02):** o contrato com várias pernas é cumprido em voos separados.

1. **Fim de perna intermediária** (pouso numa escala, sem cumprir o contrato todo): o voo é finalizado e registrado; a escala fica gravada como **parcial**; o avião fica no aeródromo da escala, **com o combustível gasto e o desgaste de peças salvos**; o piloto pode **abastecer** e iniciar a **próxima perna** do mesmo contrato. XP sai por perna voada. Sem pagamento até o contrato completo. (Em grande parte já existe: ver § 4.)
2. **Cancelar o contrato** no meio:
   - o contrato antigo é **cancelado e volta ao aeródromo de origem, com todas as pernas zeradas** (`ProgressData=null`, `CompletedStops=0`);
   - **sem pagamento**; **XP das pernas já voadas permanece** (nada é estornado);
   - **o avião não se move**: fica onde está, com combustível usado e desgaste salvos. Só o contrato volta;
   - os contratos do quadro passam a contar a partir do aeródromo atual do avião (o da perna 1);
   - para refazer o contrato antigo, o piloto tem de levar o avião ao aeródromo de origem (por exemplo, voo ferry) e aceitá-lo de novo;
   - o melhor caminho para o piloto: aceitar um **contrato novo** no aeródromo onde o avião está agora.
3. **Decidido pelo usuário (2026-12-02, sessão 59): opção (a), volta ao mercado.** O contrato cancelado sai dos aceitos (`IsAccepted=false`, sem piloto), com `OriginICAO` = origem original, `ProgressData=null` e `DistanceNM` recalculada; fica **só no quadro do aeródromo de origem** (SBSJ). Como o quadro mostra apenas os contratos do aeródromo onde o avião está, o piloto parado em SBJD não o vê; para aceitá-lo de novo, leva o avião a SBSJ (ferry, por exemplo) e o encontra no quadro de SBSJ junto com os outros.

4. **Decidido pelo usuário (2026-12-02, sessão 59): só remover a missão do manifesto cancela o contrato.** O botão "CANCELAR VOO" (parar o monitoramento, em solo ou em voo) **não** zera o contrato: as escalas já voadas ficam. Isso substitui o "`CancelFlightAsync` quando o contrato tem progresso parcial" do § 5.2 abaixo.

## 4. Estado atual do código (lido em 2026-12-02; conferir antes de editar)
- Pouso numa escala: `FlightService.ProcessFlightFinishAsync` (`FlightService.cs:339-414`) mantém a missão aceita, grava `ProgressData` por `MissionProgressCodec.Merge` e **muda `OriginICAO` para o aeródromo do pouso**, recalculando `DistanceNM` até o destino. Só volta ao mercado quem pousa no destino sem cumprir a exigência (`returnToMarket`).
- Retomada: `FlightMonitor.StartMonitoring` (≈ linhas 770 e 866) lê `ProgressData` e chama `MultiStopTracker.RestoreProgress` e `OverflyTracker.RestoreVisited`.
- `RequireNoRefuel`: `true` em parte dos contratos (gerador `MissionGenerator.cs:1267`, padrão em `ContractData.cs:29`); abastecer entre escalas então invalida. Triângulo VFR e navegação visual usam `false`.
- Cancelar o voo no briefing: `MainViewModel.CancelFlightAsync` → `FlightMonitor.CancelMonitoringAsync`: salva posição, combustível e desgaste e avança o relógio (`FlightService.ProcessFlightCancellationAsync` só mexe no relógio). **Não zera `ProgressData` nem desaceita a missão.**
- `MainViewModel.RemoveMission` também **não** zera `ProgressData` (registrado no HANDOFF): reaceitar retoma as escalas.
- Só `ProcessTotalLossAsync` e o retorno ao mercado em `FlightService` zeram `ProgressData` e `IsAccepted`.
- **Atenção:** `OriginICAO` da missão é sobrescrito a cada perna; o aeródromo de origem **original** do contrato não é guardado em lugar nenhum (`ProgressData` não tem). Zerar o contrato exige guardá-lo (por exemplo, em `ProgressData`/`ContractData`, ou campo novo com `EnsureSchemaUpdatedAsync` idempotente, `AGENTS.md` › 6). Pode ser reconstruído de `ContractData.Stops`? Não: ele só lista as escalas, não a origem. Decidir onde guardar.

## 5. O que a tarefa precisa entregar
1. Correção do bug da interface (§ 2), com log de exceções e teste.
2. Guardar a origem original do contrato antes de sobrescrever `OriginICAO` (ou obter de outro modo) e **zerar o contrato ao cancelar** (§ 3.2): `CancelFlightAsync` quando o contrato tem progresso parcial **e** `RemoveMission` (descartar no briefing). Recalcular `DistanceNM` e `OriginICAO` conforme a decisão da pergunta § 3.3.
3. XP já creditado nas pernas anteriores permanece; cancelar não paga nem estorna. Conferir que o cancelamento de voo em solo (`_groundAbortTime`, `CANCELANDO (5s)`) não conta como cancelar contrato.
4. Aviso na interface ao fim de perna parcial ("Escala 1/3 concluída em SBJD. Abasteça e inicie a próxima perna") em vez de só "VOO CONCLUÍDO" com receita 0. Aviso no diálogo de cancelamento: "As pernas voadas serão perdidas; o XP já ganho fica; sem pagamento".
5. Se o contrato tiver `RequireNoRefuel=true`: avisar antes de abastecer que isso invalida o contrato.
6. Testes xUnit no Domain/Application (cancelar zera progresso e origem; XP preservado; pouso parcial mantém contrato aceito e avião no lugar); `dotnet build` 0 erros, `dotnet test` verde; CHANGELOG `(Claude)` e `docs/sistemas/missoes-quadro.md` (seção "Progresso entre voos em escalas", 2026-11-30) atualizados. Dizer o que não foi testado no MSFS.
7. Pendências já listadas no HANDOFF que se cruzam: "`DistanceNM` após parada vira reta", "duas multi-escala dividem o rastreador", "ponto restaurado vale para outra missão com o mesmo ICAO".

## 6. Arquivos
`FlightCareer.Application/Services/FlightService.cs`, `FlightCareer.Domain/Missions/{MultiStopTracker,MissionProgressCodec,MissionCompletion}.cs`, `FlightCareer.UI/Services/FlightMonitor.cs` (**quente**: ler inteiro), `FlightCareer.UI/ViewModels/{MainViewModel,BriefingViewModel,HangarViewModel}.cs` (**quentes**: `MainViewModel`, `BriefingViewModel`), `FlightCareer.Tests/Missions/`.
