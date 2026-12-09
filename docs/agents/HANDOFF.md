# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-09 (90ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** **H-4g feita** (Gemini, revisada e integrada; `docs/reviews/H-4g-revisao.md`). O replay recorta a perna (`--cut auto|off`: fim = motor cortado no solo e parado, antes da tela de carregamento, de religar ou de teleporte) e audita contra o desfecho do blackbox original (`--expect auto|concluido|forcado|perda`, `--blackbox-dir`; checks novos `desfecho` e `acidente`). Fuzz aceita `--flights arquivo@início`. **B-12 fechado**: 06/12 23h16 (perda) e 08/12 `--start 3290` (pouso forçado) com 0 FALHA. **2.037 + 160 testes** passando. Não testado no MSFS (só o piloto de teste mudou). **Não há P1 nem P2 no BACKLOG.**

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. Spec da **H-4f** (plano § 10): cadeia de duas pernas com abastecimento pago entre elas. Usar o recorte da H-4g; o abastecimento entre pernas só vale com o monitoramento desligado (B-19).
2. P3: B-17, B-15, B-11, B-9, B-6, B-3, B-4.

## Conferir no voo (MSFS)
- B-16: comprar um usado e voar; nenhuma peça sobe ao ativar o monitoramento.
- B-19: pelo menu do MSFS, abastecer antes de soltar o freio (cancela), numa escala de motor ligado (invalida e cancela) e em voo (invalida e segue); conferir o Hangar = a bordo − não pago.
- B-14: com tempo bom e mais de 25 °C, motor reduzido em descida sem carb heat não forma gelo no carburador.

## Notas
- Comandos do piloto de teste (`replay`, `fuzz`, `--repro`, `--start`, `--cut`, `--expect`, `--state`, `--mutate`): `docs/agents/COMANDOS.md`; decisões no plano § 10.
- `replay` num worktree precisa de `--db <banco do UI>` (o banco padrão e a pasta dos blackboxes originais são procurados ao lado dele).
- Com `--cut auto` (padrão) as mutações de rota agem na perna reproduzida. Para `groundfuel` na escala use `stopgo=5;groundfuel=8` no C152 de 07/12 06h33.
- Sementes REC: 06/12 09h14 e 23h16 (acidente real), 07/12 06h33 e 08/12 05h42 (4 pernas: `--start` auto, 1240, 2440, 3290; a 3290 é a pane com pouso forçado).
- Gravações reais começam com pacotes da tela de carregamento (posição 0/90, no ar): código que varre a linha do tempo deve ignorá-los.
- Blackbox grava em horário local; REC/`-input` em UTC (a H-4g converte pelo fuso do PC).
- O piloto de teste não escreve no banco do usuário; o app aberto trava o build da UI: teste num worktree separado ou com `-p:OutDir=<pasta temporária>`.
- PC do escritório: 4 GB, sem MSFS. SDK 2024 em `C:\MSFS 2024 SDK`.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\`.
- Worktree do Gemini `C:/PROJETOS/FLIGHTCAREERV6-gemini` (branch `feat/h4g-pernas-desfecho`) já integrado: pode ser reaproveitado na próxima delegação.
