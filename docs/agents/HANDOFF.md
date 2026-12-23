# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar: **máximo 40 linhas, linhas curtas**.
> Não repita listas: bugs e funcionalidades em `docs/BACKLOG.md`, conferências em `docs/agents/TESTES-PENDENTES.md`, histórico em `docs/CHANGELOG.md`.

**Atualização:** 2026-12-23, Claude, PC de casa. Base `feat/component-health-system`.

## Estado
- **HANGAR-UX pronta e mesclada** (3 tarefas): um veredito por avião, "O que fazer" por prioridade, revisões sempre visíveis, só horas do jogo. Conferida em imagens geradas da tela; **falta clicar no app**.
- **Mercado mundial mesclado** (MERCADO-MUNDO, UI-MERCADO): anúncios em até 57 países, avião fica onde foi vendido, troca de matrícula no Hangar. Não visto no app aberto.
- Também entraram desde 21/12: DADOS-AVIOES, UI-MAPA, UI-ICAO, B-49 e B-50.
- **Troca de matrícula paga** (MATRICULA-TAXA): US$ 500 + 0,1 % do preço do modelo novo (`aircraft_registrations.json` › `changeFee`).
- Bugs abertos: só o B-51 (P3).
- Testes: 2375 + 214 do piloto de teste (23/12). Nada disso foi testado no MSFS.

## Próxima tarefa
1. **Usuário, no app:** abrir o Hangar e o Mercado e conferir as telas novas (`TESTES-PENDENTES.md` § 1).
2. **Código, em andamento em outra sessão: MERCADO-VIVO-1** (estoque médio por modelo e entradas hora a hora). Spec em `docs/reviews/MERCADO-VIVO-1-spec.md`; plano em `docs/plans/mercado-vivo.md`.
3. **Usuário, no MSFS:** roteiro da F-3c, C152 com `SimVarProbe circuits --pull 5` (`TESTES-PENDENTES.md` § 2).
4. Depois, à escolha do usuário (sem P1 nem P2 aberto): B-51, panes dos outros circuitos (resto da F-3), F-5, F-6 ou F-11.

## Decisões abertas (usuário)
- Confirmar estimativas: anos de produção (`aircraft_valuation.json` › `productionYears`), disjuntores (`component_catalog.json` › `circuitBreakers`) e F-3c (reparo US$ 300, peso 60, dano de 20 %).
- Hangar: seguro vencido conta como "não pode voar" e peça importante sem inspeção recente como "com ressalvas" (`plans/hangar-ux.md` § 6): manter?
- Mercado: pesos dos anúncios por país (pedido de 23/12: mais aviões no país da base inicial; proposta 40 % base, 20 % continente, 40 % mundo, na MERCADO-VIVO-1), valor da taxa de matrícula, e propostas da MERCADO-VIVO-1 (`plans/mercado-vivo.md` › Decisões).
- As demais estão no fim do `BACKLOG.md`.

## Notas
- Com o app aberto, o build da UI falha por DLL travada: compile num worktree ou com `-p:OutDir=<pasta temporária>`.
- O Claude pode fazer commit e merge na base com `FC_ALLOW_PROTECTED=1` (liberado pelo usuário em 09/12). Se a base não estiver no checkout principal, faça o merge num worktree.
- Banco real: só leitura. Gravar exige app fechado, backup e autorização. Backups `flightcareer-backup-*.db` ao lado do banco do UI.
- Piloto de teste: comandos, sementes e cuidados em `docs/agents/COMANDOS.md`.
- PC do escritório: 4 GB, sem MSFS. SDK 2024 em `C:\MSFS 2024 SDK`.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\`.
