# MP-2B — Revisão (Claude, 2026-12-04)

**Veredito: APROVADO.**

- `ExclusiveBlocking` em 9 ids (teste de contagem); `panoramico` fase 2 (a fase do quadro vem do catálogo via `CareerPhaseCatalog.ResolvePhase`); golden inalterado (não guarda fase).
- `ManifestRules`: bloqueante cita a instrução, VIP/aeromédico/paraquedismo continuam só avisando; `Blocking` e `FormatWarning` com bloqueantes primeiro.
- `MainViewModel`: aceite e `StartFlight` param com "Voo de Instrução (NO-GO)"; o YesNo lista só os não bloqueantes. Nada mais mudou no arquivo quente.
- Observação para a MP-3: `navegacao_vfr` + carga para a 1ª escala gera pernas SDCO→SNZG→SDCO→SNZG (planejador encadeia mal); irrelevante aqui porque bloqueia.
- Contratos panorâmicos já gerados/aceitos mantêm `RequiredPhase` 1 até o quadro renovar.
- Não testado na tela nem no MSFS.
