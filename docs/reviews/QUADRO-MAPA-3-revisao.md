# Revisão QUADRO-MAPA-3 — cartão "Informação" no briefing (Claude, 2026-11-29)

**Veredito: APROVADO.**

- Escopo: `MissionInfoCard.cs` novo, `FlightLegModel` (+`InfoCard`/`HasInfoCard`), `BriefingView.xaml` só no bloco do contrato, `BriefingViewModel` (quente) restrito à § 4.2: cache local de nomes de aeroporto e montagem do cartão no mesmo `if` das coordenadas. Nada mais mudou.
- Testes: 17 novos com valores esperados (passageiros, carga/bagagem com milhar pt-BR, duração com mínimo 0,1 h, sem aeronave, voo local, sem descrição, tipo do catálogo e reserva "GERAL").
- Build 0 erros; testes 1.439/1.439 (rodados pelo revisor no worktree da tarefa).
- Decisão do executor aceita: `ExpirationTime` padrão → "Sem prazo definido".
- Log sem acesso fora do projeto.
- Não conferido na tela (usuário) nem no MSFS.
