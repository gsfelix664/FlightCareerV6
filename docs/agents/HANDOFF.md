# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-16 (107ª sessão, 16 monomotores no piloto de teste), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** 16 monomotores a pistão voados numa cópia do banco (compra → venda): 26 OK em todos, nível 4 → 6, fase 2 conferida; abertos B-35 (revenda pelo ano da compra dá lucro), B-36 a B-38 e 3 decisões no BACKLOG. voo de 16/12 (C152, SDOI → SDLU, até 16x) analisado: registro correto, replay 26 OK; B-15, B-24, B-25 e B-26 conferidos no MSFS e fechados; abertos B-33 (óleo do C152 não aquece) e B-34 (duração na tela de logs). B-31 (modo da pane combina com a peça), B-30 (dano por grupo só no motor atingido) e B-29 (velas aquecedoras por motor) corrigidos, conferidos só por teste automático. B-28 (pane de uma peça danificava o grupo) e B-27 (estresse nativo abre só cautela) corrigidos e conferidos no piloto de teste. B-22 e B-23 conferidos só no piloto de teste. F-3a pronta, não testada no MSFS. O teste B-21 falha às vezes (~1 em 12), não é regressão.
## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.
## Próxima tarefa
0. **Corrigir B-35 (P2)**: guardar o ano de fabricação no avião do hangar e usá-lo na venda; B-36 e B-37 são no mesmo serviço. Depois **B-33 (P3)**, óleo do C152 sem aquecer (pode dar dano indevido em dia frio); depois B-34; depois B-32, efeito da pane sempre no motor 1: conferir no SDK os eventos e SimVars dos motores 2 a 4 (`SimFailureActuator` e `SimConnectService` são arquivos quentes); ou funcionalidade F-n. Bancos e planilhas em `src/FlightCareer.TestPilot/bin/Debug/net10.0-windows/logs/test-pilot/` (`frota-mono-20261216/`, com o arnês, `30-voos-20261214/` e `frota-pistao-20261214/`).
1. **No MSFS (usuário), C152 e C172 G1000:** solo, freio, motor cortado, bateria/aviônicos/luzes/pitot ligados: `dotnet run --project src/FlightCareer.SimVarProbe -- circuits --read-only`, depois sem `--read-only`; por fim `--pull <n>` num circuito mapeado, rearmando no cockpit 3D (ver se `Pulled` volta a 0). Saída em `%LocalAppData%\FlightCareer\probe-logs\`. Com os mapas: gravar `electricalMap` nos perfis e seguir para a F-3b/F-3c (`plans/iluminacao-panes-disjuntor.md`; todas as decisões tomadas na § 7).
   - Sem o MSFS: F-3b só com lógica pura (estado do disjuntor, sorteio transitória × persistente, insistência no rearme) ou B-21.
2. Dívida do piloto de teste (ver revisão da H-4f): `ReplayRunner.RunChainAsync` (~650 linhas) repete `RunAsync`; unificar antes de mexer de novo no fluxo de uma perna.

## Conferir no voo (MSFS)
- QUADRO-FASES (só o app): quadro em fase 1 mostra todos os contratos, os bloqueados com "🔒 FASE n" e sem aceite; "Só da minha fase" os esconde. Rodízio VFR agora segue a semana da carreira.
- B-31: peça gasta que quebrar em voo: o alerta fala da própria peça; aviônico ou porta quebrada não derruba o elétrico nem vira trinca. B-30: bimotor com ave ou bronzina: só um motor cai no Hangar. B-29: DA62, partida dos dois motores: velas dos motores 1 e 2 com a mesma perda no Hangar. B-27: SR22/Bonanza em voo normal sem inspeção de RPM ou CHT; gravar com o REC para medir `nw-overstress-rate-39` (degraus vieram só do C152).
- B-28: pneu que furar ou murchar aparece sozinho como quebrado no Hangar; os outros mantêm a saúde.
- B-22/B-23: C152, menos de 10 s simulados acima de ~2754 RPM não gera inspeção; pneu abaixo de 10 % fura em poucos pousos.
- F-2 (só o app): parado num aeroporto fora do simulador (ex.: KPBI), quadro vazio com o texto do translado; contrato aceito com aeroporto sumido mostra o alerta "Devolver contrato".
- B-20/B-4 (só o app): na 1ª abertura os tiers são recalculados (chamada que faltava, corrigida em 16/12); LPMA em Tier 1, SBJF em Tier 2, `SDNY` = "Aeroclube de Nova Iguaçu". Depois de sincronizar com o MSFS, continuam assim.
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
- O `dotnet` pode responder em inglês: filtre testes também por `Passed!|Failed!` (o filtro do `AGENTS.md` § 3 só pega português e sai vazio). - Comandos do piloto de teste (`replay`, `fuzz`, `--repro`, `--start`, `--cut`, `--expect`, `--legs`, `--refuel`, `--state`, `--mutate`): `docs/agents/COMANDOS.md`; decisões no plano § 10.
- `replay` num worktree precisa de `--db <banco do UI>` (o banco padrão e a pasta dos blackboxes originais são procurados ao lado dele).
- Para exercitar cadeias no `fuzz`: `--flights "<sensor-logs>/20261208-0542-Cessna_C152-input.jsonl.gz@auto"` (com `--seed 7`, 2 cadeias em 20 casos).
- Sementes REC: 06/12 09h14 e 23h16 (acidente real), 07/12 06h33, 16/12 05h08 (SDOI → SDLU, 16x) e 08/12 05h42 (4 pernas: `--start` auto, 1240, 2440, 3290; a 3290 é a pane com pouso forçado; abastecimento real entre 1→2 e 3→4).
- Gravações reais começam com pacotes da tela de carregamento (posição 0/90, no ar): código que varre a linha do tempo deve ignorá-los.
- Blackbox grava em horário local; REC/`-input` em UTC (a H-4g converte pelo fuso do PC).
- O piloto de teste não escreve no banco do usuário. Com o app aberto, o build da UI falha por DLL travada: compile com `-p:OutDir=<pasta temporária>` ou num worktree.
- Permissão local (`.claude/settings.local.json`, fora do git): o Claude pode fazer commit/merge com `FC_ALLOW_PROTECTED=1` (liberado pelo usuário em 2026-12-09).
- PC do escritório: 4 GB, sem MSFS. SDK 2024 em `C:\MSFS 2024 SDK`. Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\`.
