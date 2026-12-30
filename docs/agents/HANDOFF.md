# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar: **máximo 40 linhas, linhas curtas**.
> Não repita listas: bugs e funcionalidades em `docs/BACKLOG.md`, conferências em `docs/agents/TESTES-PENDENTES.md` (app) e `docs/agents/TESTES-MSFS.md` (simulador), histórico em `docs/CHANGELOG.md`.

**Atualização:** 2026-12-30, Claude, PC de casa. Base `feat/component-health-system`.

## Estado
- **HANGAR-UX pronta e mesclada** (3 tarefas): um veredito por avião, "O que fazer" por prioridade, revisões sempre visíveis, só horas do jogo. Conferida em imagens geradas da tela; **falta clicar no app**.
- **Mercado mundial mesclado** (MERCADO-MUNDO, UI-MERCADO): anúncios em até 57 países, avião fica onde foi vendido, troca de matrícula no Hangar. Não visto no app aberto.
- **Seguro sem lucro** (SEGURO-FRAUDE, 30/12): paga até o preço pago; por acidente em 100 h voadas, prêmio +50 % e franquia +10 pontos. Simulado; não visto no app aberto.
- **Troca de matrícula paga** (MATRICULA-TAXA): US$ 500 + 0,1 % do preço do modelo novo (`aircraft_registrations.json` › `changeFee`).
- **Mercado por região** (MERCADO-REGIAO): 40/40/20 (base / continente / mundo), +50 % de anúncios, mínimo de 1 por grupo no país da base (menos `raro`) e filtro `REGIÃO`. Na 1ª abertura os anúncios do mercado são refeitos uma vez; os do piloto ficam. Não visto no app aberto.
- **Tier do aeroporto no mercado** (MERCADO-TIER): anúncios novos 25/35/40 em Tier 1/2/3 (`market_stock.json` › `tierShares`).
- **Horas das peças de usado** (HORAS-USADO): coerentes com a saúde; aviões já comprados são corrigidos ao abrir o app. Não visto no app aberto.
- **Estados das peças** (ROTULO-DESGASTE): Ótima, Normal, Atenção, Crítica e Quebrada no Hangar e no HUD; o Mercado segue com "Bom"/"Íntegro".
- **Anual cobre o óleo** (ANUAL-COBRE-OLEO): com a anual em "O que fazer", o óleo só aparece por prazo. Não visto no app aberto.
- **Translado pelo Hangar** (TRANSLADO-ORIGEM): sai do pátio do avião selecionado; botão "Tornar ativa". Não visto no app aberto.
- **Tela de translado** (TRANSLADO-BOTOES, TRANSLADO-ALCANCE): botões acesos quando liberados, combustível com a margem, aviso com o mínimo de escalas. Não visto no app aberto.
- **Altímetro nos contratos** (B-52) e **mapa sem o que já foi cumprido** (B-53) e **repique que contava TGL** (B-54): corrigidos em 28/12, falta conferir (repetir A5 e A6).
- Bug aberto: B-51 (P3). B-55 (atitude só no contato) corrigido em 30/12, conferir no A11. Testes no MSFS em andamento desde 28/12: A1 a A4 e A7 a A10 ok.
- Testes: 2507 + 214 do piloto de teste (30/12). Nada disso foi testado no MSFS.

## Próxima tarefa
1. **Usuário, no app:** abrir o Hangar e o Mercado e conferir as telas novas (`TESTES-PENDENTES.md` § 1).
2. **Usuário, no MSFS:** seguir `TESTES-MSFS.md` e ditar os resultados ("A5 ok"). O Claude marca lá, abre `B-n` para as falhas e apaga do BACKLOG o que passou.
3. **Corrigir as falhas dos testes** que aparecerem (P1 na frente). Sem falha, à escolha do usuário: etapa 2 do mercado (demanda por categoria, `plans/mercado-vivo.md`), B-51, panes dos outros circuitos (resto da F-3), F-5, F-6 ou F-11.

## Decisões abertas (usuário)
- Confirmar estimativas: anos de produção (`aircraft_valuation.json` › `productionYears`), disjuntores (`component_catalog.json` › `circuitBreakers`) e F-3c (reparo US$ 300, peso 60, dano de 20 %).
- Hangar: seguro vencido conta como "não pode voar" e peça importante sem inspeção recente como "com ressalvas" (`plans/hangar-ux.md` § 6): manter?
- Mercado: valor da taxa de matrícula, e propostas da MERCADO-VIVO-1 (`plans/mercado-vivo.md` › Decisões).
- As demais estão no fim do `BACKLOG.md`.

## Notas
- Com o app aberto, o build da UI falha por DLL travada: compile num worktree ou com `-p:OutDir=<pasta temporária>`.
- O Claude pode fazer commit e merge na base com `FC_ALLOW_PROTECTED=1` (liberado pelo usuário em 09/12). Se a base não estiver no checkout principal, faça o merge num worktree.
- Banco real: só leitura. Gravar exige app fechado, backup e autorização. Backups `flightcareer-backup-*.db` ao lado do banco do UI.
- Piloto de teste: comandos, sementes e cuidados em `docs/agents/COMANDOS.md`.
- PC do escritório: 4 GB, sem MSFS. SDK 2024 em `C:\MSFS 2024 SDK`.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\`.
