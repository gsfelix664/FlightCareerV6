# Revisão QUADRO-MAPA-5A — Quadro em 3 colunas com lista de cartões

**Veredito: APROVADO** (Claude, 2026-11-29) · commit `d922ddf` no `feat/quadro-mapa-5a` (saiu de `c3b3d42`).
Aprovação de código; a aprovação final é do usuário na tela (checklist do relatório), junto com a 5B e a 5C.

## Checklist (`docs/agents/ORQUESTRACAO.md`)
1. **Escopo:** só `MissionBoardSort.cs` e testes, `MainViewModel.cs`, `MissionsView.xaml`/`.xaml.cs` e docs. `FlightMapControl`, `MissionDisplayItem`, `MainWindow` e `App.xaml` intactos.
2. **Critérios de aceite, conferidos:**
   - `MainViewModel.cs`: diff exatamente da § 4.2 (ordenação, `OnSelectedSortOptionChanged`, `MissionBoardSort.Apply` no lugar de `ToList()`, gaveta removida).
   - Painel direito: idêntico ao anterior, só `Grid.Column="2"` (comparado linha a linha).
   - Chips, busca, raio, carga compatível, LIMPAR e METAR: mesmos comandos e bindings, só mudaram de lugar.
   - Cartão: todos os campos da antiga tabela (lote, operação, METAR com tooltip, URGENTE, SOBREPESO, pagamento e $/NM, rota + MSFS + cidade com tooltip, distância, rumo, título, carga/PAX, XP, ETE, pista mínima, expiração com tooltip). Seleção vence a borda do lote (ordem dos gatilhos).
   - Barra da rota sobre o mapa some sem missão selecionada; mapa com as ligações de antes (muda na 5C).
   - `grep` da gaveta: zero. O `MissionsDataGrid_PreviewKeyDown` que sobrou fica em `MainWindow.xaml.cs:39`, é código morto **anterior** a esta tarefa e fora do escopo → vai para a QUADRO-LIMPEZA.
3. **Regras do `AGENTS.md`:** ordenação pura no Domain e estável; sem `catch {}` novo; sem banco, SimConnect ou aleatoriedade.
4. **Testes:** 7 novos com valores esperados, empate estável, distância zero e entrada nula.
5. **Build e testes (rodados pelo revisor, `review-pack.sh`):** build sem erros; 1.503 aprovados, 0 falhas.
6. **Docs:** CHANGELOG e `missoes-quadro.md` atualizados; relatório declara "visual não conferido" e "não testado no MSFS".
7. **Auditoria `agy-audit.sh`:** 54 ações, nenhuma para conferir.

## Observações (não bloqueiam)
- Com os filtros abertos, a lista perde altura em telas baixas (janela de 800 px); o botão "FILTROS" recolhe. Conferir na tela se vale começar recolhido.
