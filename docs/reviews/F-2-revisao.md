# Revisão F-2 (AIRSIM-3) — missões só com aeroportos do simulador (Claude, 2026-12-13)

**Veredito: APROVADO** (1 ajuste feito pelo revisor).

- Escopo respeitado; `MainViewModel` lido linha a linha. `agy-audit`: 88 ações, 2 conferidas (testes e limpeza da própria pasta temporária).
- Build 0 erros; 2.083 + 171 testes aprovados (antes do ajuste, que só mexe em texto da UI; depois dele, build refeito). `missions_golden.json` igual.
- **Ajuste do revisor** (`ReturnUnavailableContractsAsync`): mensagem no fim (quantos foram encerrados, ou que nenhum foi, porque o aeroporto voltou). Antes a devolução terminava em silêncio.
- **Conferido com cópia do banco real** (`board-report --coverage --db`, 10 quadros por origem): 0 missões para fora do simulador em SBMT, SDAM, SBGR, KFLL, KMIA, UTTT, UAAA e OAKB; KPBI (fora do simulador) é pulado com aviso.
- Aeroporto que muda de código no simulador (provável em KPBI e UTFN/UTNU/UTSA/UTSB/UTSS) fica como "sumido" no código antigo: quem está parado nele vê o quadro vazio e precisa do translado.
- Não conferido na tela; não testado no MSFS.
