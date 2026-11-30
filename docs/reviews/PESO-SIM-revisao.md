# Revisão PESO-SIM — APROVADO (Claude, 2026-11-30)

- `SimWeightState` na mesma ordem do `AddWeightDef` (15 estações, EX1 gal, EX1 lbs); definição separada, `SimTelemetry` intacto; enums novos no fim.
- `HasWeightState` falso no modo Debug e zerado ao desconectar; reserva para o cálculo antigo quando falta EX1 ou as estações vêm zeradas.
- `FlightMonitor`: só as 8 trocas da spec, por um auxiliar `TotalFuelGallons`. No caminhão de combustível o total passa a ser o EX1 do momento (antes `MaxGallons + não utilizável`, que também contava duas vezes).
- Base medida (Twin Otter Skis): estações somam 548 e `FUEL TOTAL QUANTITY` = EX1 = 228,0 gal; com a correção o briefing deve mostrar 548 e 228,0.
- Não testado no MSFS: o usuário confere Twin Otter e C152/C172 no pátio.
