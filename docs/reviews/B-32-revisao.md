# Revisão B-32 — pane no motor atingido (Claude, 2026-12-16)

**Veredito: APROVADO** com um ajuste do revisor (1 rodada).

- Quentes lidos linha a linha: `SimConnectService`, `SimFailureActuator`, `ComponentFlightSession`, `FlightMonitor`, mais `PersistentFailureService`. Nenhuma definição de leitura nem `SimTelemetry` mudou; as definições novas são só de escrita e ficam no fim do enum.
- **Ajuste:** a vigilância dos motores 2 a 4 também rodava a cada leitura rápida usando o último `SensorFrame` guardado. Com o quadro parado por mais de 3 s, reenviaria o `TOGGLE_ENGINEn_FAILURE` e repararia o motor. Agora só roda com quadro novo.
- Mudança no motor 1: com os dois magnetos em pane, o app manda `MAGNETO1_OFF` em vez de desligar um de cada vez.
- Testes com a base mesclada: `FlightCareer.Tests` 2204/2204, `FlightCareer.TestPilot.Tests` 201/201.
- Replay do voo do C152 de 16/12 (semente 7), antes e depois: `relatorio.csv` idêntico, 26 OK.

**Não testado no MSFS:** nenhum comando para os motores 2 a 4 foi visto agindo no simulador. Conferir num bimotor.
