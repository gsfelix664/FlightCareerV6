# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-06 (74ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** REC grava tudo o que o addon recebe (`-input.jsonl.gz`, completo desde REC-INPUT-2). **TP-0** pronto: janela Debug › "Reproduzir voo gravado" injeta o voo no app (falta o usuário testar). Build 0 erros, **1.958 testes**.

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. Resultado do teste da TP-0 com o voo 1 (`20261206-0914-C172SP_G1000_Passengers-input.jsonl.gz`, começar no marcador "cliquei em iniciar voo no addon"): o pipeline roda, paga, grava? Bugs vão para o `BACKLOG.md`. Obs.: o voo 1 não tem `fast` (toques não serão detectados nele); o voo 2 terá.
2. Analisar o voo 2 (abusivo), se feito. Roteiro: `docs/plans/piloto-teste-automatico.md` § 6.
3. Depois: TP-7 (auditoria automática) e TP-5/TP-6 (mutação e caos), § 9 do plano; specs para o Gemini.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK` (não traz a lista de Key Events; use docs.flightsimulator.com). PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
