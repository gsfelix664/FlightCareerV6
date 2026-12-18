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
- ~~Faixa da área genérica~~: **1.500–3.500 ft AGL** (decisão do usuário, feito em 2026-12-06, ALT-AREA).
- **Investigar:** dano de pneu nos toques suaves (−1,3 % a 112 fpm); `tireDamagePer100Fpm` segue 2,0 em `component_catalog.json`. **Continua depois do EXCEDENCIAS** (voos de 5/12 abaixo).
- **Conferir no MSFS:** se o `SimPauseDetector` toma marcha lenta parada no solo por pausa (revisão de 2026-11-29).

## Voo de conferência (2026-11-26, SDCO, C152 PT-IJG, 21 min reais)
- Contrato cumprido: passou na área de Tatuí, 1 toque e arremetida + pouso final = **2 pousos no Hangar**; status "VOANDO" volta 7 s após a decolagem do toque (regra dos 8 s). Pago R$ 1.438, 306 XP.
- 1,13 h no Hangar para 21 min reais: correto, houve aceleração 16× em ~470 amostras do REC (tempo simulado).
- **Pneus −4,6 % num voo** (toques de 112 e 204 fpm: −1,3 % e −1,4 %; −0,9 % no rolamento lento entre 790 e 792 s): repetiu o caso de 25/11. Investigar `tireDamagePer100Fpm` (2,0) e o dano no táxi/frenagem do toque.
- RPM acima de 2.550 em 210 de 380 amostras em voo (máx. 2.724 a 140 kt em descida): mesmo ponto de `piston_rpm_overspeed` abaixo.

## Voos de 2 a 5/12 (REC + blackbox + banco, analisados em 2026-12-06)
| Data | Avião | Contrato → onde pousou | Resultado |
|---|---|---|---|
| 02/12 07:11 | C152 | (sem blackbox nem registro no banco; a carreira parece recriada em 03/12) | 28,6 min reais, ~2,45 h simuladas (16×), 1 pouso a 121 fpm; IAS de 377 kt num pico com slew ativo (4 amostras) |
| 03/12 06:14 | C152 PR-NMS | SBMT→SBMT; pousou em **SDZH** | Não pago (R$ 0, 277 XP). 40 min, até 10.274 ft, G −0,77 a 2,82 no ar, RPM > 2.550 em 45 % do voo, inspeção de sobrevelocidade; saiu com 11,5 gal e pousou com 5,4 |
| 04/12 06:07 | PA28-236 PT-ZFD | SDZH→SDZH; pousou em **SDFT** | Não pago (R$ 0, 352 XP). 20 min, até 8.992 ft, 16× na maior parte; pouso 144 fpm; depois translado SDFT→SBMT |
| 05/12 06:25 | C172 PR-DJJ | Circuito de tráfego (1 TGL) em SBMT | **Pago "EXCELENTE" (R$ 635), mas o REC não mostra TGL:** quique na corrida (78 e 188 fpm, < 1 s no ar), voo de 4 min sem toque até o pouso final. Investigar como o TGL foi contado. Inspeções cobradas: direção do trem (curva rápida no táxi) e **cauda num pouso de 18 fpm com 10,3° de nariz** (`touchdown_tailstrike` começa em 9,5°, valor de avião de linha; falso positivo provável no C172), R$ 921,60 cada. Pneus 71,0 → 67,1 % |
| 05/12 07:41 | C172 PR-DJJ | Navegação VFR SBMT→SDAM | Pago "EXCELENTE" (R$ 1.880, 392 XP). Pouso 201 fpm a 84 kt GS (frenagem forte → inspeção de freios). RPM 2.706–2.712 (faixa de atenção, dano 0,00 %). Pneus 67,1 → 64,1 % |

Pendências daí: (1) ~~TGL pago sem toque em 05/12~~: o voo rodou com o app anterior ao TGL-QUIQUE (`89ab144`, 06:50 de 05/12), que contava o quique na corrida; o contador atual dá 0 (teste de regressão, TGL-SEM-TOQUE, 2026-12-06); (2) ~~limite de tailstrike para monomotor leve~~: `touchdown_tailstrike_light` 14/16/18° (2026-12-06, B-1 do `BACKLOG.md`); (3) ~~pneus~~: derrapagem falsa no toque corrigida (B-2); vida de 75/60 ciclos (real ÷ 4) **mantida por decisão do usuário em 2026-12-06** (~1 % por pouso é o esperado); (4) ~~pousos em SDZH e SDFT~~: desvios, confirmado pelo usuário em 2026-12-06 (não pagar está certo).
