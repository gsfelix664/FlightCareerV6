# Revisão QUADRO-MAPA-1 — quadro em mapa, painel e gaveta (Claude, 2026-11-29)

**Veredito: APROVADO.**

- `MainViewModel` (quente) restrito à § 4.3: filtro de elegibilidade, `BatchMissions`/`BatchSummary`, 3 comandos, texto do botão de lote, METAR da origem (com o `catch {}` trocado por `Debug.WriteLine`) e hora da carreira nas duas montagens.
- `MissionDisplayItem`: só acréscimos (`AircraftDisplay`, `EstimatedHours`, `FlightTypeDisplay`, `DestWindDisplay`, `CareerClockUtc`/`GameTimeWindowDisplay`).
- Inventário: comparadas todas as ligações, textos, tooltips, cabeçalhos e `SortMemberPath` da tela antiga com a nova; nada sumiu (só o título "PRÉ-DESPACHO OPERACIONAL" virou "PRÉ-DESPACHO DO VOO"). Tabela movida para a gaveta com `PreviewKeyDown`; colunas 7*/3* (mín. 380); filtros recolhíveis por `ElementName`.
- Escolhas do executor aceitas: XP do lote usa `EstimatedXp` (o mesmo da coluna XP); "(+1d)" antes de "UTC".
- Testes 9 novos com valores; build 0 erros; 1.431/1.431 no worktree da tarefa. Log sem acesso fora do projeto.
- Não conferido na tela (usuário) nem no MSFS.
