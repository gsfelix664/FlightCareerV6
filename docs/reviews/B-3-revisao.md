# Revisão B-3 — METAR emprestado da estação mais próxima (Claude, 2026-12-13)

**Veredito: APROVADO** (1 ajuste feito pelo revisor).

- Escopo respeitado; `agy-audit`: 0 ações a conferir. Build 0 erros, 2.060 testes.
- **Ajuste do revisor** (`MainViewModel.FetchRealMetarsForMissionsAsync`): `ApplyMetarUnavailable` só quando o item ainda não tem METAR. A spec mandava aplicar sempre, e uma falha passageira da NOAA apagaria o tempo já mostrado.
- **Conferido ao vivo na NOAA** (console temporário com `MetarService` e cópia do banco): SDCO → SBKP 34 NM; SDZH → SBTA 9 NM; SWPI → SBIH 105 NM; SWBC → SBTF 180 NM; NFCI (Fiji) → NFNL 108 NM; repetição em 0 ms (cache). Primeira consulta: 1 s em SP, ~9 s em lotes espalhados pelo mundo (buscas em sequência, em segundo plano).
- Não conferido na tela; não testado no MSFS.
