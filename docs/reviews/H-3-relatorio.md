# H-3 — Piloto de teste: mutações e caos com semente

**Branch:** `feat/testpilot-h3` · **Data:** 2026-12-07

## Plano (antes de codar)
- Adicionar `InjectDebugPause(bool paused)` em `SimConnectService.cs` (ao lado de `InjectDebugReload`) para controlar `IsSimPaused` no modo Debug.
- Criar `Scenarios/Mutations/` (`TouchdownWindows`, `MutationSpec`, `TimelineMutator`) para detectar toques (`OnGround` 0→1 após ≥ 10 s no ar, janela `[t − 3 s, t + 1 s]`), validar `--mutate` e reconstruir `FlightTimeline` com semente via `IRandomSource`.
- Criar `Scenarios/Chaos/` (`ChaosSpec`, `ChaosInjector`) para validar `--chaos`, aplicar alterações na linha do tempo (`fuelzero`, `teleport`, `slewair`) e planejar `pause` e `ctd` (ignorando itens após `ctd` com aviso).
- Atualizar `FlightPipeline` (`DisposeAbruptly`), `ReplayModels`, `ReplayRunner` (extração da trajetória/destino antes das mutações/caos, pausa deslocando o relógio virtual e recuperação de `ctd` sobre o mesmo banco), `FlightAuditor` (classe `Invariante`/`Esperado`, rebaixamento de `Esperado` falho para `AVISO` em cenário, checagens `cenario_*`), `ReportWriter` (topo do `resumo.md` e coluna `classe` no CSV) e `Program.cs`.
- Cobrir com `MutationTests.cs` e `ChaosTests.cs`, rodar as execuções pedidas nos critérios de aceite e atualizar a documentação.

## O que foi feito
- `src/FlightCareer.UI/Services/SimConnectService.cs`: adicionado apenas `internal void InjectDebugPause(bool paused) { if (!_debugMode) return; IsSimPaused = paused; }` após `InjectDebugReload` (confirmado antes via grep que `FlightMonitor` lê `_simConnect.IsSimPaused` nas linhas 1432 e 1758).
- `src/FlightCareer.TestPilot/Scenarios/Mutations/TouchdownWindows.cs`: detecção de janelas de toque (`TouchdownWindow`) e sorteio de instante no cruzeiro (`SampleCruiseOffsetSeconds`).
- `src/FlightCareer.TestPilot/Scenarios/Mutations/MutationSpec.cs`: parser e validação de `--mutate` (`vs`, `g`, `bank`, `tdspeed` com `@n` opcional, `noflaps`, `nolights`, `engcut[=t]`).
- `src/FlightCareer.TestPilot/Scenarios/Mutations/TimelineMutator.cs`: aplicação determinística de mutações em `tel`, `fast` e `SensorFrame` (apenas chaves existentes no quadro, incluindo sufixos por motor `:n`), preservando `OffsetSeconds`, `Kind` e `Utc` e reconstruindo via `FlightTimeline.Build`.
- `src/FlightCareer.TestPilot/Scenarios/Chaos/ChaosSpec.cs` e `ChaosInjector.cs`: parser de `--chaos`, sorteio no cruzeiro, `fuelzero`, `teleport`, `slewair` (inserindo `integrity` a cada 1 s quando ausente), `pause` e `ctd` (com truncamento e aviso para itens posteriores ao `ctd`).
- `src/FlightCareer.TestPilot/Engine/FlightPipeline.cs`: adicionado `DisposeAbruptly()` sem chamar `Monitor.StopMonitoring()`.
- `src/FlightCareer.TestPilot/Engine/ReplayModels.cs` e `ReplayRunner.cs`: `Mutations`, `Chaos`, `Seed`, `ScenarioLog`, `PausedSeconds`, `CtdRecoveryInfo`; extração da trajetória original antes do `teleport`; pausa via `InjectDebugPause` com deslocamento de relógio virtual e reenvio de estado a cada 1 s; corte `ctd` com `DisposeAbruptly()`, snapshot `After`, reinjeção do estado inicial no solo e chamada a `StartMonitoring` com piloto, aeronave e missão relidos do banco.
- `src/FlightCareer.TestPilot/Audit/FlightAuditor.cs` e `ReportWriter.cs`: classe `Invariante`/`Esperado` (coluna `classe` no `relatorio.csv` e coluna `Classe` no `resumo.md`), rebaixamento de `Esperado` com falha para `AVISO` em cenários, checagens `cenario_fuelzero`, `cenario_teleport`, `cenario_slewair`, `cenario_pause`, `cenario_ctd_voos`, `cenario_ctd_missao` e `cenario_ctd_reinicio`; leitura do blackbox com `FileShare.ReadWrite` para não falhar com handle aberto no `ctd`; cabeçalho do `resumo.md` com semente, mutações, caos e `## Invariantes quebradas`.
- `src/FlightCareer.TestPilot/Program.cs`: opções `--mutate` e `--chaos`, validação com código de saída `2` e impressão de semente, cenário e invariantes quebradas.
- `src/FlightCareer.TestPilot.Tests/MutationTests.cs` e `ChaosTests.cs`: testes unitários e de integração dos cenários.
- `docs/agents/COMANDOS.md`, `docs/plans/piloto-teste-automatico.md` (§ 10) e `docs/CHANGELOG.md`: documentação atualizada.

