# Revisão AIRSIM-2 — Cliente SimConnect do importador de aeroportos

**Veredito: APROVADO** (com ajustes feitos pelo revisor). Revisor: Claude, 2026-11-29.

## Conferido
- Escopo: o da spec. Arquivos quentes: `SimConnectService.cs` (só `SimVersion`, 2 linhas), `App.xaml.cs` (3 linhas), `MainViewModel.cs` (texto de status), lidos linha a linha.
- Structs × ordem da definição e tamanhos (128/28/16); montagem das listas; limpeza de pedidos pendentes (fim, exceção, tempo limite, desconexão); `.Result` só depois de `IsCompletedSuccessfully`; pedidos ao SimConnect no contexto da UI, banco em `Task.Run`.
- Build 0 erros; `dotnet test` 1.418/1.418. Auditoria do Gemini: 71 ações, 1 marcada (um `dotnet test`, sem problema).

## Ajustes do revisor (os dois primeiros eram furos da spec)
1. **Fim da fila travava:** lote de 2+ sem resposta parava a sessão sem contar a falha, então os aeroportos que sempre falham nunca saíam da fila e os países nunca eram resolvidos. Agora, com lote sem resposta, repete um aeroporto que já respondeu: respondeu → conta as falhas; não → `Stalled`. Sem referência, só para com lote ≥ `StallBatchSize` (20).
2. **País de aeroporto novo** só era resolvido se a mesma sessão inserisse; sessão interrompida deixava sem país. Agora basta ter processado algum (`done > 0`).
3. **Pausa em voo** podia segurar a importação no menu principal ("no solo" falso e posição perto de 0,0): agora exige velocidade no solo > 30 kt; posição perto de 0,0 não prioriza.
4. **Proteção do banco** (nada testado no MSFS): campo recusado pelo SimConnect cancela a sessão (structs desalinhadas); detalhe a mais de 1° da posição da lista é descartado em vez de apagar as pistas.

## Só o MSFS confirma
Aceitação dos nomes dos campos (em especial `OPEN PRIMARY_APPROACH_LIGHTS`), layout das structs, `RequestAllFacilities` × `RequestFacilitiesList`, tempo da importação, fluidez da tela durante a importação e travas do SQLite com o app em uso.

## Ficou para depois (não bloqueia)
- Prioridade para aeroportos da frota e das missões (só a posição do avião prioriza).
- `TAXI_PARKING` (gates e carga), militar pelo nome, frequências.
- Aeroporto novo excluído (heliponto, só água, pista curta) volta à fila quando o resumo da lista muda.
