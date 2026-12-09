# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-09 (94ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** **B-9 feita** (ponta de asa de turboélice por geometria em `wear_rules.json`: asa baixa 11/13/16°, asa alta 14/17/20°; o genérico de 7° fica só para jato; 2.044 + 169 testes). Antes: **B-11 feita** (toque pela telemetria de 1 s leva inclinação e nariz às peças: `SlowTouchdownEstimator.ContactBankDeg`/`ContactNoseUpDeg`; replay do voo 1 de 06/12 igual, 26 OK; 2.040 + 169 testes). Antes: **B-17 feita** (linha da pane no Hangar mostra o custo do clique: troca da peça ligada, não o preço da pane; `PilotAircraftWrapper.DefectRowRepairCost`). Antes: **H-4f feita** (spec do Claude, Gemini implementou, revisada com 2 correções e integrada; `docs/reviews/H-4f-revisao.md`). `replay --legs 2 [--refuel truck|none]` reproduz duas pernas seguidas no mesmo pipeline. O contrato vai da origem da perna 1 ao pouso da perna 2, e o caminhão do sim (`REQUEST_FUEL_KEY` injetado) cobra entre as pernas. A auditoria tem `p1.*`, `p2.*` e `cadeia_*` (contrato pago uma vez, horas somadas, combustível = gal × preço × mult., saldo, local). O `fuzz` sorteia cadeia em 15 % das sementes encadeáveis (hoje só `0542`). Corrigido junto: o preço do caminhão no `FlightMonitor` usava o relógio do PC (agora `IClock`). **Série H-4 completa (a–g).** Não testado no MSFS. **Não há P1 nem P2 no BACKLOG.**

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. P3, na ordem: B-6, B-3, B-4. B-15 só se fecha com um voo de céu limpo no MSFS (gravado ou ao vivo): conferir `AMBIENT IN CLOUD`.
2. Dívida do piloto de teste (ver revisão da H-4f): `ReplayRunner.RunChainAsync` (~650 linhas) repete `RunAsync`; unificar antes de mexer de novo no fluxo de uma perna.

## Conferir no voo (MSFS)
- B-9: turboélice (C208, TBM...) tocando com ~8–10° de inclinação não gera inspeção de ponta de asa.
- B-11: voo com a leitura rápida parada: a linha `TOQUE_1HZ` do blackbox traz "inclinação X°, nariz Y°" plausíveis.
- B-17: pane nativa ligada a peça quebrada: o botão da linha no Hangar = valor do diálogo de cobrança.
- B-16: comprar um usado e voar; nenhuma peça sobe ao ativar o monitoramento.
- B-19: pelo menu do MSFS, abastecer antes de soltar o freio (cancela), numa escala de motor ligado (invalida e cancela) e em voo (invalida e segue); conferir o Hangar = a bordo − não pago.
- B-14: com tempo bom e mais de 25 °C, motor reduzido em descida sem carb heat não forma gelo no carburador.
- H-4f: numa escala com o monitoramento desligado, chamar o caminhão pelo menu do MSFS; conferir a despesa "Combustível (caminhão do sim)" = galões × preço do dia e a perna seguinte iniciando sem "COMBUSTÍVEL DIVERGENTE".

## Notas
- Comandos do piloto de teste (`replay`, `fuzz`, `--repro`, `--start`, `--cut`, `--expect`, `--legs`, `--refuel`, `--state`, `--mutate`): `docs/agents/COMANDOS.md`; decisões no plano § 10.
- `replay` num worktree precisa de `--db <banco do UI>` (o banco padrão e a pasta dos blackboxes originais são procurados ao lado dele).
- Para exercitar cadeias no `fuzz`: `--flights "<sensor-logs>/20261208-0542-Cessna_C152-input.jsonl.gz@auto"` (com `--seed 7`, 2 cadeias em 20 casos).
- Sementes REC: 06/12 09h14 e 23h16 (acidente real), 07/12 06h33 e 08/12 05h42 (4 pernas: `--start` auto, 1240, 2440, 3290; a 3290 é a pane com pouso forçado; abastecimento real entre 1→2 e 3→4).
- Gravações reais começam com pacotes da tela de carregamento (posição 0/90, no ar): código que varre a linha do tempo deve ignorá-los.
- Blackbox grava em horário local; REC/`-input` em UTC (a H-4g converte pelo fuso do PC).
- O piloto de teste não escreve no banco do usuário. Com o app aberto, o build da UI falha por DLL travada: compile com `-p:OutDir=<pasta temporária>` ou num worktree.
- Permissão local (`.claude/settings.local.json`, fora do git): o Claude pode fazer commit/merge com `FC_ALLOW_PROTECTED=1` (liberado pelo usuário em 2026-12-09).
- PC do escritório: 4 GB, sem MSFS. SDK 2024 em `C:\MSFS 2024 SDK`.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\`.
- Worktree do Gemini `C:/PROJETOS/FLIGHTCAREERV6-gemini` (branch `feat/h4f-cadeia-pernas`) já integrado: pode ser reaproveitado.
