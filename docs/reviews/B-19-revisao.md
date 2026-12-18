# B-19 — Revisão (Claude, 2026-12-09)

**Veredito: APROVADO** — branch `fix/b19-combustivel-regra-unica` (commit `2dd52a2`), merge na base.

## Conferido
- `FlightMonitor.cs` lido linha a linha no diff: segue a spec § 4.2 (a–j) sem mexer em vizinhos. `ChargeStopoverFuel`/`FindNearestAirport` removidos; `_initialFuel` não é mais somado; `finalFuelGal: data.FuelTotalGallons` intacto; caminhão fora do voo intacto.
- Cancelamento no solo: o detector já devolveu a entrega e zerou a subida, então o `Complete` dentro do `CancelMonitoringAsync` não conta de novo.
- `FuelRiseDetector`: só renome (`onGround` → `inSegment`) e textos; lógica igual ao B-18.
- Piloto de teste: `UnpaidFuelGallons` no resultado, `combustivel_hangar` desconta o não pago, linha no resumo.
- Build 0 erros; `FlightCareer.Tests` 2.017 OK; `TestPilot.Tests` 151 OK + 1 Skip (B-13).
- Replay C152 07/12 06h33 (`--db` do UI): sem mutação 25 OK; com `stopgo=5;groundfuel=8` cancela na escala, Hangar 6,6 gal (14,6 − 8,0), saldo igual, `combustivel_pago` e `combustivel_hangar` OK, 0 invariantes quebradas.

## Observação (sem ação)
- Depois de combustível não pago, o sim fica com mais do que o Hangar: o próximo `StartMonitoring`/briefing bloqueia até o piloto acertar no Hangar ou no sim. É o comportamento pedido pela decisão.

## Não testado no MSFS
Menu de combustível do sim antes de ativar, numa escala de motor ligado e em voo.