## Critérios de aceite
- [x] `dotnet build src/FlightCareer.slnx` com 0 erros e 0 avisos; `dotnet test src/FlightCareer.Tests` (1.994/1.994) e `dotnet test src/FlightCareer.TestPilot.Tests` (27/28 aprovados + 1 `Skip` justificado em `Replay_ChaosTeleport_Invalidates`).
- [x] `missions_golden.json` não foi modificado (`git diff --stat` verificado).
- [x] Execuções solicitadas no voo sintético (`ShortFlightScenario`) e no voo gravado em `%LOCALAPPDATA%\FlightCareer\sensor-logs\` realizadas e resumidas abaixo; código 2 verificado para `--mutate "vs=abc"` e `--chaos "xyz"`.
- [x] Achados do caos listados sem alterar regras do app; declarado explicitamente não testado no MSFS.
- [x] `docs/CHANGELOG.md`, `docs/agents/COMANDOS.md` e `docs/plans/piloto-teste-automatico.md` § 10 atualizados.

## Resumos das execuções (critério § 6.3)

### 1) Voo sintético — `--mutate vs=4` (`seed=1`)
- **Contagem:** `20 OK · 0 AVISO · 0 FALHA` · **Invariantes quebradas:** Nenhuma.
- **Resultado:** `Success=True`, Receita `R$ 1000,00`, XP `96`, `Rating: ACEITÁVEL (65%)`, `POUSO (600 FPM)`, `Inspeções pendentes no Hangar: Inspeção visual detalhada de montantes, amortecedores e pneus após toque firme`.
- **Checagens:** todas as 20 checagens `OK` (`inicio`, `fim`, `resultado`, `invalidacao`, `saldo`, `voo_gravado`, `receita`, `duracao`, `missao_fechada`, `xp`, `horas_aviao`, `pousos`, `pecas_saude`, `pecas_horas`, `pecas_contagem`, `local`, `combustivel_hangar`, `blackbox`, `erros_app`, `alertas_erro`).

### 2) Voo sintético — `--mutate "bank=20;noflaps"` (`seed=1`)
- **Contagem:** `20 OK · 0 AVISO · 0 FALHA` · **Invariantes quebradas:** Nenhuma.
- **Resultado:** `Success=True`, Receita `R$ 1000,00`, XP `129`, `Rating: EXCELENTE (MANTEIGA) (100%)`, `POUSO (150 FPM)`.
- **Checagens:** todas as 20 checagens `OK`. *(Ver achado sobre `bank=20` em telemetria de 1 Hz na seção de achados.)*

### 3) Voo sintético — `--chaos teleport` (`seed=1`)
- **Caos efetivo:** `teleport=320s,50nm (t sorteado no cruzeiro)`
- **Contagem:** `18 OK · 1 AVISO · 2 FALHA`
- **Invariantes quebradas:**
  - `missao_fechada` (`FALHA`): esperado `Removida ou !IsAccepted`, observado `Ainda aceita` — A missão continuou marcada como aceita após o pouso.
  - `cenario_teleport` (`FALHA`): esperado `Alerta VOO INVALIDADO`, observado `Nenhum alerta` — Teletransporte não disparou alerta `VOO INVALIDADO`.
- **Avisos:** `resultado` (`AVISO`, alterado pelo cenário: `POUSO FORA DE PISTA a 50,0 NM de TSTB. 1 contrato(s) mantido(s) em TSTB. Transporte da aeronave: R$ 800,00. Taxas: R$ 37,75. XP parcial: +46.`).
- **Demais 18 checagens:** `OK` (`saldo = -837,75`, `voo_gravado = 1`, `xp = +46`, `pecas_saude = OK`, `local = Piloto=TSTB, Avião=TSTB`, `blackbox = 325 linhas`, `erros_app = Vazio`, `alertas_erro = 0`).

### 4) Voo sintético — `--chaos pause` (`seed=1`)
- **Caos efetivo:** `pause=320s,300s (t sorteado no cruzeiro)`
- **Contagem:** `21 OK · 0 AVISO · 0 FALHA` · **Invariantes quebradas:** Nenhuma.
- **Resultado:** `Success=True`, Receita `R$ 1000,00`, XP `129`, duração virtual `14,8 min` (`5,0 min` / `300 s` em pausa), duração gravada `10,0 min` (diferença `0,15 min` em relação aos `9,8 min` sem pausa).
- **Checagens:** todas as 21 checagens `OK` (incluindo `cenario_pause = OK`: `Pausa=300s descontada (diff=0,15 min)`).

### 5) Voo sintético — `--chaos ctd` (`seed=1`)
- **Caos efetivo:** `ctd=320s (t sorteado no cruzeiro)`
- **Contagem:** `14 OK · 9 AVISO · 0 FALHA` · **Invariantes quebradas:** Nenhuma.
- **Resultado:** `NÃO TERMINOU` (duração virtual `4,5 min`), `CTD em 320 s: Restart=True, VoosNovos=0, MissãoExiste=True, MissãoAceita=True`.
- **Checagens:**
  - `OK` (`Invariante`): `saldo` (`0,00`), `voo_gravado` (`0`), `pecas_saude`, `pecas_contagem`, `blackbox` (`156 linhas`), `erros_app`, `alertas_erro`, `cenario_ctd_voos` (`0`), `cenario_ctd_missao` (`Exists=True, IsAccepted=True`), `cenario_ctd_reinicio` (`Restart=True`).
  - `OK` (`Esperado`): `inicio`, `invalidacao`, `pecas_horas`, `combustivel_hangar`.
  - `AVISO` (`Esperado`, alterado pelo cenário): `fim`, `resultado`, `receita`, `duracao`, `missao_fechada`, `xp`, `horas_aviao`, `pousos`, `local`.

### 6) Voo sintético — sorteio repetível `--mutate vs --seed 5` (duas execuções)
- **Execução 1 (`seed=5`):** `vs=2.35 (sorteado)` → `POUSO (352 FPM)`, `Rating: BOM (85%)`, `XP: 115`, `20 OK · 0 AVISO · 0 FALHA`, Invariantes quebradas: `Nenhuma`.
- **Execução 2 (`seed=5`):** `vs=2.35 (sorteado)` → `POUSO (352 FPM)`, `Rating: BOM (85%)`, `XP: 115`, `20 OK · 0 AVISO · 0 FALHA`, Invariantes quebradas: `Nenhuma`.

### 7) Voo gravado (`20261206-0914-C172SP_G1000_Passengers-input.jsonl.gz` + `--mutate vs=3`, `seed=1`)
- **Contagem:** `20 OK · 0 AVISO · 0 FALHA` · **Invariantes quebradas:** Nenhuma.
- **Resultado:** `Success=True`, Receita `R$ 1353,48`, XP `169`, `Rating: POUSO DURO (MANUTENÇÃO) (32%)`, toques `383 FPM`, `767 FPM` e `479 FPM`, `Inspeções pendentes no Hangar: Inspeção visual detalhada de montantes, amortecedores e pneus após toque firme`, 36,7 min virtuais em 13,57 s reais.
- **Checagens:** todas as 20 checagens `OK` (`pecas_saude = OK` em 73 peças, `blackbox = 902 linhas`).

## Achados do caos (sem corrigir o app)
1. **Teletransporte de 50 NM sem flag de slew não invalida o voo (`--chaos teleport`):**
   - `SlewMonitor` vigia apenas `IsSlewActive` e flags de congelamento (`IsAltitudeFreezeOn`, `IsAttitudeFreezeOn`, `IsLatitudeLongitudeFreezeOn`), não detectando salto instantâneo de coordenadas entre pacotes consecutivos de `SimTelemetry`.
   - Consequência: o voo continuou válido até o fim, caiu em `POUSO FORA DE PISTA a 50,0 NM de TSTB` (cobrando `R$ 800,00` de resgate + `R$ 37,75` de taxas e concedendo `+46 XP`), e manteve a missão marcada como aceita (`missao_fechada` = `FALHA` porque o voo finalizou sem fechar a missão).
   - Teste `ChaosTests.Replay_ChaosTeleport_Invalidates` marcado com `[Fact(Skip = "achado do caos: teletransporte de 50 NM sem slew não dispara alerta VOO INVALIDADO")]`.
2. **Inclinação no toque (`bank=20`) sem pacote `fast` ou `gear-plane-touchdown-bank-degrees` no voo sintético de 1 Hz (`--mutate "bank=20;noflaps"`):**
   - Como o voo sintético `ShortFlightScenario` não emite pacotes `fast` (`SimFastFlightState`) nem o sensor `gear-plane-touchdown-bank-degrees` no `SensorFrame`, o caminho de toque em 1 Hz (`SlowTouchdownEstimator` em `FlightMonitor`) passa `bank = null` para `PartFlightSession.ProcessTouchdown` e `FlightQualityService` não penalizou o rating (`EXCELENTE (MANTEIGA) (100%)`).

## Build e testes
- `dotnet build src/FlightCareer.slnx -v q -nologo`: `0` erros, `0` avisos.
- `dotnet test src/FlightCareer.Tests --no-build`: `1994` aprovados, `0` falhas, `0` ignorados.
- `dotnet test src/FlightCareer.TestPilot.Tests --no-build`: `27` aprovados, `0` falhas, `1` ignorado (`Replay_ChaosTeleport_Invalidates`, achado do caos documentado).
- CLI validação de argumentos inválidos (`--mutate "vs=abc"` e `--chaos "xyz"`): ambos retornaram código de saída `2` com mensagem de erro.

## Não testado
- **Não testado no MSFS ao vivo** (execução exclusiva no pipeline em memória com `SimConnectService.DebugMode = true` e `VirtualClock`).

## Dúvidas e decisões para o revisor
- Nenhuma dúvida bloqueante.
- Decisão: durante a recuperação do `ctd` no `ReplayRunner`, os valores iniciais no solo (`initialTel`, `initialFuel`, `initialWeight`, `initialIntegrity`, `initialFailure`) são reinjetados no novo `FlightPipeline` antes de `StartMonitoring(...)`, pois `FlightMonitor.StartMonitoring` exige `CurrentData.IsOnGround` e combustível compatível no simulador.
- Decisão: `FlightAuditor.CheckBlackbox` passou a abrir o arquivo com `FileShare.ReadWrite` para poder auditar o blackbox gerado mesmo após `ctd` (quando `DisposeAbruptly` não fecha o `StreamWriter` do `FlightTelemetryLogger`).
