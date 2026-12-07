# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-07 (78ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** Corrigido o defeito em que a aeronave destruída num crash (Hangar: "PERDA TOTAL") ainda podia iniciar voo: `FlightDispatchCheck` (Domain) bloqueia perda total, interdição e peça quebrada que impede voo no "Iniciar voo" e no translado imediato. B-2 segue como na sessão anterior (pneus 75/60 ciclos, mantido pelo usuário). Build 0 erros, **1.982 testes**. Não testado no app/MSFS ao vivo (conferir com a aeronave que caiu).

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. **B-5** (quique reaplica dano de toque): o voo 2 (C152, 07/12, leitura rápida) já está gravado e analisado; ciclos OK, falta o dano de toque do 2º contato (detalhe e números no BACKLOG). Piloto de teste:
   `dotnet run --project src/FlightCareer.TestPilot -- replay "%LOCALAPPDATA%\FlightCareer\sensor-logs\20261207-0633-Cessna_C152-input.jsonl.gz" --keep-db` (com o app aberto: compilar com `-p:OutDir=<temp>` e passar `--db`).
2. **B-8** (ponta de asa com limite genérico de 7°): limite por classe/geometria, como o B-1.
3. F-1 restante: H-3 (mutações e caos com semente) e H-4 (gerador sintético e lote `fuzz`).

## Notas
- Comandos e opções do piloto de teste: `docs/agents/COMANDOS.md`; decisões no plano § 10. Testes de integração: `dotnet test src/FlightCareer.TestPilot.Tests`.
- O piloto de teste não escreve no banco do usuário (backup online só leitura) e grava blackbox e `app-errors.log` na pasta do próprio exe.
- Worktrees do Gemini já integrados (podem ser removidos): `FLIGHTCAREERV6-gemini-h`, `FLIGHTCAREERV6-gemini-b7`.
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
