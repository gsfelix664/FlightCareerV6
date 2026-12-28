# FlightCareer V6 — Instruções do Claude

@AGENTS.md

O guia acima (`AGENTS.md`) é a fonte de verdade sobre arquitetura, comandos, regras técnicas e o índice dos sistemas (estado em `docs/sistemas/`). Este arquivo traz apenas o que é específico do Claude.

## Você divide o repositório com o Gemini

- O Gemini também programa aqui (instruções dele em `gemini.md` e `docs/plans/INSTRUCOES-GEMINI.md`). Sigam as mesmas regras de `AGENTS.md` › 4. Trabalho em dupla.
- Comece lendo `docs/agents/HANDOFF.md`; o restante (git, uma tarefa por sessão, CHANGELOG como `(Claude)`, sistemas) segue `AGENTS.md` › 4 e 8.

## Como trabalhar

- Responda ao usuário em português.
- Rode `dotnet build src/FlightCareer.slnx` e `dotnet test src/FlightCareer.Tests` antes de dar algo como pronto. Diga com clareza o que depende do MSFS e não foi testado.
- Para afirmações sobre o MSFS/SimConnect (nomes de eventos, SimVars, comportamento do wear and tear nativo), confira a documentação do SDK em vez de confiar na memória ou nos comentários do código.
- Para estes arquivos quentes, leia o arquivo inteiro antes de editar: `ComponentFlightSession.cs`, `SimFailureActuator.cs`, `FlightMonitor.cs`, `SimConnectService.cs`, `SimTelemetry.cs`.
- Scripts auxiliares e arquivos temporários ficam no scratchpad, nunca no repositório (exceção: as ferramentas versionadas de `tools/agents/`).

## Piloto de teste (voos simulados sem o MSFS)

Existe um piloto de teste automático, sem interface: o console `src/FlightCareer.TestPilot` (desde 2026-12-06, tarefas H-1/H-2 de `docs/plans/piloto-teste-automatico.md`).
- **O que faz:** reproduz um voo gravado (`<voo>-input.jsonl.gz` + CSV do REC, em `%LOCALAPPDATA%\FlightCareer\sensor-logs\`) pelo pipeline real (`SimConnectService` em modo debug → `FlightMonitor` → `FlightService`, peças e panes). Usa relógio virtual (um voo de 37 min roda em ~6 s) e uma cópia do banco. Depois audita a carreira com 20 verificações (saldo, receita, XP, horas, peças, combustível, blackbox...) e grava `relatorio.csv` e `resumo.md`.
- **Comando:** `dotnet run --project src/FlightCareer.TestPilot -- replay "<voo>-input.jsonl.gz"`. Os REC irmãos são achados sozinhos e o banco padrão é o do UI, só lido. O relatório fica em `src/FlightCareer.TestPilot/bin/Debug/net10.0-windows/logs/test-pilot/<data-hora>/`. Opções (`--pilot`, `--aircraft`, `--mission`, `--start`, `--seed`, `--keep-db`...) e códigos de saída: `docs/agents/COMANDOS.md`.
- **Quando usar:** antes e depois de corrigir defeitos de voo, pouso, desgaste, economia ou missões; e em qualquer máquina sem o simulador, se houver voo gravado. O relatório ao usuário continua dizendo "não testado no MSFS" para o que depende do simulador ao vivo.
- **Testes de integração** (voo sintético curto, mesma semente dá o mesmo resultado): `dotnet test src/FlightCareer.TestPilot.Tests`. Rode-os também quando a tarefa mexer no pipeline de voo.
- **Regra de código:** o pipeline de voo lê o tempo por `IClock` (`Domain/Utils/Clock.cs`) e o acaso por `IRandomSource`. Nunca `DateTime.Now`/`UtcNow` nem `Stopwatch` direto em código novo do voo: isso quebra o relógio virtual e o determinismo.
- **Limites atuais:**
  - o voo 1 de 06/12 não tem o fluxo rápido do toque, então os pousos dele caem no cálculo errado do B-7 (BACKLOG);
  - mutações/caos (H-3) e o gerador de voos sintéticos em lote (H-4) já existem: comando `fuzz` em `docs/agents/COMANDOS.md`;
  - decisões e pendências: plano § 10.

## Orquestrando o Gemini (você revisa, ele implementa)

Antes de delegar ou revisar, leia `docs/agents/ORQUESTRACAO.md` (fluxo, travas, checklist) e `docs/agents/MODELO-SPEC.md`.

- `tools/agents/gemini-task.sh <ID> <branch> <spec>` em segundo plano; revisão com `tools/agents/review-pack.sh <ID> <branch>`; veredito em `docs/reviews/`; máx. 2 rodadas de CORRIGIR.
- Merge na base só após APROVADO: `FC_ALLOW_PROTECTED=1 git merge --no-ff <branch>`. Push só quando o usuário pedir.
- Decisões do usuário: **arquivos quentes** (2026-11-15) e **dados de catálogo** com mais de ~20 linhas (2026-11-16) também vão para o Gemini, com spec detalhada; você revisa quentes linha a linha e dados por amostragem. Pesquisa, SDK, planos e arquitetura continuam com você.
