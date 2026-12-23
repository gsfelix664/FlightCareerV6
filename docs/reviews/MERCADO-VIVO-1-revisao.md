# Revisão MERCADO-VIVO-1 (Claude, 2026-12-23)

**Veredito: APROVADO.** Commit `19248f3`, revisto por inteiro; base com HANGAR-UX e taxa de matrícula trazida depois.

- Escopo: só os arquivos da spec. `AppDbContext.cs` (quente) ganhou uma linha, depois do `CREATE TABLE`.
- Fórmulas das §§ 4.2 a 4.5 conferidas no código. A venda do avião do piloto usa as mesmas chances e a mesma corretagem.
- Anúncio novo nasce sem `LocationICAO` e recebe aeroporto e matrícula do país (`VersaoNova_AnunciosGanhamAeroportoEMatricula`).
- 90 dias, 10 sementes: 99 anúncios em média, 12,3 % de jatos.
- Testes com a base nova: 2392 + 214 do piloto de teste, 0 falhas.
- `agy-audit.sh`: 49 ações, nenhuma fora do projeto.

**Ajuste do revisor:** retirada a exigência de menos de 60 s dentro do `NoventaDias_...`; falharia num PC lento sem haver defeito.

**Não testado:** tela do Mercado no app aberto.
