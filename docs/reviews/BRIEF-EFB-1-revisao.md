# Revisão BRIEF-EFB-1 — rodada 1 (Claude, 2026-11-29)

**Veredito: CORRIGIR** (1 item). Commit revisado: `c4a65f8` em `feat/brief-efb-1`.

Conferido pelo revisor: build 0 erros, 1.553 testes aprovados; `PreFlightGate`, `FuelEndurance`, `BriefingEconomy` e `XpCalculator.EstimateBest` corretos e de acordo com a spec (4 itens sem SimConnect, prioridade do bloqueio, custo da perna, reserva de 45 min); `MainViewModel` só com a linha 294; regra de XP igual à do `MissionDisplayItem`; o `catch {}` antigo de `UpdateDestinationCoordinatesAsync` passou a registrar o erro.

## Para corrigir
1. **Consulta concorrente no `AppDbContext` longo.** `LoadLegWeatherAsync` é disparado sem `await` (`OnSelectedLegChanged` e o fim de `RebuildItineraryAndValidateAsync`) e consulta `_context.Runways`. Ao mesmo tempo podem rodar outra `RebuildItineraryAndValidateAsync` (disparada por `CollectionChanged`, `OnHangarAircraftLocationChanged` etc.) e a busca de aeroportos próximos (~linha 695), no mesmo contexto. O EF lança "A second operation was started on this context"; o `catch` só registra e a meteorologia da perna some sem aviso.
   - Correção: carregue as pistas **dentro** de `RebuildItineraryAndValidateAsync`, depois de montar `RouteLegs` (sequencial, junto das outras consultas), num cache `Dictionary<string, Runway>` com a pista mais longa por ICAO de todas as pernas. `LoadLegWeatherAsync` passa a ler só desse cache, **sem nenhuma consulta ao `_context`**; a única espera assíncrona nele fica sendo o `MetarService`.
   - Teste: não há como testar o VM; diga no relatório como foi conferido.

## Aceito sem mudança (registrado)
- Fora da spec, mas aceito: na perna, o OEW de reserva passou a vir de `AircraftWeightSpecs` e o combustível zerado passou a pesar 0 (antes 180 lbs fixos); `UpdateDestinationCoordinatesAsync` passou a ter `await`.
- `UpdateSelectedLegWbAndFuel` regrava `TakeoffWeightLbs`/`MtowPercent` da perna selecionada: mantém a perna em dia quando o combustível do Hangar muda.

# Rodada 2 (Claude, 2026-11-29)

**Veredito: APROVADO.** Commit `e5d5b52`: as pistas mais longas de todas as pernas são carregadas em `RebuildItineraryAndValidateAsync` (sequencial, antes de escolher a `SelectedLeg`) para `_longestRunways`; `LoadLegWeatherAsync` lê só o cache, e a única espera é o `MetarService`. Build 0 erros, 1.553 testes, `missions_golden.json` inalterado (conferido pelo revisor). Não testado: tela (parte 2) e MSFS.
Merge: aguarda a BRIEF-EFB-2 (sai deste branch) e o OK do usuário na tela; o branch sai do `feat/quadro-mapa-5d`, ainda não integrado.
