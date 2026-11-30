# Revisão QUADRO-MAPA-5D — Rolagem, divisores e enquadramento inicial do quadro

**Veredito: APROVADO com um ajuste feito pelo revisor** (Claude, 2026-11-29) · commit `f15a8ca` no `feat/quadro-mapa-5d` (saiu de `e02ed42`).
Aprovação de código; a aprovação final é do usuário na tela. Este branch contém a 2, a 5A, a 5B, a 5C e a 5D: é o único a integrar na base.

## Checklist (`docs/agents/ORQUESTRACAO.md`)
1. **Escopo:** `MissionRadarLayout.cs` e testes, `FlightMapControl.xaml.cs`, `MissionsView.xaml` e docs.
2. **Critérios de aceite, conferidos:**
   - `FrameAroundOrigin`: retângulo centrado na origem, margem 1,15, mínimo 0,25°, latitude limitada a ±85, Δlon normalizado (antimeridiano).
   - `FlightMapControl`: só a § 4.2 — pendente ligado ao ficar visível (só com `MissionsSource`, então outras telas não mudam), aplicado no fim do rebuild, cancelado por clique, arrasto ou roda; sem destinos centra com zoom 9 e mantém o pendente; com destinos enquadra, recentra na origem e limita o zoom a 11.
   - View: estilo implícito de `ScrollBar` (fino, sem setas) e os dois `GridSplitter` com alça "⋮" e cursor ↔; colunas 460 (mín. 300) | 12 | * (mín. 260) | 12 | 440 (mín. 360); margens antigas removidas; mapa na coluna 2 e painel na 4.
3. **Regras do `AGENTS.md`:** cálculo puro no Domain; sem `catch {}` novo.
4. **Testes:** 5 novos com os valores da spec.
5. **Build e testes (revisor, `review-pack.sh`):** build sem erros; 1.535 aprovados, 0 falhas. Depois do ajuste abaixo, build de novo: 0 erros.
6. **Docs:** CHANGELOG e `missoes-quadro.md` atualizados; relatório declara "visual não conferido" e "não testado no MSFS".
7. **Auditoria `agy-audit.sh`:** 43 ações, nenhuma para conferir.

## Ajuste feito pelo revisor
- Ao voltar para o quadro, o enquadramento rodava no mesmo instante em que o mapa ficava visível, ainda sem tamanho medido; o `SetZoomToFitRect` podia errar o zoom. Agora roda depois do layout (`Dispatcher.BeginInvoke` com prioridade `Loaded`).
