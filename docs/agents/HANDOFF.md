# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-08 (85ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** **B-18 corrigido** (Gemini implementou, Claude revisou e fez o merge): combustível posto no solo com o voo ativo é cobrado ao preço do aeródromo mais próximo (`GroundRefuelDetector` + `FlightMonitor.ChargeStopoverFuel`). Decisão do usuário em `docs/sistemas/combustivel.md`; revisão em `docs/reviews/B-18-revisao.md`. **2.015 + 151 testes** passando (1 em Skip: B-13). Não testado no MSFS.

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
0. **B-19 em andamento (revisar primeiro):** regra única de combustível (decisão do usuário 08/12, substitui a cobrança do B-18): combustível posto com o monitoramento ligado fica fora do Hangar; antes de ativar cancela; no solo com voo ativo invalida e cancela; em voo invalida e segue até o pouso. Spec em `docs/reviews/B-19-spec.md`; o Gemini rodou no worktree `FLIGHTCAREERV6-gemini`, branch `fix/b19-combustivel-regra-unica`. Falta: `tools/agents/review-pack.sh B-19 fix/b19-combustivel-regra-unica`, revisão linha a linha do `FlightMonitor.cs`, replay do C152 de 07/12 com `stopgo=5;groundfuel=8` (`--db` do UI), merge, decisão em `combustivel.md` (seção Decisões), BACKLOG (B-19 em "Feito"; B-18 sai) e passagem.
1. **B-16** (P2): peças de avião usado/migrado provisionadas a ±3 % sobem de graça no 1º voo (correção sugerida no BACKLOG).
2. Outros P2 abertos: **B-13** (finalização dupla paga 2×; teste `Replay_ChaosRefinish_DoesNotPayTwice` em Skip) e **B-14** (`AMBIENT PRECIP STATE` é máscara).
3. Specs pendentes do piloto de teste (plano § 10): **H-4f** (cadeia de duas pernas com abastecimento pago) e **H-4g** (sementes por perna `arquivo@início`, recorte da linha do tempo na perna e desfecho do blackbox original, fecha o B-12).
4. P3: B-17, B-12, B-15, B-11, B-9, B-6, B-3, B-4.

## Conferir no voo (MSFS)
- B-18: numa escala de motor ligado, abastecer pelo menu: aviso "ABASTECIMENTO" ~10 s depois e despesa "Combustível na escala (ICAO)" no extrato.

## Notas
- Comandos do piloto de teste (`replay`, `fuzz`, `--repro`, `--start`, `--state`, `--mutate`): `docs/agents/COMANDOS.md`; decisões no plano § 10.
- `replay` num worktree precisa de `--db <banco do UI>` (o banco padrão é procurado no próprio worktree).
- Mutações de rota (`groundfuel`, `divert`...) se ancoram no **último pouso da gravação inteira**: em gravação de várias pernas não mudam a perna reproduzida (H-4g). Para `groundfuel` na escala use `stopgo=5;groundfuel=8` no C152 de 07/12 06h33.
- Sementes REC: 06/12 09h14 e 23h16 (acidente real, B-12), 07/12 06h33 e 08/12 05h42 (4 pernas: `--start` auto, 1240, 2440, 3290; a 3290 é a pane com pouso forçado).
- Gravações reais começam com pacotes da tela de carregamento (posição 0/90, no ar): código que varre a linha do tempo deve ignorá-los.
- O piloto de teste não escreve no banco do usuário; o app aberto trava o build da UI: teste num worktree separado ou com `-p:OutDir=<pasta temporária>`.
- PC do escritório: 4 GB, sem MSFS. SDK 2024 em `C:\MSFS 2024 SDK`.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
- Worktree do Gemini `C:/PROJETOS/FLIGHTCAREERV6-gemini` (branch `fix/b18-combustivel-escala`) já integrado: pode ser reaproveitado na próxima delegação.
