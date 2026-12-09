# Passagem de sessão
> Uma tarefa por sessão (`AGENTS.md` › 4.9). Reescreva ao terminar, **máximo 40 linhas**; histórico fica no `docs/CHANGELOG.md` e no git.
**Última atualização:** 2026-12-09 (87ª sessão), Claude, PC de casa. Base `feat/component-health-system`.
**Estado:** **B-16 feito** (Claude, direto, branch `fix/b16-pecas-provisionadas` integrado): `PartMigrationService.AlignComponentsToParts` cria as barras que faltam e alinha barras e colunas antigas ao agregado das peças logo após a compra de usado ou a migração; o 1º voo não sobe mais peça de graça. Aviões já migrados não são refeitos. B-19 (combustível) segue para conferir no voo. **2.021 + 151 testes** passando (1 em Skip: B-13). Não testado no MSFS.

## Onde está o que falta: `docs/BACKLOG.md`
Lista única de bugs (ID `B-n`, prioridade P1–P3), conferências no voo e funcionalidades (`F-n`). **Não repita a lista aqui.**
Regra: próxima tarefa = primeiro P1 aberto; sem P1, o primeiro P2; funcionalidade só sem P1.

## Próxima tarefa
0. **B-13** (P2): finalização dupla paga 2× (teste `Replay_ChaosRefinish_DoesNotPayTwice` em Skip); depois **B-14** (P2, `AMBIENT PRECIP STATE` é máscara, correção de 1 linha no BACKLOG).
1. Sem P2 depois disso: specs do piloto de teste (item 2) ou P3.
2. Specs pendentes do piloto de teste (plano § 10): **H-4f** (cadeia de duas pernas com abastecimento pago; rever com o B-19: o abastecimento entre pernas só vale com o monitoramento desligado) e **H-4g** (sementes por perna `arquivo@início`, recorte da linha do tempo na perna e desfecho do blackbox original, fecha o B-12).
3. P3: B-17, B-12, B-15, B-11, B-9, B-6, B-3, B-4.

## Conferir no voo (MSFS)
- B-16: comprar um usado e voar; nenhuma peça sobe ao ativar o monitoramento.
- B-19: pelo menu do MSFS, abastecer antes de soltar o freio (cancela), numa escala de motor ligado (invalida e cancela) e em voo (invalida e segue); conferir o Hangar = a bordo − não pago.

## Notas
- Comandos do piloto de teste (`replay`, `fuzz`, `--repro`, `--start`, `--state`, `--mutate`): `docs/agents/COMANDOS.md`; decisões no plano § 10.
- `replay` num worktree precisa de `--db <banco do UI>` (o banco padrão é procurado no próprio worktree).
- Mutações de rota (`groundfuel`, `divert`...) se ancoram no **último pouso da gravação inteira**: em gravação de várias pernas não mudam a perna reproduzida (H-4g). Para `groundfuel` na escala use `stopgo=5;groundfuel=8` no C152 de 07/12 06h33.
- Sementes REC: 06/12 09h14 e 23h16 (acidente real, B-12), 07/12 06h33 e 08/12 05h42 (4 pernas: `--start` auto, 1240, 2440, 3290; a 3290 é a pane com pouso forçado).
- Gravações reais começam com pacotes da tela de carregamento (posição 0/90, no ar): código que varre a linha do tempo deve ignorá-los.
- O piloto de teste não escreve no banco do usuário; o app aberto trava o build da UI: teste num worktree separado ou com `-p:OutDir=<pasta temporária>`.
- PC do escritório: 4 GB, sem MSFS. SDK 2024 em `C:\MSFS 2024 SDK`.
- Logs: blackbox `src/FlightCareer.UI/bin/Debug/net10.0-windows/logs/flights/`; erros `.../logs/app-errors.log`; REC `%LocalAppData%\FlightCareer\sensor-logs\` (UTC).
- Worktree do Gemini `C:/PROJETOS/FLIGHTCAREERV6-gemini` (branch `fix/b19-combustivel-regra-unica`) já integrado: pode ser reaproveitado na próxima delegação.
