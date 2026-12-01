# Revisão QUADRO-MAPA-5B — Dados de despacho no quadro

**Veredito: APROVADO com um ajuste feito pelo revisor** (Claude, 2026-11-29) · commit `a437dc8` no `feat/quadro-mapa-5b` (saiu de `d6edbdd`).
Aprovação de código; a aprovação final é do usuário na tela (checklist do relatório), junto com a 5A e a 5C.

## Checklist (`docs/agents/ORQUESTRACAO.md`)
1. **Escopo:** `MissionDispatchEstimator.cs` e testes, `MissionDisplayItem.cs`, `MainViewModel.cs`, `MissionsView.xaml` e docs. Regras de aceite, `FlightMapControl`, `FlightService`, catálogos intactos.
2. **Critérios de aceite, conferidos:**
   - `MainViewModel.cs` (arquivo quente): só a § 4.3 — 5 propriedades, specs da aeronave ativa (partes ausentes saem do texto) e METAR bruto/QNH/vento da origem nos dois ramos.
   - `MissionDisplayItem.cs`: só acréscimos; dados de aeródromo sempre, estimativa no fim do bloco da aeronave, como a spec. `FuelPriceService` qualificado com `Application.Services`; o de `Infrastructure` só repassa para ele, então é o mesmo preço do abastecimento (`RefuelViewModel`, `FlightMonitor`).
   - Estimador: fórmulas, arredondamentos e os 4 avisos com o texto exato em pt-BR; tempo mínimo 0,1 h; padrões 110 kt / 8 gph.
   - View: nada antigo removido (as 3 linhas tiradas são do cabeçalho do painel, reorganizado); cabeçalho da lista com a aeronave ativa; 5ª linha do cartão com o 1º aviso; código do contrato, cartões ORIGEM/DESTINO, METAR bruto (oculto quando vazio), peso e balanceamento, demonstrativo e avisos no painel.
3. **Regras do `AGENTS.md`:** cálculo puro no Domain; sem `catch {}` novo; sem banco, SimConnect ou aleatoriedade nova.
4. **Testes:** 11 novos com valores esperados, textos exatos dos avisos e bordas (alcance/pista desconhecidos, máximo 0, distância curta).
5. **Build e testes (revisor, `review-pack.sh`):** build sem erros; 1.514 aprovados, 0 falhas. Depois do ajuste abaixo, build de novo: 0 erros.
6. **Docs:** CHANGELOG e `missoes-quadro.md` atualizados; relatório com inventário e "não testado na tela/MSFS".
7. **Auditoria `agy-audit.sh`:** 61 ações, nenhuma para conferir.

## Ajuste feito pelo revisor
- Cabeçalho do painel direito: para caber o código do contrato, a rota ficou numa coluna de no máx. 160 px (na prática ~95 px com o título "MISSÃO SELECIONADA" e o código), o que cortaria "SBSJ ➔ SBJD" em fonte 15,5. A rota passou para uma linha própria, com a largura toda; título e código ficam na linha de cima.

## Observações (não bloqueiam)
- O demonstrativo é estimativa: o fim de voo continua calculando o valor real (combustível usado, taxas, desgaste).
