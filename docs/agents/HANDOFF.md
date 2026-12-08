# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-08 (83ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** investigado o replay de 06/12 23h16: o PERDA TOTAL é um **acidente real** (estol/parafuso numa curva baixa depois do TGL; o blackbox do app ao vivo tem o mesmo `CRASH_ADDON`). O pipeline está certo; as 4 FALHA vêm da auditoria, que espera voo entregue → aberto **B-12** (P3). Sem mudança de código. Antes disso: B-10 feito, **2.003 testes** + 29 do piloto de teste.

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. Sem P1/P2 abertos: F-1 restante (ver BACKLOG) ou a H-4 (gerador sintético e `fuzz --runs N`, `docs/plans/piloto-teste-automatico.md` § 10). Perguntar ao usuário qual.
2. P3: B-12 (auditoria em voo com acidente), B-11, B-9, B-6, B-3, B-4.

## Notas
- Comandos do piloto de teste (inclusive `--mutate`/`--chaos`): `docs/agents/COMANDOS.md`; decisões no plano § 10; revisões em `docs/reviews/H-3-revisao.md` e `B-10-revisao.md`.
- Gravações reais começam com pacotes da tela de carregamento (posição 0/90, no ar): todo código novo que varre a linha do tempo deve ignorá-los.
- O piloto de teste não escreve no banco do usuário e grava blackbox e `app-errors.log` na pasta do próprio exe.
- Voos gravados (REC, 59 MB): só 3 (06/12 09h14 e 23h16, 07/12 06h33); manter como base de regressão. O de 23h16 termina em acidente real (FALHA esperadas até o B-12). `antes-voo1.db` (25 MB) na mesma pasta é backup antigo.
- Worktrees do Gemini integrados (podem ser removidos): `FLIGHTCAREERV6-gemini` (branch `fix/b10-salto-posicao`), `-gemini-h`, `-gemini-b7`.
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
