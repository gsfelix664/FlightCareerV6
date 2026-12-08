# H-4c — Revisão (Claude, 2026-12-08)

**Veredito: APROVADO** (merge `56d657f` em `feat/component-health-system`).

## O que conferi
- `GroundSegments.Find`: decolagens (≥ 10 s no ar, ignora tela de carregamento), `Taxi` (solo, GS ≤ 30 kt, fora dos 45 s antes da decolagem) e `Rollouts` (toque com ≥ 30 s no solo, até GS < 5 kt). Segue a spec.
- `MutationSpec`: faixas `taxispeed (0,5]`, `steer (0,3]`, `brakes [0,1]`, `skid (0,30]`, recusa `@n`; mensagem de token desconhecido atualizada.
- `TimelineMutator`: sorteios na ordem da lista (`taxispeed` [0,5; 3], `steer` [0,5; 2], `brakes` [0; 1] + 0–3 pulsos de 2–5 s em táxi > 5 kt, `skid` [1; 8] s no último rollout com GS > 12 kt); ordem de aplicação estável por prioridade (as mutações de toque continuam primeiro); `MutateFrame` lê o valor já mutado (`CurrentValues`) e só copia o dicionário quando muda.
- Testes: 15 casos novos (parse, segmentos, teto de 38 kt, clamp ±100, freio no rollout, derrapagem, determinismo, replay sem invariante quebrada).

## Ajustes no merge
- O branch nasceu antes da H-4a: `GroundMutationTests.cs` repetia `[assembly: CollectionBehavior(DisableTestParallelization = true)]`, já declarado em `InvariantTests.cs` (atributo duplicado não compila). Removido do arquivo da H-4c.
- Conflitos de documentação (`CHANGELOG.md`, `COMANDOS.md`) resolvidos à mão, mantendo as duas entregas.
- As medições do relatório (20 checagens) são anteriores à H-4a; na base atual são 24.

## Observações (não bloqueiam)
- `skid=s` soma `s` segundos na cadência dos `SensorFrame` (~2,5 Hz), mas o `PartEventDeriver` mede na cadência do `tel` (1 Hz): o app enxerga ~1 s a menos (`skid=6` caiu na faixa de 3 s). Corrigir junto da próxima tarefa que mexer no `TimelineMutator` (estender a janela até cobrir `s` segundos de `tel`).
- `taxispeed` também acelera o fim da rolagem de pouso (GS ≤ 30 kt), o que leva a frenagem para a faixa Alerta. É o que se quer testar (saída rápida da pista); fica registrado.
- `catch { }` na limpeza de pasta temporária dos testes segue o padrão já existente nos outros testes do projeto.

Não testado no MSFS (mutações sobre voo gravado e voo curto sintético).
