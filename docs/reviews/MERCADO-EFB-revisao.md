# Revisão MERCADO-EFB — APROVADO (Claude, 2026-11-30)

- Inventário § 2.1 conferido no relatório e nas capturas (1280 e 1920 px): nada sumiu; comandos com os mesmos parâmetros.
- `MarketViewModel`: só acréscimos (catálogo no construtor, propriedades de exibição, carga da frota no início). `BuyCommand.NotifyCanExecuteChanged()` ao mudar o saldo é um acerto aceito (o botão passa a reagir ao saldo).
- Ajuste do revisor: o subtítulo do dossiê repetia o tipo ("Monomotor Pistão · Monomotor Pistão"); o tipo fica só na grade de métricas.
- Não testado: compra, venda e anúncio reais no app interativo.
