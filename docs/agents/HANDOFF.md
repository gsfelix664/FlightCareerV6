# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-30 (53ª sessão, noite sem supervisão: 4 tarefas pelo Gemini, revisadas pelo Claude), PC de casa. Base `feat/component-health-system`.
**Próximo passo:** o usuário confere a branch `preview/conferencia-noite` (as 4 juntas) e decide o que entra na base. Depois, push.

## Como trabalhar (o Gemini também pode seguir sozinho; decisão do usuário, 2026-11-29)
- Uma tarefa por branch, saindo da base; build e testes filtrados (`AGENTS.md` › 3); relatório em `docs/reviews/<ID>-relatorio.md`.
- **Aprovação = o usuário conferir na tela.** Merge na base só com o OK explícito (`FC_ALLOW_PROTECTED=1 git merge --no-ff`); push só quando ele pedir.
- `git add` só dos arquivos da tarefa (nunca `-A`). Teste com cópia do banco: `flightcareer.db` **e** `-wal`/`-shm`.

## Prontas para conferir (aprovadas na revisão, **só locais, sem push, fora da base**)
- `fix/escalas-progresso` (ESCALAS-PROG): voo com escalas em partes; violações de combustível/ordem persistem. Falta voo real no MSFS.
- `feat/hangar-efb-1`: seguro em 3 planos, RETA obrigatório, bloqueio do voo. `feat/hangar-efb-2` (sai da 1): tela nova do Hangar.
- `chore/quadro-limpeza` (QUADRO-LIMPEZA): só remoções, 27 testes a menos.
- `preview/conferencia-noite`: base + todas; build 0 erros, **1.573 testes**. Está no worktree `..\FLIGHTCAREERV6-gemini`, com cópia do banco na saída: `dotnet run --project ..\FLIGHTCAREERV6-gemini\src\FlightCareer.UI`.
- Merge na base, nesta ordem: escalas, hangar-efb-2 (traz a 1), quadro-limpeza; conflito só no CHANGELOG (manter os dois lados).
- **Push recusado** pelo classificador de permissões do Claude Code nesta noite; o usuário envia ou libera.

## Conferir na tela (usuário)
- Hangar: avião sem peças, grupo vermelho, clique no diagrama, divisores, compra de seguro, diálogo "Seguro vencido (NO-GO)". Visto só o C152 (capturas do revisor).
- Decidir: com seguro vencido o status segue "PRONTA PARA VOO"; selo "CRÍTICO" aparece em grupo não inspecionado; rótulos das barras de revisão cortam em tela estreita.
- Antigos: briefing com MSFS (checagem, METAR), roteiro do cheque, "0 / 1 + piloto", destinos novos no quadro, barra de XP.

## Tarefas restantes
1. **Teste da AIRSIM-2 (usuário, MSFS no menu):** copiar o banco antes; acompanhar `logs/airport-sync.log`.
2. **PC do escritório:** `git push origin fix/brief-linha feat/e2c-3`; integrar depois de conferidos.
3. **Fila:** AIRSIM-3, E2C-4, W&B/detecção, textos de RP. Precisam de spec; sem spec, pergunte ao usuário.
4. Base anterior: SimConnect fechado na saída não testado com o MSFS aberto; branches já integradas (`fix/cheque-briefing`, `fix/pax-sem-piloto`, `fix/translado-oficina`, `fix/vfr-ida-30nm`) podem ser apagadas; stash `REORG-CATEGORIAS` antigo; `main` muito atrás.

## Pendências
- Escalas: `DistanceNM` após parada vira reta até o destino; duas missões multi-escala juntas dividem o rastreador; ponto restaurado vale para outra missão com o mesmo identificador.
- Dados de aeroportos: `SDNY` aparece como "Aeroclube de Ushuaia" perto de SJJR; SBJF sem perfil `mro`; países sem oficina.
- Barra de carga do quadro não soma os 170 lb do piloto; panorâmico com 2-3 pax não cabe no C152.
- METAR sem estação própria usa a mais próxima em cache, sem avisar (`MetarService.ResolveNearestReportingStationsAsync`).
- `DbUpdateConcurrencyException` uma vez na sincronização de aeroportos (`SimAirportSyncStore` ~330-400).
- Peso do combustível fixo em 6,0 lbs/gal no briefing. Inspeções de `wear_rules.json` sem `description`; inspeção diferida pode ficar aberta sem pagar. Sensores do C152, `SimPauseDetector` no solo.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK` (casa). PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/` (hora local); REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
