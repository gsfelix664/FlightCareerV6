# Revisão MERCADO-BASE (Claude, 2026-12-23)

**Veredito: APROVADO.** Commit `823f13d`, revisto por inteiro.

- Escopo: só os arquivos da spec; `AircraftRegistrations*`, `AircraftReRegistration` e o Hangar não foram tocados.
- Base = país de `Pilot.InitialBaseICAO`; a posição atual não entra. CAP-4 continua só no Brasil.
- 40/20/40 em `market_stock.json`, confirmado pelo usuário em 2026-12-23.
- Testes: 2408 + 214 do piloto de teste, 0 falhas. `agy-audit.sh`: 53 ações, nenhuma fora do projeto.

**Prova numa cópia do banco real (base SBMT, 103 anúncios antigos):**

| Medida | Resultado |
|---|---|
| Primeira abertura | 1,7 s; 93 anúncios em 21 países |
| Brasil / América do Sul / mundo | 38 / 20 / 35 (41 / 22 / 38 %) |
| Jatos | 13 (eram 44) |
| Sem aeroporto, pista curta ou matrícula de outro país | 0 |
| Segunda abertura | mesmos anúncios, 18 ms |
| Saldo e frota do piloto | iguais |

**Não testado:** tela do Mercado no app aberto.
