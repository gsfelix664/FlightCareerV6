# Navegação de instrução só de ida (NAV-IDA)

**Estado:** implementado e aprovado (2026-11-27, revisão NAV-IDA (histórico no git)). Não testado no app nem no MSFS.

## Problema
Fase 1 em SNZG (tier 3): ~88% dos contratos aceitáveis voltam à origem (instrução local 10, TGL 10, navegação VFR 10, cheque 6, panorâmico 6; translados só de ida 3 + 3). Origem: `achados-voo-sdco.md` › Decisões abertas.

## Regras trazidas pelo usuário (2026-11-27)
Texto colado pelo usuário sobre treinamento/ANAC (**não conferido contra o RBAC 61 vigente**: conferir na spec):
- **Primeiras navegações (duplo comando):** aeródromos a 50–100 NM, pouso fácil, pouco tráfego ou infraestrutura básica de abastecimento; repetir um ou dois destinos conhecidos.
- **Intermediárias e solo:** variar destinos: controlados (torre/APP), espaços aéreos mais complexos, pistas curtas, relevo diferente.
- **Longa (PP):** voo solo de no mínimo 150 NM com dois pousos completos em aeródromos diferentes (rota triangular ou multi-pernas).

## Decisões do usuário (2026-11-27)
1. Criar **navegação VFR só de ida** com **peso 10**.
2. Etapa escolhida **pelo nível**: níveis 1–2 só iniciante (50–100 NM, poucos destinos próximos repetidos); níveis 3–5 entram os intermediários.
3. Longa: **variante na navegação VFR triangular** (`navegacao_vfr`), mínimo 150 NM e dois aeródromos diferentes com pouso completo; sem tipo novo e sem virar requisito de promoção.
4. Peso dos translados: **não** foi pedido mudar.

## Fatos para a spec
- `mission_catalog.json` › `navegacao_vfr`: `baseByTier` {1:0, 2:3, 3:10, 4:6}; perfis `triangle` 80–250, `out_and_back` 80–240, `triangle_tgl` 75–200 NM; destinos tier 3, mesmo país; gerador `vfr_triangle` (`MissionGenerator.CreateVfrTriangleMissionSync`).
- O sorteio (`MissionBoardCore`) não recebe o nível do piloto hoje: passar o dado (jogo, bots/simulador de carreira e `board-report`) e definir o que acontece com o quadro salvo quando o nível muda.
- Pesos: `MissionWeighting.OriginWeight`; novo tipo muda `missions_golden.json` (justificar).

## Revisão e escolhas da spec (Claude, 2026-11-27)
Plano conferido contra o código: fatos corretos, com duas ressalvas.
- RBAC 61.81 (PP-A), pela orientação da ANAC: 10 h solo, 5 h de navegação solo e ao menos uma navegação solo de 270 km (150 NM) com pouso completo em dois aeródromos diferentes. Bate com a decisão 3. O texto consolidado vigente não foi lido.
- `CreateVfrTriangleMissionSync` ignora `rangeNm` do perfil (pernas e totais fixos no código); a variante longa lê `rangeNm`/`legNm` do perfil.
- Tipo `navegacao_vfr_ida` (gerador `vfr_one_way`), peso por tier {1:0, 2:3, 3:10, 4:6}; perfis `iniciante` (60, 50–100 NM, tier 3) e `intermediaria` (40, 50–150 NM, tiers 2–3, a partir do nível 3).
- Nível no sorteio: campo `minPilotLevel` no perfil; nível nulo não filtra. Quadro salvo não é invalidado quando o nível muda.
- Iniciante: lista fixa dos 3 mais próximos por origem (distância, depois ICAO), preferindo sem torre e pista pavimentada ≥ 2.500 ft; sem candidato, relaxa (pavimentada ≥ 2.500 ft, depois qualquer). Intermediária: peso 1 + 2 por característica (torre; pista ≤ 3.000 ft ou não pavimentada; desnível ≥ 1.000 ft da origem). Pista mínima 1.800 ft. Sem candidato: a missão não é criada.
- Longa: perfil `triangle_long` (peso 20, 150–300 NM, pernas 40–130, pouso completo), também a partir do nível 3 (solo). Ajustável no catálogo.
- Spec: `NAV-IDA` delegada ao Gemini em 2026-11-27.

## A definir na spec (resolvido acima)
- Peso por tier (proposta: 10 no tier 3; 2 e 4 como a triangular, 3 e 6).
- "Poucos destinos repetidos": critério determinístico por origem.
- Etiquetas de destino para torre, pista curta e relevo; o que fazer sem candidato no raio.

## Decisão de 2026-12-04 (`INSTR-DIST` — alinhamento RBAC 61)
- **Contexto:** Pela regra do RBAC 61, voo local vai até 27 NM (50 km) e navegação tem pernas > 27 NM. No jogo, limites antigos estavam fixos no código (`5–15` NM em área sintética, `40–120` NM no out-and-back, `25–70/90` NM no triângulo, `Tier == 3` fixo) e deixavam aeródromos tier 4 com boa pista (ex.: Atibaia `SDTB`, tier 4, terra 3.777 ft, a 22,9 NM de `SBMT`) fora do cheque curto.
- **Decisões do usuário (2026-12-04):**
  - `instrucao_local`: área sintética a **8–20 NM** (`areaNm: [8, 20]`; áreas reais do DECEA continuam com prioridade).
  - `navegacao_vfr`: tiers **3 e 4** (`triangle` 28–75 / 150–200; `triangle_tgl` 28–60 / 90–180; `out_and_back` 30–60 / 60–120; `triangle_long` 100–150 / 300–400 com `phase: 2`).
  - `navegacao_vfr_ida`: tiers **2, 3 e 4**, distância mínima **28 NM** (`iniciante` 28–100, `intermediaria` 28–150).
  - `cheque`: tiers **2, 3 e 4**, dividido em duas variantes com peso 50/50 — `area` (15–30 NM da origem, 2 TGL) e `out_and_back` (perna 15–30 NM, total 30–60 NM, pouso com parada total no destino e retorno à origem; cai em `area` se não houver destino elegível). Desvio para alternativa no cheque ficou fora de escopo nesta entrega.
  - **Tier 4:** só entra como destino/escala quando a melhor pista tiver comprimento ≥ **2.500 ft** (`minRunwayFtByTier: {"4": 2500}`). Caso real `SBMT → SDTB` (22,9 NM): elegível apenas no **cheque `out_and_back`** (15–30 NM) e nunca na navegação (< 28 NM).

## Decisão de 2026-12-04 (`VISUAL-REF` — referência visual em área sintética)
- **Contexto:** Sem área real do DECEA, os setores sintéticos de `instrucao_local` e `cheque` (`area`) sorteavam apenas rumo cardeal e distância no vazio, enquanto escolas de aviação delimitam setores por referências visuais reconhecíveis do ar.
- **Decisão do usuário (2026-12-04):** Ancorar as áreas sintéticas nos POIs visuais já disponíveis no repositório (`tourist_pois.json` / Wikidata: `lago`, `barragem`, `montanha`, `pico`, `ilha`, `cachoeira`, `vulcao`, `cabo`, `praia`, `ponte`, `farol`, via `areaRefKinds` no catálogo), mantendo ≥ 5 NM de aeroportos tier 1/2, deduplicando por nome pela maior popularidade e preservando o sorteio procedural atual como fallback quando não houver POI elegível.
- **Tarefa futura:** Incorporar bases de cidades, rodovias e rios (GeoNames/OSM) para ampliar as referências visuais onde não há POIs naturais/estruturais do Wikidata.
