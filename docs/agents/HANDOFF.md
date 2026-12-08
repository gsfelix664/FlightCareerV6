# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-08 (84ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** piloto de teste com mutações/caos (H-3), clima/solo/luzes (H-4a, H-4c, H-4d), lote `fuzz` (H-4b) e rotas/abastecimento no caminho (H-4e, achado **B-18**) integrados. Analisado o voo de 08/12 05h42 (C152, pane do motor e pouso fora de pista perto de SDOI): cobranças e contrato certos; achado **B-17** (rótulo de $6.400 no Hangar). Auditoria agora mede a duração em tempo de jogo (16× dava falso alarme). **2.003 + 150 testes** passando.

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. **B-18** (P2): combustível abastecido no solo com o voo monitorado sai de graça (achado da H-4e).
2. **B-16** (P2): peças de avião usado/migrado provisionadas a ±3 % sobem de graça no 1º voo.
3. Specs pendentes do piloto de teste (plano § 10): **H-4f** (cadeia de duas pernas com abastecimento pago) e **H-4g** (sementes por perna `arquivo@início`, recorte da linha do tempo na perna e desfecho do blackbox original, fecha o B-12).
4. P3: B-17, B-12, B-13 (refinish paga 2×), B-11, B-9, B-6, B-3, B-4.

## Notas
- Comandos do piloto de teste (`replay`, `fuzz`, `--repro`, `--start`, `--state`): `docs/agents/COMANDOS.md`; decisões no plano § 10; revisões em `docs/reviews/H-4*-revisao.md`.
- Sementes REC: 06/12 09h14 e 23h16 (acidente real, B-12), 07/12 06h33 e **08/12 05h42** (4 pernas: `--start` auto, 1240, 2440, 3290; a 3290 é a pane com pouso forçado).
- 2º lote de 100 (4 sementes): 24 FALHA = 12 B-16 (PS-CIB), 6 B-12, 4 B-13, 4 pausa (corrigidas nesta sessão).
- Gravações reais começam com pacotes da tela de carregamento (posição 0/90, no ar): código que varre a linha do tempo deve ignorá-los.
- O piloto de teste não escreve no banco do usuário; o app aberto trava o build da UI: teste num worktree separado ou com `-p:OutDir=<pasta temporária>`.
- PC do escritório: 4 GB, sem MSFS. SDK 2024 em `C:\MSFS 2024 SDK`.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
- Worktree do Gemini `C:/PROJETOS/FLIGHTCAREERV6-gemini` (branch `feat/h-4e-rotas`) já integrado: pode ser reaproveitado na próxima delegação.
