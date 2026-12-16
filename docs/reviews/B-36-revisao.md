# Revisão B-36 / B-37 / B-40 — mercado de usados (Claude, 2026-12-16)

**Veredito: APROVADO** (1 rodada).

- `MarketSimulationService` lido inteiro: estoque carregado uma vez antes do laço, venda única por anúncio, reposição sobre a lista em memória, último tick gravado no mesmo `SaveChanges` das vendas.
- Testes: `FlightCareer.Tests` 2203/2203 depois do merge.
- Cópia do banco do usuário: ativos 67 → 100; 54 anúncios NPC com ano impossível → 0; segunda chamada seguida não muda nada; +10 h e +200 h ficam entre 95 e 110; saldo e frota do piloto iguais (sem anúncio próprio).
- Ajuste do revisor: `MainViewModel` relê o saldo depois de abrir o mercado, porque a venda com o app fechado credita por outro contexto.

**Não testado:** tela do Mercado e venda de avião do jogador no app. As faixas de produção são estimativas sem fonte conferida.
