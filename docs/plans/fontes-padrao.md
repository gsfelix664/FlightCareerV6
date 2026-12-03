# Spec FONTES-PADRAO — Escala única de fontes (mínimo 12)

## 1. Objetivo
Decisão do usuário (2026-12-03): padronizar os tamanhos de fonte em todas as telas, mínimo 12.

## 2. Fatos
Hoje há 26 tamanhos (8 a 36) literais nos XAML de `src/FlightCareer.UI`. Recursos globais em `App.xaml`.

## 3. Arquivos
- Mexer: novo `src/FlightCareer.UI/Themes/Typography.xaml` (mesclado no `App.xaml`), todos os XAML de `Views`, `MainWindow.xaml`, `App.xaml`, `Utils/FlightMapControl.xaml`, `FontSize` em .cs de telas; teste novo; CHANGELOG; nota em `AGENTS.md` § 5 (uma linha: usar os recursos `Font*`, nunca literal).
- **Fora do escopo:** `DebugOverlayWindow.xaml`, `DebugWindow.xaml`, `AlertOverlayWindow.xaml`, `ObjectiveCardWindow.xaml`, `SplashWindow.xaml` e qualquer janela sobreposta ao simulador; texto desenhado em coordenadas de `AircraftDiagram` e de marcadores do mapa (escala própria); lógica, textos, cores.

## 4. Contrato
Recursos `sys:Double`: `FontCaption` 12, `FontBody` 13, `FontEmphasis` 14, `FontCardTitle` 16, `FontSection` 20, `FontScreen` 24, `FontDisplay` 32.
Conversão: 8–11 → Caption; 11,5–12,5 → Body; 13–14,5 → Emphasis; 15–17 → CardTitle; 18–20 → Section; 22–26 → Screen; 32–36 → Display. Usar `{StaticResource ...}` (atributo, Setter, Run, estilos). `TextElement.FontSize` e `FontSize` herdado de janela também. Faça a troca com script, depois revise tela a tela.
Ajustes de layout decorrentes: alturas fixas de linha/botão/cartão que cortariam o texto (usar MinHeight ou altura maior), `TextTrimming`/`TextWrapping` onde faltar espaço, colunas estreitas (Briefing, Missões, Mercado, Ferry). Glifos/ícones de texto (✕, ➔, ?) seguem a escala; não diminua nenhum texto que hoje seja maior que o novo valor além da tabela.

## 5. Testes
`TipografiaTests`: nenhum XAML fora da lista de exceções tem `FontSize="<número>"` nem Setter literal; os 7 recursos existem com os valores acima.

## 6. Aceite
1. Build 0 erros; testes 100 %. 2. golden igual. 3. Relatório lista cada altura/largura ajustada e o que não foi visto na tela. 4. CHANGELOG `(FONTES-PADRAO) (Gemini)`. 5. Um commit: `refactor(ui): escala única de fontes (FONTES-PADRAO)`.
