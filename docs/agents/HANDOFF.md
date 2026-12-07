# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-07 (81ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** H-3 feito (Gemini implementou, Claude revisou com 3 ajustes). Piloto de teste com `--mutate` (`vs`, `g`, `bank`, `tdspeed`, `noflaps`, `nolights`, `engcut`) e `--chaos` (`fuelzero`, `teleport`, `slewair`, `pause`, `ctd`), repetíveis por `--seed`. A auditoria separa `Invariante` (sempre FALHA) de `Esperado` (AVISO em cenário). Build 0 erros, **1.994 testes** + 28 do piloto de teste (1 ignorado: B-10). Não testado no MSFS ao vivo.

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. **B-10 (P2):** salto de posição sem slew não invalida o voo (achado do `--chaos teleport`). Ao corrigir, tire o `Skip` de `ChaosTests.Replay_ChaosTeleport_Invalidates` e rode `replay <voo> --chaos teleport`.
2. Depois: F-1 restante, a H-4 (gerador sintético e `fuzz --runs N`, `docs/plans/piloto-teste-automatico.md` § 10). P3: B-11, B-9, B-6, B-3, B-4.

## Notas
- Comandos do piloto de teste (inclusive `--mutate`/`--chaos`): `docs/agents/COMANDOS.md`; decisões no plano § 10; revisão em `docs/reviews/H-3-revisao.md`.
- Gravações reais começam com pacotes da tela de carregamento (posição 0/90, no ar): todo código novo que varre a linha do tempo deve ignorá-los.
- O piloto de teste não escreve no banco do usuário e grava blackbox e `app-errors.log` na pasta do próprio exe.
- Worktrees do Gemini integrados (podem ser removidos): `FLIGHTCAREERV6-gemini` (branch `feat/testpilot-h3`), `-gemini-h`, `-gemini-b7`.
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
