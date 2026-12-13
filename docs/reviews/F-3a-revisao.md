# Revisão F-3a — mapa de circuitos no SimVarProbe (Claude, 2026-12-13)

**Veredito: APROVADO** (ajustes feitos pelo revisor). `agy-audit`: 69 ações, 0 para conferir. Escopo respeitado.

`CircuitMapSession.cs` lido linha a linha. Corrigido pelo revisor:
1. Ctrl+C cancelava também as leituras de conferência: a restauração final nunca confirmava e a conexão fechava logo após a escrita (`_restoring`).
2. O código de saída 3 se perdia no `finally`; agora a restauração final decide o código.
3. Se um circuito não voltar, tenta de novo e **para a varredura** (antes seguia e podia deixar até 60 disjuntores puxados).
4. Segurança (solo, parado, freio, motor cortado) conferida antes de cada circuito e depois do Enter, não só no início.
5. Um só tipo com vários índices locais caía em "ambíguo" (teste novo `Build_UmTipoComVariosIndicesLocais_ContinuaMapeado`).

- Build 0 erros. `FlightCareer.Tests`: 2.101 de 2.102; a falha é do teste intermitente B-21 (já existia, ver BACKLOG), que passou em 11 de 12 repetições isoladas.
- Sem o MSFS: `circuits --read-only` sai com código 1 e mensagem clara; `--pull abc` é recusado.
- **Não testado no MSFS**: nem a escrita em `CIRCUIT BREAKER PULLED`/`CIRCUIT CONNECTION ON`, nem a restauração, nem o Ctrl+C com o sim aberto.
