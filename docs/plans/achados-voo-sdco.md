# Achados do voo de instrução em SDCO (2026-11-25, C152)

Corrigidos em 2026-11-26: ver CHANGELOG (VOO-SDCO-1 a 5). Abaixo, a situação dos demais.

## Situação (conferida em 2026-12-06)
Feito e na base (detalhes no CHANGELOG):
- Cartão de objetivo (OBJ-CARD-1, 2026-11-26; "Pouso final" verde ao pousar em 2026-11-28), mapa de contratos unificado e posições/cores (OBJ-CARD-2).
- Variedade de destino: NAV-IDA, VFR-IDA-30 e rodízio semanal (decisão em `navegacao-instrucao.md`).
- `piston_rpm_overspeed`: limite 2.550 RPM confirmado no POH; `hysteresis: 0.02` e `requiresAirborne` (EXCEDENCIAS D9, 2026-11-28).
- `FuelUsageAccumulator` após pausa e detecção de pausa (`Pause_EX1` + `SimPauseDetector`): EXCEDENCIAS.
- Pneus no rolamento lento: `ground_tire_skid` só acima de 12 kt (EXCEDENCIAS).
- Altitude do altímetro no contrato: ALT-REF/ALT-REF2 (faixa em ft MSL pelo aeródromo mais próximo).

## Ainda em aberto
- **Decisão (usuário):** faixa da área genérica continua 2.500–4.500 ft AGL (`MissionGenerator` › instrução local e cheque sintéticos). Sugestão: 1.500–3.000 ft AGL, como as áreas reais (que já partem de 1.500).
- **Investigar:** dano de pneu nos toques suaves (−1,3 % a 112 fpm); `tireDamagePer100Fpm` segue 2,0 em `component_catalog.json`. Conferir num voo novo se ainda acontece depois do EXCEDENCIAS.
- **Conferir no MSFS:** se o `SimPauseDetector` toma marcha lenta parada no solo por pausa (revisão de 2026-11-29).

## Voo de conferência (2026-11-26, SDCO, C152 PT-IJG, 21 min reais)
- Contrato cumprido: passou na área de Tatuí, 1 toque e arremetida + pouso final = **2 pousos no Hangar**; status "VOANDO" volta 7 s após a decolagem do toque (regra dos 8 s). Pago R$ 1.438, 306 XP.
- 1,13 h no Hangar para 21 min reais: correto, houve aceleração 16× em ~470 amostras do REC (tempo simulado).
- **Pneus −4,6 % num voo** (toques de 112 e 204 fpm: −1,3 % e −1,4 %; −0,9 % no rolamento lento entre 790 e 792 s): repetiu o caso de 25/11. Investigar `tireDamagePer100Fpm` (2,0) e o dano no táxi/frenagem do toque.
- RPM acima de 2.550 em 210 de 380 amostras em voo (máx. 2.724 a 140 kt em descida): mesmo ponto de `piston_rpm_overspeed` abaixo.
