# Revisão H-4e — escalas não previstas, pouso fora de campo e abastecimento no caminho

**Branch:** `feat/h-4e-rotas` (`0d4518b`) · **Revisor:** Claude · **Data:** 2026-12-08
**Veredito:** APROVADO (merge `a383ab8` na base, sobre a correção de tempo de jogo `02e5b7b`).

## Conferido
- Merge com a base atual: só o `CHANGELOG` conflitou (mantidas as duas entradas); `src/` igual ao merge testado no worktree de verificação.
- Build da solução 0 erros; `FlightCareer.Tests` 2.003/2.003; `FlightCareer.TestPilot.Tests` 150 aprovados, 2 ignorados (`Replay_ChaosRefinish_DoesNotPayTwice` = B-13, `Replay_GroundFuel_IsCharged` = B-18).
- `RouteMutations`: `divert` filtra aeródromos `*_airport`, limita o deslocamento à metade do raio de pouso e valida o pouso com `AirportLandingResolver.Resolve` antes de aceitar; rampa *smoothstep* ≤ 150 m/s cabe na tolerância de 1.000 m por pacote do `PositionJumpDetector`.
- `TimelineMutator`: mutações de rota depois das comuns e antes do caos; `skid` medido nos `tel` (§ 4.7) e flaps no pacote `failure` (§ 4.9).
- Fuzz: avião explícito só do mesmo `AircraftType.Model` da semente; 25 % dos casos com combinação de rota; coluna `rota`.
- Auditoria: `combustivel_pago` (invariante permanente) e `cenario_divert`/`cenario_offfield`/`cenario_stopgo`, coerentes com `missao_fechada` (contrato mantido fora do destino).
- `agy-audit.sh`: só leitura dos REC e pastas temporárias.

## Validação extra do revisor (voo real)
Nas gravações antigas do C152 a última perna no ar é curta demais (< 260 s) e `divert`/`offfield` ficavam sem efeito. Na perna 1 recortada do voo de 08/12 05h42 (11 min no ar, cópia temporária):
- `divert` → SDMP (35,4 NM) e `divert=15` → SDAE (11,6 NM): pouso no aeródromo novo, contrato mantido, sem receita, sem falso salto de posição;
- `offfield` → pouso a 3,0 NM de SSPZ, transporte R$ 263,93, contrato mantido.

## Achados
- **B-18 (P2, app):** abastecer no solo com o voo ainda monitorado não é cobrado (`GroundMismatch` ignorado; `FuelAmount = finalFuel`). Confirmado no código.
- **Limite (vai para a H-4g):** as mutações de rota se ancoram no último pouso da gravação inteira; numa gravação de várias pernas (08/12 05h42) ficam sem efeito ou, no caso de `groundfuel` (fim), aparecem na coluna `rota` sem mudar a perna reproduzida. Recortar a linha do tempo no fim da perna.
- Dúvidas do relatório (constantes de rampa e janela de 15 s): mantidas como na spec; a semente nova de pernas longas resolve sem afrouxar as constantes.
