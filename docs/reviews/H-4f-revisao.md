# Revisão H-4f — Cadeia de duas pernas com caminhão de combustível

**Revisor:** Claude · **Data:** 2026-12-09 · **Branch:** `feat/h4f-cadeia-pernas` (`13b9616` + correção `e842011`)

## Veredito: APROVADO (com 2 correções feitas pelo revisor)

## Conferido
- `FlightMonitor.cs` (arquivo quente): só a linha do preço do caminhão mudou, `GetCurrentPrice(fuelType, airportTier, _clock.Now)`. Antes o preço vinha do relógio do PC (`DateTime.Today`), o que quebrava o relógio virtual.
- Build com 0 erros; `FlightCareer.Tests` 2.037/2.037; `FlightCareer.TestPilot.Tests` 169/169 (9 novos em `ChainTests`).
- Medições do Gemini na semente `0542`:
  - `--legs 2`: `58 OK | 0 FALHA`; caminhão `10,06 gal × R$ 9,91 × 0,80 = R$ 79,76`.
  - `--refuel none`: a perna 2 é bloqueada com `COMBUSTÍVEL DIVERGENTE`.
  - `--legs 2 --start 1240`: sem despesa de combustível.

## Correções feitas na revisão (`e842011`)
1. **`--refuel none` saía com FALHA (código 1) no resultado esperado.** A perna 2 bloqueada era auditada e falhava em `p2.inicio` e `p2.fim`. Agora `AuditChain` não audita a perna 2 quando o bloqueio é o esperado; o `cadeia_combustivel` já confere esse bloqueio. O teste `Chain_RefuelNone_BlocksSecondLeg` passou a exigir 0 FALHA e nenhuma checagem `p2.*`.
2. **O `fuzz` sorteava cadeias com contrato impossível.** O Gemini rodou o `fuzz` com 3 sementes e 20 casos, e nenhum saiu como cadeia, então isso não apareceu. O revisor repetiu o `fuzz` só com a semente `0542@auto` (`--seed 7`, 20 casos). Saíram 2 cadeias, e as 2 deram FALHA em `cadeia_contrato`.
   - Causa: sem missão ponto a ponto no quadro, o redirecionamento pegava um `navegacao_vfr` (gerador `vfr_triangle`). As escalas vêm do catálogo e não do destino, então o contrato voltava ao quadro sem pagar.
   - Correção: na cadeia, só missão ponto a ponto, sem multipernas nem instrução. As regenerações do quadro param no primeiro quadro que tenha uma. Sem nenhuma, a preparação para com erro claro (sugere `--mission`).
   - Depois da correção, o mesmo `fuzz` deu as 2 cadeias com `58 OK | 0 AVISO | 0 FALHA` (`ferry_posicionamento` e `translado_manutencao` SDAM→SSPZ→SIZG). As outras 2 falhas desse lote são casos de 1 perna já conhecidos (CTD e caos).

## Dívidas (sem bloquear)
- `ReplayRunner.RunChainAsync` (~650 linhas) repete boa parte de `RunAsync`. Mudança futura no fluxo de uma perna precisa ir aos dois métodos, ou eles precisam ser unificados.
- O título da missão redirecionada mantém o destino antigo (ex.: "Translado para Manutenção / Revisão (SBJD)" com destino SIZG). É só na cópia.
- Restaurar peça impeditiva com saúde abaixo de 50 % para 100 % na cópia (só na cadeia) foi decisão do Gemini, registrada em "Ajustes". Sem isso, a peça a 0 % quebra de novo na perna 1 e a perna 2 não começa.

## Não testado no MSFS
O caminhão real (menu do MSFS → `REQUEST_FUEL_KEY`) continua por conferir no simulador. A gravação não traz esse evento: o replay o injeta.
