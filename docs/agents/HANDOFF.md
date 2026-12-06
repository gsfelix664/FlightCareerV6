# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-06 (74ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** REC grava tudo o que o addon recebe (`-input.jsonl.gz`). A reprodução pela interface (TP-0) esbarra nas travas do voo real e não alimenta o desgaste das peças: **mudança de rumo** para o piloto de teste sem interface (plano § 10). Build 0 erros, **1.958 testes**.

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. **H-1 e H-2** do `docs/plans/piloto-teste-automatico.md` § 10: spec (Opus) e delegação ao Gemini (`FlightMonitor` e `PersistentFailureService` são quentes). Pronto quando o voo 1 de 06/12 (`%LocalAppData%\FlightCareer\sensor-logs\20261206-0914-C172SP_G1000_Passengers*`) roda sem cliques e sai auditado.
2. Voo 2 (abusivo), se o usuário fizer: analisar e guardar como segundo voo de referência (§ 6).

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK` (não traz a lista de Key Events; use docs.flightsimulator.com). PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
