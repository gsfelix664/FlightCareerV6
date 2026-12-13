# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-13 (98ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** **F-2 (AIRSIM-3) feita**: quadro e bots só usam aeroportos do simulador, e contrato aceito com aeroporto sumido é devolvido sem multa (2.083 + 171 testes; conferido com cópia do banco, não na tela). Antes: B-3, B-4, B-6, B-9, B-11, B-17, B-20 e a série H-4 (CHANGELOG). Não testado no MSFS. **Não há P1 nem P2 no BACKLOG.**

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. Só resta o bug B-15 (P3), que se fecha com um voo de céu limpo no MSFS (gravado ou ao vivo): conferir `AMBIENT IN CLOUD`. Sem o voo, seguir para as funcionalidades do BACKLOG: a próxima é a F-3 (panes por disjuntor/circuito, `plans/iluminacao-panes-disjuntor.md`); ler o plano e separar o que não depende do MSFS.
2. Dívida do piloto de teste (ver revisão da H-4f): `ReplayRunner.RunChainAsync` (~650 linhas) repete `RunAsync`; unificar antes de mexer de novo no fluxo de uma perna.

## Conferir no voo (MSFS)
- F-2 (só o app): parado num aeroporto fora do simulador (ex.: KPBI), quadro vazio com o texto do translado; contrato aceito com aeroporto sumido mostra o alerta "Devolver contrato".
- B-20/B-4 (só o app): na 1ª abertura os tiers são recalculados; LPMA em Tier 1, SBJF em Tier 2, `SDNY` = "Aeroclube de Nova Iguaçu". Depois de sincronizar com o MSFS, continuam assim.
- B-3 (só o app, sem voar): quadro e briefing com "Via XXXX (N NM)", N ≤ 200; sem estação perto, "METAR indisponível".
- B-6: voo com toque e arremetida: resumo do blackbox e tela de logs com o pouso final; pior toque na dica do cartão TOUCHDOWN.
- B-9: turboélice (C208, TBM...) tocando com ~8–10° de inclinação não gera inspeção de ponta de asa.
- B-11: voo com a leitura rápida parada: a linha `TOQUE_1HZ` do blackbox traz "inclinação X°, nariz Y°" plausíveis.
- B-17: pane nativa ligada a peça quebrada: o botão da linha no Hangar = valor do diálogo de cobrança.
- B-16: comprar um usado e voar; nenhuma peça sobe ao ativar o monitoramento.
- B-19: pelo menu do MSFS, abastecer antes de soltar o freio (cancela), numa escala de motor ligado (invalida e cancela) e em voo (invalida e segue); conferir o Hangar = a bordo − não pago.
- B-14: com tempo bom e mais de 25 °C, motor reduzido em descida sem carb heat não forma gelo no carburador.
- H-4f: numa escala com o monitoramento desligado, chamar o caminhão pelo menu do MSFS; conferir a despesa "Combustível (caminhão do sim)" = galões × preço do dia e a perna seguinte iniciando sem "COMBUSTÍVEL DIVERGENTE".

## Notas
- O `dotnet` pode responder em inglês: filtre testes também por `Passed!|Failed!` (o filtro do `AGENTS.md` § 3 só pega português e sai vazio).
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
- Worktree do Gemini `C:/PROJETOS/FLIGHTCAREERV6-gemini` (branch `feat/f2-missoes-so-simulador`) já integrado: pode ser reaproveitado.
