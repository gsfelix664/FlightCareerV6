# H-2a — Piloto de teste: motor de voo e comando replay: revisão

**Veredito: APROVADO** (Claude, 2026-12-06)

- Escopo conferido: projeto novo `FlightCareer.TestPilot`, `FlightTimeline` (Infrastructure), `Utc`/`StartUtc` no leitor da entrada, `InjectDebugFrame` e `InternalsVisibleTo` no UI. Nenhum arquivo quente tocado.
- `SingleThreadPump` serializa as continuações como a thread da janela; cópia do banco por backup online com origem `Mode=ReadOnly` (banco do usuário com tamanho e data iguais antes/depois).
- Build 0 erros; 1.969 testes (6 novos). Voo 1 reproduzido pelo revisor: mesmo resultado do executor (36,7 min virtuais em ~6 s, XP 169), repetível.
- `agy-audit`: 81 ações, 3 marcadas, todas leituras pedidas na spec (busca no código e data do banco do usuário).

**Achados levados adiante (não são defeito do H-2a):**
1. Receita 0: a preparação escolheu a missão do Setor E, mas o voo foi no Setor N (a spec não pedia casar a área com a trajetória). Vai para o H-2b: escolher a missão cujos pontos de sobrevoo a trajetória gravada cumpre.
2. Toque sem a leitura rápida (`fast`, ausente no voo 1): o cálculo pela telemetria de 1 Hz deu 474–801 ft/min com "POUSO BOUNCE" a cada segundo, contra 137/220/103 no voo real (nota 32 %, inspeção de pouso duro). Investigar o caminho de reserva no `FlightMonitor` (BACKLOG).
