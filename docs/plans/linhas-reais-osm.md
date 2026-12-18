# Plano — Inspeção de linhas com traçados reais (OpenStreetMap)

**Pedido do usuário (2026-12-18):** a missão `inspecao_linhas` (gerador `line_inspection`) deve seguir ferrovias, linhas de transmissão e dutos reais, no mundo todo, sem consultar a internet durante o jogo.

## 1. Fonte (decidido em 2026-12-18)
| Opção | Avaliação |
|---|---|
| Overpass pública | Descartada para o mundo todo: limites de uso, e estava sem vaga (502) na hora da medição |
| Extratos do OSM (Geofabrik/planeta) | ~85 GB para baixar e ler; o PC tinha 31 GB livres |
| **Overture Maps** (GeoParquet público, derivado do OSM) | **Escolhida:** traz as tags do OSM e filtra por coluna no servidor; cada caixa da amostra levou de 20 s a 3 min, e o mundo todo, ~40 min. Continua ODbL (© OpenStreetMap contributors) |

Relevo: GMTED2010 "máximo por célula de 30 segundos" (USGS/NGA, domínio público, 249 MB só no cache). O aeródromo mais próximo não serve de referência para uma linha que cruza serra.

## 2. Formato (decidido em 2026-12-18)
Traçados simplificados num arquivo só, `Data/places/infra_lines.json`, e não trechos prontos por aeródromo: o arquivo fica menor, não depende da lista de aeroportos e o gerador varia o trecho a cada contrato.
- **Entram:** ferrovias em uso (sem bonde, metrô, abandonadas, desativadas ou em obra); linhas de 60 kV ou mais, ou sem tensão informada; gasodutos e oleodutos com a substância informada no OSM.
- **Ficam de fora:** dutos de água, esgoto e vapor ou sem substância; trechos submersos.
- Segmentos emendados, paralelas a menos de 0,5 NM descartadas, mínimo de 15 NM por traçado, tolerância de 0,1 NM e o maior terreno de cada trecho.
- Ferramenta: `tools/places/build_lines.py` (cache fora do repositório).

## 3. Medição (amostra de 2026-12-18, OSM de 29/11/2026)
"Com linha" = há um trecho de pelo menos 15 NM começando a 3–25 NM do aeródromo, com percurso total de 40 a 200 NM. Aeródromos da base do MSFS 2024 com pista.

| Região | Aeródromos | Com linha | Ferrovia | Transmissão | Gasoduto | Oleoduto | Arquivo |
|---|---|---|---|---|---|---|---|
| Brasil, SP/PR interior | 217 | 100% | 73% | 100% | 44% | 0% | 25 KB |
| Brasil, MT/GO | 131 | 69% | 0% | 69% | 0% | 0% | 4 KB |
| Brasil, Amazônia | 36 | 17% | 0% | 17% | 8% | 0% | 2 KB |
| EUA, Kansas | 234 | 100% | 99% | 100% | 48% | 67% | 21 KB |
| EUA, Rochosas | 83 | 100% | 80% | 99% | 18% | 4% | 20 KB |
| Europa, Alemanha/França/Suíça | 323 | 100% | 100% | 100% | 86% | 76% | 48 KB |
| África do Sul | 143 | 100% | 96% | 100% | 8% | 32% | 30 KB |
| África, Quênia/Tanzânia | 187 | 79% | 61% | 76% | 0% | 0% | 10 KB |
| África, Sahel | 18 | 56% | 17% | 50% | 0% | 11% | 4 KB |

- **Precisão:** o traçado simplificado fica a no máximo 0,17 NM do OSM bruto (mediana 0,02); o raio do ponto é 0,5 NM.
- **SBWM (voo de 18/12):** a ferrovia real mais próxima passa a 23 NM.
- **Arquivo do mundo todo:** estimativa de 3 a 7 MB (170 KB em 3,3 milhões de km² de amostra, mais densa que a média). Para comparar: `country_borders.json` tem 5,7 MB e `tourist_pois.json`, 2,7 MB.

- **Resultado do mundo todo (gerado em 2026-12-18):** 4,7 MB (3,1 MB compactado), 46.170 traçados e 1,99 milhão de NM. Dos 40.234 aeródromos com pista, 87% têm linha (ferrovia 69%, transmissão 85%, gasoduto 45%, oleoduto 30%) e 86% têm trecho com relevo de até 1.500 ft. A extração levou ~40 min (10 de energia e dutos, 30 de ferrovias), baixa um arquivo de origem por vez e retoma de onde parou.

## 4. Decisões do usuário (2026-12-18)
1. **Arquivo do mundo todo** (estimado em 3 a 7 MB) vai junto com o app. Se passar bem disso, confirmar de novo antes de commitar.
2. **Aeródromo sem linha real por perto:** a missão não é oferecida; o quadro completa a cota com outros tipos.

## 5. Gerador (feito em 2026-12-18)
- Tipo sorteado entre os que existem com vértice a 3–25 NM da origem; o texto usa o tipo real.
- Pontos L1..Ln (6 a 10) em ordem sobre o traçado, a cada 3 a 8 NM; percurso total de 40 a 200 NM.
- Teto = maior terreno ao longo do trecho (arredondado para cima em 100 ft) + 1.000 ft. Só entram trechos em que o terreno varia até 1.500 ft, para o teto fixo continuar sendo voo baixo.
- **Limite conhecido:** o "desvio" do HUD continua medido da reta entre dois pontos; numa curva da ferrovia ele mostra mais que zero mesmo voando sobre os trilhos. É só informativo: não conta para o cumprimento.
