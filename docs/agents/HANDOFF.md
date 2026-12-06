# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-06 (74ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** TAILSTRIKE-LEVE integrado (monomotor leve a pistão só marca cauda a partir de 14°). Build 0 erros, **1.955 testes**.

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. **Analisar o voo completo que o usuário vai fazer** (logs do REC foram zerados em 06/12; só haverá esse voo em `%LocalAppData%\FlightCareer\sensor-logs\`). Cada bug achado vira linha em `BACKLOG.md`.
2. Depois: F-1, piloto de teste automático (`docs/plans/piloto-teste-automatico.md`): escrever a spec da TP-1 e delegar ao Gemini. Antes, o usuário decide a § 5 (carreira separada).

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK` (não traz a lista de Key Events; use docs.flightsimulator.com). PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
