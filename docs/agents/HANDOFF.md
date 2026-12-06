# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-06 (74ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** TAILSTRIKE-LEVE e REC-INPUT integrados (o REC grava também `-input.jsonl.gz`, tudo o que o addon recebe). Build 0 erros, **1.956 testes**.

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. **Analisar os dois voos de referência do C152** (normal e abusivo; roteiro em `docs/plans/piloto-teste-automatico.md` § 6). Logs em `%LocalAppData%\FlightCareer\sensor-logs\` (CSV, `-context.json`, `-input.jsonl.gz`, `antes-voo<N>.db`). Cada bug vira linha em `BACKLOG.md`.
2. Tirar dos dois voos os perfis por fase e escrever as specs de TP-0 (reprodução) e TP-1 (gerador) para o Gemini. Voos de teste vão na carreira principal (decidido).

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK` (não traz a lista de Key Events; use docs.flightsimulator.com). PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
