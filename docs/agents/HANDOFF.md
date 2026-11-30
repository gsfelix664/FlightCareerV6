# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.

**Última atualização:** 2026-11-30 (52ª sessão: cheque, passageiros, translado de manutenção e VFR de ida integrados e enviados), Claude (PC de casa). Base `feat/component-health-system`.
**Próxima sessão (Gemini):** implementar a **ESCALAS-PROG** (`docs/agents/specs/spec-ESCALAS-PROG.md`, branch `fix/escalas-progresso`). Depois, **HANGAR-EFB-1 e -2** (`docs/agents/specs/spec-HANGAR-EFB.md`; decisões em `docs/plans/hangar-efb.md`). O Claude revisa; os arquivos quentes linha a linha.

## Como trabalhar (o Gemini também pode seguir sozinho; decisão do usuário, 2026-11-29)
- Uma tarefa por branch (`feat/...`), saindo da base; build e testes filtrados (`AGENTS.md` › 3); relatório em `docs/reviews/<ID>-relatorio.md` com a checklist de `ORQUESTRACAO.md` preenchida item a item.
- **Aprovação = o usuário conferir na tela.** Merge na base só com o OK explícito do usuário (`FC_ALLOW_PROTECTED=1 git merge --no-ff`); push só quando ele pedir.
- `git add` só dos arquivos da tarefa (nunca `-A`). Confira o branch com `git status` antes de cada commit.
- Teste com cópia do banco: copie `flightcareer.db` **e** `-wal`/`-shm` (sem o `-wal` faltam pilotos).

## Estado
- **Integrados na base em 2026-11-30 (OK do usuário):** quadro em 3 colunas (QUADRO-MAPA-2, 5A a 5D) e briefing EFB (BRIEF-EFB-1 e -2: contratos em cartão, roteiro, mapa com perna selecionada, METAR, W&B da perna, combustível só leitura com autonomia/alcance/custo e "Ir ao Hangar", checagem em 4 itens sem SimConnect, rodapé). Fontes do briefing +1 pt e sem o texto de bloqueio no rodapé (pedido do usuário). Barra de rolagem fina vale para o app todo (decisão do usuário).
- **SimConnect fechado na saída do app** (`SimConnectService.Shutdown`, `App.OnExit`): integrado; não testado com o MSFS aberto.
- **Integrados e enviados em 2026-11-30 (OK do usuário):** CHEQUE-BRIEF (roteiro e texto do cheque), PAX-PILOTO (`PaxMax` sem o piloto, sincronizado nos bancos), TRANSLADO-OFICINA (só as 3 oficinas mais próximas) e VFR-IDA-30 (30 NM, 6 destinos).
- Base: build 0 erros, **1.557 testes**. Branches `fix/cheque-briefing`, `fix/pax-sem-piloto`, `fix/translado-oficina` e `fix/vfr-ida-30nm` já integradas (só locais, podem ser apagadas); `main` muito atrás da base (não mexida).
- **BRIEF-LINHA (`fix/brief-linha`) e E2C-3 (`feat/e2c-3`)** só no PC do escritório, sem push. Stash antigo `REORG-CATEGORIAS` (tarefa cancelada) ainda existe.

## Tarefas restantes (em ordem)
1. **ESCALAS-PROG (Gemini):** voo multi-escala em partes. Hoje a parada com motor cortado encerra o voo e o seguinte recomeça escalas e ponto de reporte do zero: a missão reprovaria no pouso final (log do triângulo SBSJ-SBST-SDWL-SBSJ de 2026-11-29).
2. **HANGAR-EFB-1 e -2 (Gemini):** a 1 sai da base; a 2 usa `Themes/Quadro.xaml` (já na base).
3. **Conferir na tela (usuário):** briefing novo com o MSFS (checagem real, METAR ao vivo), roteiro do cheque, "0 / 1 + piloto", destinos novos no quadro (contratos já gerados não mudam), barra lateral de XP.
4. **QUADRO-LIMPEZA:** apagar `MissionPinFan`, parte sem uso de `MissionPinLayout` e testes, `MissionsDataGrid_PreviewKeyDown` morto em `MainWindow.xaml.cs`.
5. **Teste da AIRSIM-2 (usuário, MSFS no menu):** copiar o banco antes; acompanhar `logs/airport-sync.log`.
6. **PC do escritório:** `git push origin fix/brief-linha feat/e2c-3`; integrar depois de conferidos.
7. **Fila:** AIRSIM-3, E2C-4, W&B/detecção, textos de RP. Precisam de spec; sem spec, pergunte ao usuário.

## Pendências
- Dados de aeroportos: `SDNY` aparece como "Aeroclube de Ushuaia" perto de SJJR; SBJF não tem perfil `mro`; há países sem oficina (sem translado de manutenção).
- Abertos: barra de carga do quadro não soma os 170 lb do piloto (definir se `CargaMax` o inclui); panorâmico com 2-3 pax não cabe mais no C152.
- METAR: sem estação própria, usa a mais próxima **já em cache** (SBSJ mostrou o de SBGL) e o briefing não avisa (`MetarService.ResolveNearestReportingStationsAsync`).
- Sincronização de aeroportos: `DbUpdateConcurrencyException` uma vez (2026-11-29 23:41) no app de teste com cópia do banco; não vista no principal. Se voltar, investigar a fila em `SimAirportSyncStore` (~linhas 330-400).
- Peso do combustível fixo em 6,0 lbs/gal no briefing (Jet-A ≈ 6,7). `DistanceNM` da missão com escalas vira reta até o destino depois de uma parada.
- Inspeções de `wear_rules.json` sem `description`; inspeção diferida pode ficar aberta sem pagar. Sensores do C152 (óleo, barramento), `SimPauseDetector` no solo.

## Notas
- App aberto trava o build: `-p:OutDir=<pasta temporária>`; testes sem `OutDir`. SDK 2024 em `C:\MSFS 2024 SDK` (casa). PC do escritório: 4 GB, sem MSFS.
- Logs: blackbox em `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/` (hora local); REC em `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
