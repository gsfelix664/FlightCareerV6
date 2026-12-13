# Aeroportos e tiers

> Estado atual do sistema. Lido sob demanda (índice em AGENTS.md › 7). Atualize este arquivo quando o estado do sistema mudar.

- **O que faz:** Classifica aeroportos em tiers (1 a 4), enriquece dados de infraestrutura, resolve fronteiras e gerencia perfis de tráfego.
- **Onde está:** `Domain/Airports/` (`AirportTierClassifier`, `AirportTierRules`), `Domain/Missions/AirportProfileCatalog`, `Domain/Geo/CountryLocator`, `Infrastructure/Data/airport_tier_rules.json`, `Data/places/airport_profiles.json`, `DataSeeder`.
- **Regras e integridade:**
  - Classificação por pontuação combinada (`AirportTierClassifier`): cortes baseados em infraestrutura real (Little Navmap, OurAirports e etiquetas curadas). Pistas não pavimentadas têm teto de Tier 3.
  - Recálculo automático em lote no `DataSeeder.EnsureTiersUpToDateAsync` acionado por mudança de versão da regra (`TierRulesVersion`).
  - Etiquetas e vocações de aeroporto (`AirportProfileCatalog`): tags de malha aérea (`linha`, `linha_auto:hub`, `carga`, `hospital`, etc.) determinam a geração e os destinos de voos de linha regular e missões especiais. Jatos de linha exigem hubs conectados.
  - Perfis (`airport_profiles.json`) gerados por `tools/places/airport_profiles.py <repo> <saida> <lnm> <json> <tier-report.csv>`: as heurísticas `isolado`/`interior_distante`/`fazenda`/`turistico_poi` usam o tier do jogo. Depois de mudar lista curada: gerar, rodar `tier-report`, gerar de novo e subir `Version` em `airport_tier_rules.json`. Regras na versão 4 (2026-12-13, `mro` em SBJF e recálculo do B-20). Corte de `isolado`: 200 NM (decisão do usuário, 2026-11-25).
  - Banco do Little Navmap fora do git (repositório público): recorte (`airport`, `runway`, `metadata`) em `references/lnm/little_navmap_msfs24.sqlite.gz` no PC de casa, copiado à mão. Em outro PC, descompactar em `%AppData%\ABarthel\little_navmap_db\`; gera `tier-report` e perfis idênticos aos do banco completo.
  - Resolução geográfica de países (`CountryLocator`): mapeia coordenadas geográficas contra fronteiras vetoriais (`country_borders.json`) com aproximação por aeroportos vizinhos (`AirportSpatialGrid`) para áreas costeiras e ilhas.
  - Relatório e auditoria via comando `tier-report` no CLI `FlightCareer.Replay`. Não testado no MSFS.

## Sincronização com o simulador (AIRSIM-1 e AIRSIM-2)
- **Lógica e persistência:** `Domain/Airports/Sim/` (`SimAirportListItem`, `SimRunwayData` com `HasLights`, `SimAirportDetail`, `SimSurface`, `SimAirportFingerprint`, `SimAirportDiff`, `SimAirportRecordBuilder`, `SimFacilityStructs`, `SimFacilityAssembler`, `SimAirportListAssembler`, `ISimFacilityClient`), entidades `SimSyncState` e `SimAirportQueueItem`, `Infrastructure/Services/SimAirportSyncStore` e `Infrastructure/Services/SimAirportImportSession`.
- **Cliente SimConnect e UI (AIRSIM-2 — implementado, falta teste no MSFS):** `UI/Services/SimConnectFacilityClient` (definição 3000, `RequestAllFacilities` 3001 com fallback `RequestFacilitiesList` 3002, detalhes 4000+ com `APPROACH_LIGHTS`), `UI/Services/SimAirportImporter` (delay inicial 10 s, pausa em voo, rodízio na 1ª execução concluída, `DataSeeder.ResolveMissingCountriesAsync` para aeroportos novos, log em `logs/airport-sync.log`) e status discreto no cabeçalho (`MainViewModel.AirportSyncText` / `MainWindow.xaml`). `IsLighted` é aditivo (luzes de aproximação OU ILS OU herdado da pista existente).
- **Ids (2026-12-01):** a primeira sincronização real caía com `DbUpdateConcurrencyException` porque o seed do Little Navmap gravava Ids sem hífen; corrigido (ver `banco.md`). Falta rodar de novo com o MSFS.
- **Campos novos em Airport:** `Source` ("Sim", "LittleNavmap", "Csv"), `SimRegion`, `SimFingerprint` e `SimCheckedUtc`.
- **Ainda não ligado (AIRSIM-3):** garantia nas missões e quadro para filtrar `IsInSimulator`, aviso/devolução sem multa em missões aceitas e contagem no `board-report --coverage`.
- **Acentos:** nomes/cidades vindos do Little Navmap podem chegar com UTF-8 lido como Latin-1; `MojibakeRepair` corrige na importação e `DataSeeder.RepairAirportTextAsync` a cada inicialização.
- **Nomes trocados pelo MSFS (B-4):** a tradução chama `SDNY`, `SNJO` e `SSAQ` de "Aeroclube de Ushuaia"; `Domain/Airports/AirportNameCorrections` corrige na importação e em `RepairAirportTextAsync`, só enquanto o texto errado existir.
- **Voo regular no tier (B-20):** a importação usa o `ScheduledService` já gravado (o simulador não informa isso); passar `null` tirava 15 pontos.
- **SBST sem torre é o correto no MSFS 2024:** 118.650 "SANTOS" é UNICOM, sem frequência de torre.
- **Fonte de oficinas (`mro`) no Brasil:** dados abertos da ANAC, `OficinasManutencao.csv` (UTF-16, por cidade e CEP): `https://sistemas.anac.gov.br/dadosabertos/`.
