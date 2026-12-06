# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-06 (73ª sessão), Claude, PC de casa. Base `feat/component-health-system` (sincronizada com o GitHub).
**Estado:** na base tudo até ALT-AREA (área sintética 1.500–3.500 ft AGL). Docs limpos em 2026-12-06: specs, relatórios e revisões concluídos e 8 planos encerrados saíram (estão no git). Branch `fix/tgl-sem-toque` (worktree `FLIGHTCAREERV6-tgl`): teste de regressão do TGL pago sem toque (o voo de 05/12 rodou antes do TGL-QUIQUE), aguardando revisão e merge. Build 0 erros, **1.953 testes**.
**Próxima tarefa:** revisar e integrar `fix/tgl-sem-toque`; depois um item de "Corrigir" (menor risco) ou o usuário confere a lista abaixo.

## Conferir no app/MSFS (usuário)
- **Multipernas, INSTR-DIST, VISUAL-REF, escalas:** `docs/plans/roteiro-msfs-multipernas.md` § 1 a 8. Travou: mande `logs/app-errors.log`.
- **Diálogos** (Enter = Sim, Esc = Não); **TGL:** quique na decolagem → 0; pouso que quica e rola → 1. **Inspeções:** pouso duro → "Inspecionar"; anual libera o NO-GO.
- **Mercado/mapa/briefing:** filtros JATO/TURBOÉLICE, "Destino final", METAR, ícone do avião, linha magenta nas escalas. **Linha tracejada** não fica presa com o avião carregando.
- **Hangar:** Trem/Motor, "Reparar tudo", bimotor, A320, 747; batida gera dano frontal. **Faixa amarela (40–20 %):** `perda-desempenho-amarelo.md` § 3.
- **`SimPauseDetector`:** marcha lenta parada no solo não pode virar pausa. **Altitude 1.500–3.500 ft AGL** na área sintética.

## Corrigir (bugs e limitações conhecidos)
- `achados-voo-sdco.md` › Voos de 2 a 5/12: **tailstrike a 9,5°** (valor de avião de linha; falso positivo no C172 a 10,3°) e **pneus** −3 a −4 % por voo nos toques suaves (`tireDamagePer100Fpm`).
- METAR emprestado só procura nas estações já em cache (pode vir de longe). Limites das escalas: `docs/sistemas/missoes-quadro.md` › Limites conhecidos.
- Dados do cenário (sem fonte): SBST sem torre, `SDNY` = Ushuaia no MSFS, `SBJF` sem `mro`.

## Implementar (planos citados; sem spec)
- **AIRSIM-3:** missões só com `IsInSimulator`, contrato com aeroporto sumido devolvido sem multa, regerar perfis (`importador-aeroportos-simconnect.md` §§ 4.4, 4.5, 7).
- **Panes por disjuntor/circuito**, mapa elétrico, flap elétrico × mecânico (`iluminacao-panes-disjuntor.md` §§ 2.1, 3, 4, 6; decisões 4 e 5 da § 7).
- **Perda de desempenho na faixa amarela** (`perda-desempenho-amarelo.md` § 2; depende do teste § 3).
- **Peças:** perda econômica F4.2b e F4.3 (`pecas-desgaste-falhas.md`); ideias do usuário: MEL, calendário 24 meses, cascatas, TBO comercial, top overhaul (`pecas-sugestoes-usuario.md`).
- **Taxas/solo F2–F4:** GPU, degelo, pushback medidos no sim (`taxas-aeroporto-servicos-solo.md` § 5).
- **XP:** pesos da nota por tipo de missão e declividade (`xp-proficiencia.md` §§ 5.2, 6.5).
- **Missões:** tipos futuros e dependentes de SimVar (`catalogo-missoes.md` §§ 10–11); horários e histórias RP (`missoes-locais-rp.md` §§ 3.1, 4, 6).
- **AircraftMatcher**, payload/CG e variantes de cabine (`simconnect-wb-deteccao-aeronave.md`). **SimVars:** passos 1, 1b, 2, 4 e 6 de `validacao-simvars.md`.
- **BLUEPRINT-MODELO** (adiado; Opus) e career-stab do seguro (`hangar-efb.md` §§ 4, 6).

## Decisões abertas (usuário)
- `CargaMax` do `aircrafts.csv` já desconta os 170 lb do piloto? (se não, somar na barra de carga e no `ManifestRules`).
- Inspeções: com a anual escalada, 1 de 5 bots agressivos quebra no dia 691 (`career-stab`); aceitar ou suavizar?
- Multipernas: prazo de entrega do contrato aceito (`multipernas-manifesto.md` § 5.1; recomendação: não criar por ora).
- Tarefas próprias a autorizar: referências visuais (cidades, rodovias, rios; `navegacao-instrucao.md`), espaço aéreo fora do Brasil, relevo por célula.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC). Planos concluídos e mantidos por serem citados: `economia-estabilidade`, `fases-carreira`, `spike-falhas-sem-comando`.
