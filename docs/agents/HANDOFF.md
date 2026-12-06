# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-06 (75ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** piloto de teste sem interface pronto (H-1 e H-2 do `plans/piloto-teste-automatico.md` § 10). `FlightCareer.TestPilot replay` reproduz um voo gravado pelo pipeline real, com relógio virtual, sobre uma cópia do banco, e audita a carreira (20 verificações). Voo 1 de 06/12: 36,7 min em ~6 s, pago e com 20 OK. Build 0 erros, **1.969 testes** + **3** em `FlightCareer.TestPilot.Tests`.

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
1. Primeiro P2 do BACKLOG (B-2 pneus; B-5 e B-7 são da mesma área de toque). Use o piloto de teste para reproduzir antes e depois da correção:
   `dotnet run --project src/FlightCareer.TestPilot -- replay "%LOCALAPPDATA%\FlightCareer\sensor-logs\<voo>-input.jsonl.gz"` (REC irmãos achados sozinhos; banco padrão = o do UI, só leitura). Relatório em `src/FlightCareer.TestPilot/bin/Debug/net10.0-windows/logs/test-pilot/<data-hora>/resumo.md`.
2. O voo 1 não tem a leitura rápida (`fast`): os toques dele caem no cálculo de 1 Hz (B-7). Para B-2/B-5, prefira o voo 2 (REC completo), se o usuário gravar.
3. F-1 restante: H-3 (mutações e caos com semente) e H-4 (gerador sintético e lote `fuzz`); o `ShortFlightScenario` já serve de base.

## Notas
- Comandos e opções do piloto de teste: `docs/agents/COMANDOS.md`; decisões no plano § 10. Testes de integração: `dotnet test src/FlightCareer.TestPilot.Tests`.
- O piloto de teste não escreve no banco do usuário (backup online só leitura) e grava blackbox e `app-errors.log` na pasta do próprio exe.
- Worktree do Gemini desta tarefa: `C:\PROJETOS\FLIGHTCAREERV6-gemini-h` (branches já integradas; pode remover).
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
