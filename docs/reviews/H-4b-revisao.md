# H-4b — Revisão (Claude, 2026-12-08)

**Veredito: APROVADO com ajustes do revisor** (merge `60db401`; tokens da H-4d no `FuzzProfile` em `cce0e52`).

## O que conferi
- `MemoryDatabase`: mestre em memória (`Mode=Memory;Cache=Shared;Pooling=False`) carregado por `BackupDatabase` da origem só leitura, com conexão guardiã; clone por execução, `SaveTo` para exportar e `Dispose` que libera a memória.
- `ReplayRunner`: sem `WorkDbConnectionString` o `replay` continua igual (cópia em arquivo); com ela, usa a fábrica do chamador e não limpa o banco. Regressão de 06/12 09h14: 24 OK.
- `FuzzCaseSampler`: `CaseSeed` SplitMix64; ordem do sorteio igual à da spec; pares exclusivos respeitados; reforço de solo em 1/3.
- `FuzzRunner`: laço sequencial (o blackbox usa o relógio virtual no nome), política do fuzz (`Esperado` → AVISO), exportação do caso que falhou (`caso.json`, voo efetivo, blackbox, relatório) e `--repro` com os mesmos status.
- `DateTime.Now`/`Stopwatch` só em nomes de pasta e tempos de parede do relatório, fora do pipeline de voo.

## Análise do lote de 100 (seed 1) e ajustes
34 casos com invariante quebrada, 0 exceções. Separação:
- **`pecas_saude` (16).** Dois motivos:
  - Defeito real **B-16** (BACKLOG): o King Air PS-CIB, comprado usado, tem peças criadas com ±3 % em volta da barra. A reconciliação do início do voo sobe todas até a barra.
  - Artefato do teste: `--state wornparts`/`fullparts` mexiam só nas peças, e a mesma reconciliação desfazia o estado. **Ajuste:** `StateMutator` sincroniza barras e colunas antigas (`SyncComponentsFromParts` + `WriteToLegacy`).
- **`missao_fechada` (6).** Falso positivo com `--mission-pick aleatoria`: pousar fora do destino do contrato mantém o contrato aceito, o que é correto. **Ajuste:**
  - `PreparedFlight.MissionDestinationIcao` (novo);
  - entrega = pouso no destino do contrato;
  - pouso em outro aeródromo exige o contrato ainda aceito.
- **`cenario_pause` (4).** Falso positivo: a checagem exigia sucesso mesmo com `slewair`, `teleport` ou acidente no mesmo caso. **Ajuste:** sucesso só é exigido quando a pausa está sozinha (sem outro caos, mutação ou perda total); a duração descontada é sempre conferida.
- **`cenario_ctd_reinicio` (1).** Uma pane com item inoperante, registrada antes do corte, bloqueou o reinício de propósito. **Ajuste:** vira AVISO, como a divergência de combustível.
- **`cenario_refinish` (8).** B-13, já conhecido.
- **`xp` (5).** B-12, voo do acidente real de 06/12 23h16.
- Testes dos ajustes em `FuzzReviewFixesTests.cs` (5).

## Para a próxima tarefa (H-4e)
- O avião sorteado do hangar pode ser de outro tipo que o voo gravado (C172 gravado voando como King Air), o que gera eventos sem sentido (excesso de torque na caixa de redução). Restringir o sorteio a aviões do mesmo modelo do voo gravado.
- 32 % dos casos terminam em perda total porque 1 das 3 sementes é o acidente real; isso cobre o caminho da perda total, mas pesa no lote.

Não testado no MSFS (lote offline sobre clones do banco).
