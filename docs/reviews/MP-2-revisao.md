# MP-2 — Revisão (Claude, 2026-12-04)

**Veredito: APROVADO** (com um ajuste do revisor).

- Domínio (`ManifestRules`): regras na ordem da spec, um aviso por tipo, limites ≤ 0 desligam a regra; 17 testes com valores esperados.
- Catálogo: 22 `exclusiveCabin` exatos (teste `Catalogo_ExclusiveCabin_Exatamente22Ids`); golden inalterado.
- `MainViewModel`: aceite soma os contratos já no avião + os novos do mesmo aeródromo (§ 3.2); `StartFlight` só pergunta. Bloqueios antigos intactos.
- `BriefingViewModel`: banner `CapacityWarning` (regras + MTOW por perna); gate pré-voo usa a perna de partida (§ 3.3); CASO 1 intacto.
- **Ajuste do revisor** (dúvida do relatório, lacuna da spec): em cabine conversível na configuração de carga, `MaxPayloadLbs` passa a ser a capacidade expandida (`CabinConversion.GetEffectiveCapacity`), com teste.
- Não testado na tela nem no MSFS.
