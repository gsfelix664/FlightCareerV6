# Revisão F-3c — Pane elétrica do flap por disjuntor (Claude, 2026-12-21)

**Veredito: APROVADO.** Nada testado no MSFS.

- Escopo, contrato, dados (17 e 14 circuitos, conferidos com o plano § 3) e arquivos quentes revisados linha a linha. Auditoria do executor: 0 ações para conferir.
- Ajuste do revisor: ao reconectar ao simulador, o título ainda é o do avião anterior até a 1ª telemetria, e o serviço podia abrir o circuito errado. Agora espera 5 s depois de conectar e ignora a leitura até mandar o primeiro comando (teste `Reconectar_EsperaOTituloAntesDeComandar`).
- **Conferir no MSFS:** C152, se o flap para com o circuito 5 aberto; recarregar o avião com a pane aberta não pode contar como rearme (depende de o aviso de recarga chegar antes da leitura do disjuntor fechado); rearme pelo clique no C172 G1000.
- Build 0 erros; 2.332 + 214 testes aprovados já com a base de 21/12 (`1c2612d`).
- Limite conhecido: o dano no chicote fica nas peças, mas a contagem de rearmes recomeça ao iniciar outro voo.
