# Revisão B-18 — combustível da escala cobrado no aeródromo

**Branch:** `fix/b18-combustivel-escala` (`cb74a6c`) · **Revisor:** Claude · **Data:** 2026-12-08
**Veredito:** APROVADO (1ª rodada).

## Conferido
- Escopo: só os 6 pontos da spec no `FlightMonitor.cs` (lido linha a linha), detector novo no Domain, testes e docs. `ProcessFuelTruckDelivery`, `FuelIntegrityMonitor`, `FlightService` e `MainViewModel` intactos.
- `GroundRefuelDetector`: regras 1–7 da spec (base só segue consumo gradual; cobra valor atual − base; pico isolado e queda brusca ignorados; decolagem e `Complete` concluem).
- `ChargeStopoverFuel`: síncrono (saldo salvo antes do `FlightService`), `_clock` em vez de `DateTime`, sem gravar `FuelAmount`, `OnFuelTruckCharged` só no voo em andamento, `catch` com `AppErrorLog`.
- Build 0 erros; `FlightCareer.Tests` 2.015/2.015 (12 novos); `FlightCareer.TestPilot.Tests` 151 aprovados, 1 ignorado (B-13). `agy-audit.sh`: 43 ações, nada para conferir.

## Validação extra do revisor (voo real, banco só lido)
- C152 de 07/12 06h33, `--seed 3 --mutate "stopgo=5;groundfuel=8"`: despesa "Combustível na escala (SDAM) 8,0 gal" R$ 53,50, alerta ABASTECIMENTO, `saldo` e `combustivel_pago` OK, 0 FALHA.
- Mesmo voo com `groundfuel=8` (fim): mutação sem efeito (janela no solo < 15 s); o caso "fim" fica coberto por `Replay_GroundFuel_ChargedAsStopoverExpense` (voo sintético).
- Voo de 08/12 05h42 (4 pernas) com `--start auto`: `groundfuel` cai no último pouso da gravação e não muda a perna reproduzida (limite já anotado para a H-4g).

## Não testado
- Abastecimento pelo menu do MSFS numa escala com motor ligado, ao vivo.
