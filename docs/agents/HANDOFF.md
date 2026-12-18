# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-18 (121ª sessão, layout do login e do novo piloto), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** B-46 corrigido (as mutações de toque do piloto de teste cobrem os quiques); nenhum bug aberto no BACKLOG. B-41 a B-45 por conferir no app. Simulação do C152 de 17/12 no banco real (relatório `docs/reviews/simulacao-c152-20261217.md`; backups `flightcareer-backup-20261217-antes-cadeia-c152.db` e `...-20261216-antes-16-voos.db` ao lado do banco do UI). Testes 2240 + 203 (18/12); nada testado no MSFS e telas por conferir.
## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.
## Próxima tarefa
1. **F-3c (código, Opus para a spec):** `electricalMap` do C152 e do C172 G1000 e atuação do disjuntor no `SimFailureActuator` (`plans/iluminacao-panes-disjuntor.md` §§ 3, 4 e 7; C152 sem rearme). **No MSFS (usuário):** C152, flap com `--pull 5` e circuito do pitot.
2. **Confirmar com o usuário (estimativas):** anos de produção (`aircraft_valuation.json` › `productionYears`) e valores do disjuntor (`component_catalog.json` › `circuitBreakers`).
## Conferir no voo (MSFS)
- Layout (só o app): Seleção de Piloto com a lixeira inteira; Novo Piloto com o botão INICIAR CARREIRA visível e lista de dificuldade escura; lista de ordenação do quadro de missões igual a antes (estilo movido para `Themes/Quadro.xaml`).
- B-45 (só o app): vender um avião com pane aberta e ver `AircraftDefects` sem linhas dele; na 1ª abertura as 8 órfãs do banco real somem. B-44 (só o app): ordenar por "Maior XP" e ver os "≈ XP" em ordem decrescente. B-43 (só o app): circuito em menos de 13,5 min sem "Prazo Cumprido" no resumo do XP. B-42 (só o app): trocar o óleo; bomba e radiador mantêm saúde e horas. B-41 (só o app): avião em SILL (Tier 4), preço por galão do Hangar = o do briefing (~US$ 8,28).
- 17/12 (só o app): SDLU → SBGP mostra "Bagagem: 15 lb" no quadro, no chip e no roteiro, e o nome do tipo só na etiqueta. Com C172 no MSFS e C152 no Hangar, o W&B mostra MTOW 1.670 e nenhum aviso de sobrepeso. Aceitar ou iniciar dois translados juntos abre "Contratos Incompatíveis (NO-GO)"; o par SBGP + SDAM já aceito exige descartar um.
- B-32: bimotor, pane no motor 2: cai só o 2; fogo no 2 apaga cortando o combustível do 2; reparo no Hangar libera o 2. Os comandos dos motores 2 a 4 nunca foram vistos agindo no simulador.
- B-36 (só o app): fechar por algumas horas e abrir o Mercado: anúncios mudam, 95 a 110 ativos, saldo certo se o avião do piloto foi vendido. B-33, B-34 e B-38: ver BACKLOG.
- B-35/B-39 (só o app): Mercado com usados antigos bem mais baratos; venda com "Ano 1980" no C152, "Ano 2012" no King Air e "DESCONTO (20%)"; Hangar com "Valor segurado" do King Air ≈ US$ 4,38 milhões.
- COTA-QUADRO (só o app): contratos por dia dentro da faixa do tier (3: 50 a 70; 2: 100 a 140). Em 17/12 o banco real bateu com a cota (SBMT 106, SDLU 64); falta ver mudar no dia seguinte: SBMT 128 e SDLU 57 em 18/12. Quadro acima da cota desce aos poucos (~5 % por minuto na tela de missões). Cabeçalho do quadro sem os dois botões.
- QUADRO-FASES (só o app): quadro em fase 1 mostra todos os contratos, os bloqueados com "🔒 FASE n" e sem aceite; "Só da minha fase" os esconde. Rodízio VFR agora segue a semana da carreira.
- B-31: peça gasta que quebrar em voo: o alerta fala da própria peça; aviônico ou porta quebrada não derruba o elétrico nem vira trinca. B-30: bimotor com ave ou bronzina: só um motor cai no Hangar. B-29: DA62, partida dos dois motores: velas dos motores 1 e 2 com a mesma perda no Hangar. B-27: SR22/Bonanza em voo normal sem inspeção de RPM ou CHT; gravar com o REC para medir `nw-overstress-rate-39` (degraus vieram só do C152).
- B-28: pneu que furar ou murchar aparece sozinho como quebrado no Hangar; os outros mantêm a saúde.
- B-22/B-23: C152, menos de 10 s simulados acima de ~2754 RPM não gera inspeção; pneu abaixo de 10 % fura em poucos pousos.
- F-2 (só o app): parado num aeroporto fora do simulador (ex.: KPBI), quadro vazio com o texto do translado; contrato aceito com aeroporto sumido mostra o alerta "Devolver contrato". B-3 (só o app, sem voar): quadro e briefing com "Via XXXX (N NM)", N ≤ 200; sem estação perto, "METAR indisponível".
- B-20/B-4 (só o app): na 1ª abertura os tiers são recalculados (chamada que faltava, corrigida em 16/12); LPMA em Tier 1, SBJF em Tier 2, `SDNY` = "Aeroclube de Nova Iguaçu". Depois de sincronizar com o MSFS, continuam assim.
- B-6: voo com toque e arremetida: resumo do blackbox e tela de logs com o pouso final; pior toque na dica do cartão TOUCHDOWN.
- B-9: turboélice (C208, TBM...) tocando com ~8–10° de inclinação não gera inspeção de ponta de asa. B-11: voo com a leitura rápida parada: a linha `TOQUE_1HZ` do blackbox traz "inclinação X°, nariz Y°" plausíveis.
- B-17: pane nativa ligada a peça quebrada: o botão da linha no Hangar = valor do diálogo de cobrança. B-16: comprar um usado e voar; nenhuma peça sobe ao ativar o monitoramento.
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
- O piloto de teste não escreve no banco do usuário. Cadeia de vários voos com contratos do quadro: arnês fora do git em `src/FlightCareer.TestPilot/bin/Debug/net10.0-windows/logs/test-pilot/cadeia-c152-20261217/arnes/` (gravar no banco real só com o app fechado, backup e conferência de que o banco não mudou). Com o app aberto, o build da UI falha por DLL travada: compile com `-p:OutDir=<pasta temporária>` ou num worktree.
- Permissão local (`.claude/settings.local.json`, fora do git): o Claude pode fazer commit/merge com `FC_ALLOW_PROTECTED=1` (liberado pelo usuário em 2026-12-09).
- PC do escritório: 4 GB, sem MSFS. SDK 2024 em `C:\MSFS 2024 SDK`. Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\`.
