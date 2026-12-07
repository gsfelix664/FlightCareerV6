# Revisão H-3 — mutações e caos (Claude, 2026-12-07)

**Veredito:** APROVADO, com três ajustes feitos pelo revisor no próprio branch.

1. `missao_fechada` era invariante em todo voo terminado de um cenário. O pouso fora de pista mantém os contratos de propósito (`voo-integridade.md`), então agora só é invariante com `Outcome.Success`.
2. `TouchdownWindows` contava o pacote da tela de carregamento (posição 0/90, `OnGround` = 0) como voo: criava um toque falso nº 1 nas gravações reais (desloca `@n`) e o sorteio do cruzeiro caía antes do início. O `teleport` levava até a posição inicial e a preparação falhava ("nenhum aeroporto a 3 NM"). Agora ignora posição inválida (mesmo critério do runner), com teste `TouchdownWindows_LoadingScreenPacket_IsNotTouchdown`.
3. `cenario_ctd_reinicio` no voo gravado: o reinício era bloqueado por "COMBUSTÍVEL DIVERGENTE" porque o app já gravou no hangar o consumo até o corte e o piloto de teste reinjeta o estado inicial. Isso vira AVISO quando é o único bloqueio e o hangar ficou entre 0 e o valor inicial.

Arquivo quente (`SimConnectService.cs`): só a linha `InjectDebugPause`, conferida.
Voo gravado 06/12 (semente 3): `ctd` 0 FALHA; `teleport` 1 FALHA (B-10, achado real); `bank=15@2` 20 OK.
Achados que viraram bugs: B-10 (P2, salto de posição) e B-11 (P3, inclinação no toque pelo caminho de 1 s).
