# SimVarProbe — Ferramenta de Sondagem e Gravação de SimVars

Ferramenta CLI do FlightCareer que conecta ao Microsoft Flight Simulator (MSFS), valida todas as SimVars do catálogo contra o simulador em execução (sem que variáveis rejeitadas desloquem os dados) e grava a telemetria contínua a cada 1 segundo em CSV.

---

## 1. Como Rodar

Execute a partir da raiz do repositório com o simulador aberto e aeronave carregada:

```bash
# Gravação completa (Fase A de sondagem + Fase B contínua até 'q'+Enter)
dotnet run --project src/FlightCareer.SimVarProbe

# Apenas validação de nomes (Fase A), gerando report.csv e summary.txt
dotnet run --project src/FlightCareer.SimVarProbe -- --probe-only

# Gravação com duração automática fixa de 60 segundos
dotnet run --project src/FlightCareer.SimVarProbe -- --duration 60

# Filtrando SimVars específicas por expressão regular
dotnet run --project src/FlightCareer.SimVarProbe -- --filter "^(GENERAL ENG|AIRSPEED)"

# Ver ajuda completa de argumentos
dotnet run --project src/FlightCareer.SimVarProbe -- --help
```

---

## 2. Roteiro de Teste Operacional

Para mapear e validar o comportamento das variáveis ao longo de um voo:

1. **Pátio (Cold & Dark):** com a aeronave estacionada e aviônicos/motor desligados, inicie o `SimVarProbe`.
2. Assim que a Fase B iniciar, digite:
   ```text
   m patio
   ```
   e pressione Enter para marcar o estado estático no log.
3. **Partida do motor:** ao iniciar o checklist de acionamento, digite:
   ```text
   m partida
   ```
4. **Táxi:** ao iniciar o rolamento para a pista:
   ```text
   m taxi
   ```
5. **Decolagem e Voo:** na corrida de decolagem e nivelamento:
   ```text
   m voo
   ```
6. **Pouso e Corte:** após pousar, taxiar e cortar o motor:
   ```text
   m pouso
   ```
7. **Finalizar:** digite:
   ```text
   q
   ```
   e pressione Enter (ou use `Ctrl+C`). O programa salvará os relatórios e exibirá o diretório de saída.

---

## 3. Estrutura dos Arquivos de Saída

Os arquivos são gravados em `%LocalAppData%\FlightCareer\probe-logs\<yyyyMMdd-HHmm-NOME_AERONAVE>\`:

- **`report.csv`**: inventário completo com o status final de cada SimVar testada:
  - `slot`: nome com índice (ex.: `GENERAL ENG RPM:1`).
  - `simvar`, `index`, `unit`, `isString`, `source`, `category`, `settable`.
  - `status`:
    - `AceitaVariando`: SimVar aceita pelo MSFS e com valores dinâmicos durante a sessão.
    - `AceitaConstante`: SimVar aceita, mas com valor inalterado (ex.: motor inativo ou recurso fixo).
    - `AceitaSemAmostras`: SimVar aceita na sondagem, mas sem leituras válidas (ou apenas NaN).
    - `Rejeitada`: nome não reconhecido pelo MSFS (`NAME_UNRECOGNIZED`). Nunca entra nos blocos de gravação.
    - `Erro`: erro ou exceção reportada pelo SimConnect.
    - `SemResposta`: timeout durante a sondagem inicial.
  - `samples`, `distinct`, `min`, `max`, `first`, `last`.
- **`summary.txt`**: sumário executivo com contagens por status, aeronave, duração e lista explícita de SimVars rejeitadas.
- **`values.csv`**: telemetria a cada 1 segundo das variáveis numéricas aceitas (`utc,sim_rate,marker,<slots...>`).
- **`strings.csv`**: registro cronológico de mudanças em variáveis textuais (`utc,slot,valor`).

---

## 4. Modo `circuits` (Mapa Elétrico por Aeronave)

Descobre automaticamente qual índice global (`circuit.N`) corresponde a cada tipo elétrico do MSFS (flap, GPS, piloto automático, luzes, pitot, transponder...) puxando e rearmando disjuntores e desconectando/reconectando circuitos no solo.

### Pré-requisitos de segurança (validados antes de qualquer escrita)
- Aeronave no solo (`SIM ON GROUND = 1`), parada (`GROUND VELOCITY < 1 kt`), freio de estacionamento acionado (`BRAKE PARKING POSITION = 1`) e todos os motores cortados (`GENERAL ENG COMBUSTION:1..4 = 0`). Caso contrário, encerra com código `2`.
- Ligue bateria, aviônicos, luzes e aquecimento do pitot antes de iniciar para que as variáveis `CIRCUIT ... ON` / `LIGHT ... ON` gerem evidência.

### Como rodar
```bash
# Varredura padrão (circuitos 1..60, métodos Breaker e Connection)
dotnet run --project src/FlightCareer.SimVarProbe -- circuits

# Apenas leitura: lista tipos declarados (ELECTRICAL CIRCUIT EXISTS) e estado dos circuitos
dotnet run --project src/FlightCareer.SimVarProbe -- circuits --read-only

# Teste interativo de um único disjuntor (para testar rearme no cockpit 3D; restaura ao sair)
dotnet run --project src/FlightCareer.SimVarProbe -- circuits --pull 7

# Ajustar limites e pular confirmação inicial
dotnet run --project src/FlightCareer.SimVarProbe -- circuits --max-circuit 40 --settle-ms 800 --yes --out pasta/
```

### Saída e códigos de retorno
Gravados em `%LocalAppData%\FlightCareer\probe-logs\<yyyyMMdd-HHmm>-circuits-<NOME_AERONAVE>\`:
- **`circuits-report.csv`**: uma linha por circuito e método (`Breaker`, `Connection`) com aceitação, restauração, amperes antes/durante, tensão, chave, tipos, evidência e ruído.
- **`electrical-map.json`**: bloco `electricalMap` pronto para o perfil da aeronave, além de listas `ambiguous` e `unmapped`.

Códigos de saída: `0` concluído com restauração confirmada; `1` sem conexão com o MSFS ou erro de argumento; `2` condição de segurança não atendida; `3` alguma variável alterada não pôde ser confirmada como restaurada.
