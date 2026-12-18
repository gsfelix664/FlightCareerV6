# H-4d — Revisão (Claude, 2026-12-08)

**Veredito: APROVADO** (merge `41df511` em `feat/component-health-system`).

## O que conferi
- `WeatherPresets`: máscaras do SDK (`AMBIENT PRECIP STATE` 2/4/8; `SURFACE CONDITION` 0–3) e faixas dos seis presets em constantes nomeadas.
- `TimelineMutator`: ordem `weather` → `carbice` → `carbheat` → flaps → `lights`; pacotes da tela de carregamento ignorados; superfície só no solo; temperatura desloca a `CarbTemperature` (tel e REC) pelo mesmo Δ; gelo avança uma vez por instante entre `tel` e quadro; `carbheat=need` usa os limites do `CarbIcingSettings` do catálogo.
- Vento cruzado e de cauda do `tel` são calculados a partir de `AmbientWind*`, então a mutação chega à nota de pouso.
- Medições no C152 (24 OK nas 7): `weather=claro` tira o bônus IMC (127 → 77 XP), `lights=0` aplica a penalidade (127 → 116), `carbice=-5;carbheat=off` gera 4 alertas de gelo e `need` evita todos. Sem parada de motor porque os TGLs cortam a baixa potência antes dos 90 s, e `toflaps=3` sem excedência porque a subida não passou de 64 kt (Vfe 85 kt). Explicações conferidas no relatório.

## Observações (não bloqueiam)
- O pacote `failure` também traz `FlapsHandleIndex` e `TrailingEdgeFlapsLeftPercent`, que a mutação de flap não altera. Só são lidos com pane de flap ativa (`PersistentFailureService`, `SimFailureActuator`); acertar junto da próxima tarefa que mexer no `TimelineMutator`.
- `weather` cria as chaves `amb-wind-*` no quadro quando faltam; inofensivo.

Não testado no MSFS (mutações sobre voo gravado e voo curto sintético).
