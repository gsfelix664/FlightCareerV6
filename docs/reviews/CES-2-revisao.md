# Revisão CES-2 — Cancelar contrato com escalas devolve à origem com pernas zeradas

**Veredito: APROVADO** (Claude, 2026-12-02, 1ª rodada). Branch `feat/ces-2-cancelar-contrato`, commit `9b1c6fa`.

## Conferido
- Escopo: só os arquivos da spec; `FlightMonitor`, gerador e schema intactos; `missions_golden.json` igual.
- `MissionProgress`: `OriginalOriginIcao` e `OriginalDistanceNm` no fim do record; `Merge` mantém o primeiro registro (vazio conta como nulo); JSON antigo segue lido (teste).
- `MultiLegContract` puro: `IsMultiLeg`, `ResolveOriginalOrigin` (snapshot → destino em triângulo/ida e volta → origem atual), `RouteDistanceNm`, `RemainingStops`, `ParseContract`, `ApplyCancellation` (não mexe em recompensa nem XP; validade renovada só se menor), `RefuelBreaksContract`.
- `FlightService`: snapshot gravado só na primeira perna (`previous == null`), com origem e distância lidas antes da sobrescrita; distância restante pelas escalas que faltam; `returnToMarket` multi-perna e perda total usam a origem original e não caem na sobrescrita de `OriginICAO`. Contratos de uma perna sem mudança.
- `MainViewModel.RemoveMission`: aviso com pernas perdidas, XP mantido e origem; o contrato só volta à lista do quadro se a origem for o aeródromo atual; `ExperienceGain` não é recalculado; o `catch { }` virou log. Caminho de uma perna agora zera `PilotId` e `ProgressData`. `StageMissionStateAsync` grava `ProgressData` e `ExpirationTime`.
- `HangarViewModel.Refuel`: confirmação quando um contrato aceito proíbe reabastecer e já tem escala cumprida (contexto curto, `AsNoTracking`).
- Testes com valores esperados (snapshot, distância pela rota ≠ reta, XP creditado sem receita, volta ao mercado na origem original). Build 0 erros; 1.683 testes aprovados (rodados pelo revisor).

## Limites conhecidos (sem correção)
- Se a primeira perna for invalidada, `OriginICAO` é sobrescrito sem snapshot; para `multi_stop` a origem cai na origem atual (triângulo e ida e volta usam o destino e acertam).
- `StageMissionStateAsync` no aceite copia `ExpirationTime` da instância do quadro (pode desfazer um envelhecimento feito depois de abrir o quadro); irrelevante para contrato aceito.
- A remoção aleatória do quadro (5 % por visita, `MissionGenerator.cs:113-131`) também vale para o contrato cancelado.

## Não testado
Interface e MSFS: Triângulo VFR SBSJ → SBJD → SBST → SBSJ; voar a perna 1; em SBJD remover a missão do manifesto → aviso; o contrato some do quadro de SBJD; ferry até SBSJ → aparece no quadro de SBSJ com as pernas zeradas e a distância original.
