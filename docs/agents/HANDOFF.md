# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-05 (71ª sessão), Claude, PC de casa. Base `feat/component-health-system` (sincronizada com o GitHub).
**Estado:** na base o plano multipernas inteiro (MP-1 a MP-7; detalhes no CHANGELOG), INSTR-DIST, VISUAL-REF, TGL-QUIQUE, DIALOGOS, INSPECAO-PRECOS, MERCADO-CATEGORIA, DESTINO-FINAL, MAPA-ROTULO, METAR-CARD e AVIAO-CENTRO. Build 0 erros, **1.951 testes**. Nada disso conferido na tela nem no MSFS.
**Próxima tarefa:** usuário confere (lista abaixo, a começar por `docs/plans/roteiro-msfs-multipernas.md` § 1 a 8) e reporta; sem retorno, escolher um item de "Corrigir" (menor risco) ou de "Implementar".

## Conferir no app/MSFS (usuário)
- **Multipernas, INSTR-DIST, VISUAL-REF, escalas (CES):** roteiro `roteiro-msfs-multipernas.md` § 1 a 8 (inclui triângulo SBSJ → SBJD → SBST → SBSJ, overlay "ESCALA CONCLUÍDA", remover contrato do manifesto). Travou: mande `logs/app-errors.log`.
- **Diálogos** (Enter = Sim, Esc = Não): login, criar piloto, mercado, traslado, remover contrato, voo bloqueado. **TGL:** quique na decolagem → 0; pouso que quica e rola → 1.
- **Inspeções:** pouso duro → "Inspecionar · $250" (C152); 2 pendentes → dica da anual; anual libera o NO-GO.
- **Mercado/mapa/briefing:** filtros JATO e TURBOÉLICE (TBM 930 turboélice); "Destino final" preenchido; METAR sem repetição; ícone do avião centrado na linha magenta; ICAO da origem em verde; linha magenta troca no ponto de reporte e em cada escala.
- **Linha tracejada do briefing** (B5 de `correcoes-voo-forcado-sdco.md`): com o avião carregando, não pode ficar presa na posição inválida (deve ter saído com a TELEMETRIA-RECARGA; não confirmado).
- **Aeroportos (AIRSIM-2):** `logs/airport-sync.log` termina em "Fim (Completed)". **Fontes:** nenhuma tela com texto cortado.
- **Quadro/carga:** SBMT (panorâmico 1 pax, traslado ≤ 150 NM na fase 1, UTI variada); carga perigosa bloqueia com pax; Twin Otter/C152 com carga do EFB → "Payload e PAX" e combustível = EFB.
- **Hangar:** Trem/Motor, troca nas peças boas, "Reparar tudo", Inspecionar/Trocar, bimotor, A320, 747; batida em árvore/solo gera dano frontal.
- **Faixa amarela (40–20 %):** teste do `perda-desempenho-amarelo.md` § 3 ainda não feito.

## Corrigir (bugs e limitações conhecidos)
- MP-3: carga com destino igual ao destino **final** de um multi-escala não é agrupada com ele. Limites das escalas: `docs/reviews/CES-2-revisao.md`.
- MP-1: rota do overlay antes do voo (`DebugOverlayViewModel`) usa todos os aceitos; com todos fora, o briefing mostra "Nenhum contrato aceito" junto do aviso.
- Barra de carga sem os 170 lb do piloto; METAR em cache sem aviso; combustível fixo 6,0 lbs/gal; `SimPauseDetector` no solo.
- `achados-voo-sdco.md` › A investigar: `FuelUsageAccumulator` reinicia após pausa; pausa do MSFS não detectada (efeito em horas/desgaste).
- SBST sem torre no banco; `SDNY` com nome errado no cenário; `SBJF` sem `mro`.

## Implementar (sem spec; planos citados)
- **AIRSIM-3:** missões só com `IsInSimulator`; contrato com aeroporto sumido devolvido sem multa (`importador-aeroportos-simconnect.md` § 7).
- **Panes por disjuntor/circuito** e atuação no sim (`iluminacao-panes-disjuntor.md` §§ 3, 4; decisões 4 e 5 da § 7).
- **Taxas/solo F2–F4:** GPU, degelo e pushback medidos no sim (`taxas-aeroporto-servicos-solo.md`).
- **XP:** pesos por tipo de missão (`xp-proficiencia.md` § 5.2). **Missões:** tipos que dependem de SimVar/dados (`catalogo-missoes.md` §§ 10–12).
- **AircraftMatcher** em camadas (`simconnect-wb-deteccao-aeronave.md`); **HUD modo tablet** (`hud-modo-tablet.md`, sem decisões).
- **BLUEPRINT-MODELO** (adiado; Opus): desenho próprio por modelo (`tools/blueprints/`, `referencias/blueprints/INDICE.md`).

## Decisões abertas (usuário)
- Inspeções: com a anual escalada, 1 de 5 bots agressivos quebra no dia 691 (`career-stab`); aceitar ou suavizar mais?
- Multipernas: prazo de entrega do contrato aceito (recomendação: não criar por ora).
- Tarefas próprias a autorizar: referências visuais (cidades, rodovias, rios), espaço aéreo fora do Brasil (openAIP, NC), mapa de relevo por célula.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`. SDK 2024 em `C:\MSFS 2024 SDK`. PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
