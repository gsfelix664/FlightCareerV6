# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-08 (82ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** B-10 feito (Gemini implementou, Claude revisou e aprovou): `PositionJumpDetector` (Domain/Integrity) invalida o voo quando a posição salta mais que `max(GS, 30 kt) × Δt × taxa × 2 + 1 km` entre pacotes, sem slew; ignora tela de carregamento. Replay dos 3 voos gravados: os normais seguem sem invalidação, os 3 com `--chaos teleport` invalidam. Build 0 erros, **2.003 testes** + 29 do piloto de teste (0 ignorados). Não testado no MSFS ao vivo.

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. Investigar o replay de `20261206-2316-C172SP_G1000_Passengers`: termina em PERDA TOTAL sem `FlightOutcome` (4 FALHA, 1 invariante `xp`), igual antes do B-10. Ver se o voo real teve crash (blackbox) ou se é defeito; se for defeito, abrir `B-n` no BACKLOG.
2. Depois: F-1 restante, a H-4 (gerador sintético e `fuzz --runs N`, `docs/plans/piloto-teste-automatico.md` § 10). P3: B-11, B-9, B-6, B-3, B-4.

## Notas
- Comandos do piloto de teste (inclusive `--mutate`/`--chaos`): `docs/agents/COMANDOS.md`; decisões no plano § 10; revisões em `docs/reviews/H-3-revisao.md` e `B-10-revisao.md`.
- Gravações reais começam com pacotes da tela de carregamento (posição 0/90, no ar): todo código novo que varre a linha do tempo deve ignorá-los.
- O piloto de teste não escreve no banco do usuário e grava blackbox e `app-errors.log` na pasta do próprio exe.
- Voos gravados (REC, 59 MB): só 3 (06/12 09h14 e 23h16, 07/12 06h33); manter como base de regressão. `antes-voo1.db` (25 MB) na mesma pasta é backup antigo.
- Worktrees do Gemini integrados (podem ser removidos): `FLIGHTCAREERV6-gemini` (branch `fix/b10-salto-posicao`), `-gemini-h`, `-gemini-b7`.
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
