# Passagem de sessão

> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-29 (39ª sessão), Claude (PC de casa). Base `feat/component-health-system`.

## Estado
- **Voo no MSFS SBMT→SDAI (C152) analisado:** concluído, 146 fpm. Confirmados: pausa (várias), aceleração até 16x, slew, "no solo", flap > 85 kt, toque igual ao REC, ponto de reporte, pouso final no cartão de objetivos. Pane de freio: **usuário considera a calibração OK**.
- SENSORES-REC e 37ª sessão (EXCEDENCIAS, HANGAR-REDESENHO, HUD-TABLET, HUD-POUSO) integrados; teste no app/MSFS só parcial.
- **BRIEF-LINHA (`f87ea59`, `fix/brief-linha`) e E2C-3 (`c12aa74`, `feat/e2c-3`) não estão no GitHub:** ficaram no PC do escritório sem push.

## Próximo passo
1. **Correções do voo (nenhuma feita):**
   - a) "Pouso final em X" no HUD/tablet: só o `ObjectiveCardBuilder` cria a linha; HUD usa `ContractObjectiveLines` e mostra só 3 (`DebugOverlayViewModel.UpdateContractItems`).
   - b) Óleo: `OIL LEAKED PERCENT` leu 98,8–100 com motor são (≈ quantidade); em pane de vazamento `SimFailureActuator.ProcessOilLeak` assumiria ~99% vazado. Conferir SDK antes.
   - c) `HIGH_ENERGY_BRAKING_INSPECTION` sem título/descrição (aparece o código).
   - d) Hangar: "Inspeção: Inspeção…" repetido; "Aeronavegabilidade: Em ordem" com avião GROUNDED.
   - e) Pedido do usuário: pane de inspeção não troca peça, então os botões dizem "Inspecionar · $" / "Fazer todas as inspeções · $" (`RepairAllDefectsText`, `DefectRowViewModel`); manter "Reparar" para falha real ou com troca de peça; texto misto se houver os dois.
2. **PC do escritório:** `git push origin fix/brief-linha feat/e2c-3`; depois revisar e fazer merge.
3. **Conferir (usuário):** HUD tablet, Hangar novo, destino no HUD, oficina em tempo de jogo, coordenadas no briefing, táxi lento.
4. **Fila:** `AIRSIM-2` (MSFS), E2C-4 (SimVars), W&B/detecção de aeronave (`docs/plans/simconnect-wb-deteccao-aeronave.md`, sem simulador).

## Pendências
- **Sensores:** óleo do C152 ficou em 18–28 °C o voo todo (baixo demais; `engine_high_power_cold_oil` não disparou); tensão do barramento principal leu sempre 0 (alternador pico 62,8 A, sem sobrecarga); limiar 0,75 de deflexão acima de Va sem teste.
- `SimPauseDetector`: conferir se marcha lenta parada no solo (> 100 RPM) vira pausa.
- Precisam do MSFS: desempenho no amarelo.
- Teste de XP do pouso forçado só confere `XP > 0`. Mercado: textos fixos de pneus e aviônicos podem contradizer o estado.
- RBAC 61.81 conferido só pela orientação da ANAC (150 NM, dois pousos completos), não pelo texto vigente.

## Decisões abertas do usuário
- Altitude da área genérica (`achados-voo-sdco.md`); manter Ctrl+Alt+O.

## Notas
- O Gemini não deve se autoaprovar: revisão e merge são do Claude (`docs/agents/ORQUESTRACAO.md`).
- Repositório público: não commitar dados do simulador sem perguntar. `REGRAS_tiers.txt` (se existir) é do usuário.
- `C:/projetos/ref/` tem `atools` e `littlenavmap` (GPL, só consulta). Base LNM: `references/lnm/` (fora do git).
- PC do escritório: 4 GB, uma tarefa do Gemini por vez, sem MSFS.
- App aberto trava o build: use `-p:OutDir=<scratchpad>`; testes sem `OutDir`. Saída do dotnet pode vir em inglês (`Passed!`, `Error(s)`).
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/` (hora local); REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
