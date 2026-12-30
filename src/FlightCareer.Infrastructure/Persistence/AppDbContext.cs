using FlightCareer.Domain.Entities;
using FlightCareer.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Threading.Tasks;

namespace FlightCareer.Infrastructure.Persistence
{
    public class AppDbContext : DbContext, IAppDbContext
    {
        public DbSet<Pilot> Pilots { get; set; }
        public DbSet<Flight> Flights { get; set; }
        public DbSet<AircraftType> AircraftTypes { get; set; }
        public DbSet<Airport> Airports { get; set; }
        public DbSet<Runway> Runways { get; set; }
        public DbSet<PilotAircraft> PilotAircrafts { get; set; }
        public DbSet<Mission> Missions { get; set; }
        public DbSet<FinancialTransaction> FinancialTransactions { get; set; }
        public DbSet<MarketListing> MarketListings { get; set; }
        public DbSet<AircraftComponent> AircraftComponents { get; set; }
        public DbSet<AircraftPart> AircraftParts { get; set; }
        public DbSet<AircraftDefect> AircraftDefects { get; set; }
        public DbSet<AircraftLimitProfileEntity> AircraftLimitProfiles { get; set; }
        public DbSet<AircraftLimitEntity> AircraftLimits { get; set; }
        public DbSet<SimSyncState> SimSyncStates { get; set; }
        public DbSet<SimAirportQueueItem> SimAirportQueue { get; set; }
        public DbSet<MarketState> MarketStates { get; set; }

        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<PilotAircraft>()
                .Property(a => a.InsurancePlanId)
                .HasDefaultValue("basic");

            modelBuilder.Entity<PilotAircraft>()
                .Property(a => a.YearOfManufacture)
                .HasDefaultValue(0);

            modelBuilder.Entity<PilotAircraft>()
                .Property(a => a.PurchasePricePaid)
                .HasDefaultValue(0.0)
                .ValueGeneratedNever();

            modelBuilder.Entity<Flight>()
                .Property(f => f.IsTotalLoss)
                .HasDefaultValue(false)
                .ValueGeneratedNever();

            modelBuilder.Entity<Pilot>()
                .HasMany(p => p.Flights)
                .WithOne(f => f.Pilot)
                .HasForeignKey(f => f.PilotId);

            modelBuilder.Entity<Pilot>()
                .HasMany(p => p.Hangar)
                .WithOne(pa => pa.Pilot)
                .HasForeignKey(pa => pa.PilotId);

            modelBuilder.Entity<PilotAircraft>()
                .HasMany(pa => pa.Components)
                .WithOne(c => c.PilotAircraft)
                .HasForeignKey(c => c.PilotAircraftId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AircraftComponent>()
                .HasIndex(c => new { c.PilotAircraftId, c.Kind })
                .IsUnique();

            modelBuilder.Entity<PilotAircraft>()
                .HasMany(pa => pa.Parts)
                .WithOne(p => p.PilotAircraft)
                .HasForeignKey(p => p.PilotAircraftId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AircraftPart>()
                .HasIndex(p => new { p.PilotAircraftId, p.PartId, p.EngineIndex })
                .IsUnique();

            modelBuilder.Entity<AircraftLimitProfileEntity>()
                .HasMany(p => p.Limits)
                .WithOne(l => l.Profile)
                .HasForeignKey(l => l.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AircraftLimitProfileEntity>()
                .HasIndex(p => p.AircraftTypeModel)
                .IsUnique();

            modelBuilder.Entity<Airport>()
                .HasIndex(a => a.ICAO)
                .IsUnique();

            modelBuilder.Entity<SimSyncState>()
                .ToTable("SimSyncStates")
                .HasKey(s => s.Id);

            modelBuilder.Entity<SimAirportQueueItem>()
                .ToTable("SimAirportQueue")
                .HasKey(q => q.Ident);

            modelBuilder.Entity<MarketState>()
                .ToTable("MarketStates")
                .HasKey(s => s.Id);

            modelBuilder.Entity<Pilot>()
                .Ignore(p => p.CompanyTier);

            modelBuilder.Entity<Pilot>()
                .Property(p => p.CareerPhase)
                .HasDefaultValue(CareerPhase.Phase1_FlightSchool);

            modelBuilder.Entity<Mission>()
                .Ignore(m => m.RequiredTier);

            modelBuilder.Entity<Mission>()
                .Property(m => m.RequiredPhase)
                .HasDefaultValue(CareerPhase.Phase1_FlightSchool);

            modelBuilder.Entity<Mission>()
                .Property(m => m.RequiredTouchAndGoes)
                .HasDefaultValue(0);

            modelBuilder.Entity<MarketListing>(entity =>
            {
                entity.HasOne(m => m.AircraftType)
                    .WithMany()
                    .HasForeignKey(m => m.AircraftTypeId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(m => m.IsSold);
                entity.HasIndex(m => m.IsPlayerOwned);
            });

            modelBuilder.Entity<AircraftDefect>(entity =>
            {
                entity.Ignore(d => d.OriginLabel);
                entity.Ignore(d => d.SeverityLabel);
                entity.HasIndex(d => new { d.PilotAircraftId, d.IsResolved });
            });

            base.OnModelCreating(modelBuilder);
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            RemoveDefectsOfDeletedAircraft();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, System.Threading.CancellationToken cancellationToken = default)
        {
            RemoveDefectsOfDeletedAircraft();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        /// <summary>
        /// B-45: AircraftDefects não tem chave estrangeira para PilotAircrafts. Quando um avião sai da frota
        /// (venda, descarte, perda total, venda pelo mercado), as panes dele saem na mesma transação.
        /// </summary>
        private void RemoveDefectsOfDeletedAircraft()
        {
            var deletedIds = ChangeTracker.Entries<PilotAircraft>()
                .Where(e => e.State == EntityState.Deleted)
                .Select(e => e.Entity.Id)
                .ToList();
            if (deletedIds.Count == 0) return;
            AircraftDefects.RemoveRange(AircraftDefects.Where(d => deletedIds.Contains(d.PilotAircraftId)));
        }

        /// <summary>
        /// Converte Ids de Airports/Runways gravados por SQL direto (32 hex sem hífen ou minúsculos) para o formato
        /// em que o EF Core grava e compara Guid no SQLite (maiúsculas com hífens). Sem isso, UPDATE/DELETE pelo EF
        /// afetam 0 linhas e lançam DbUpdateConcurrencyException (sincronização de aeroportos, 2026-12-01). Idempotente.
        /// </summary>
        internal static readonly string[] GuidIdNormalizationSql =
        {
            "UPDATE Airports SET Id = upper(substr(Id,1,8)||'-'||substr(Id,9,4)||'-'||substr(Id,13,4)||'-'||substr(Id,17,4)||'-'||substr(Id,21,12)) WHERE length(Id) = 32;",
            "UPDATE Airports SET Id = upper(Id) WHERE length(Id) = 36 AND Id <> upper(Id);",
            "UPDATE Runways SET Id = upper(substr(Id,1,8)||'-'||substr(Id,9,4)||'-'||substr(Id,13,4)||'-'||substr(Id,17,4)||'-'||substr(Id,21,12)) WHERE length(Id) = 32;",
            "UPDATE Runways SET Id = upper(Id) WHERE length(Id) = 36 AND Id <> upper(Id);"
        };

        public async Task EnsureSchemaUpdatedAsync()
        {
            var connection = Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync();
            }

            using var command = connection.CreateCommand();

            string[] migrationStatements = new[]
            {
                "ALTER TABLE Pilots ADD COLUMN CompanyTier INTEGER DEFAULT 1;",
                "ALTER TABLE Pilots ADD COLUMN PilotCategory INTEGER DEFAULT 1;",
                "UPDATE Pilots SET PilotCategory = CompanyTier WHERE CompanyTier IS NOT NULL AND (PilotCategory IS NULL OR PilotCategory = 1);",
                "ALTER TABLE Pilots ADD COLUMN HasPPLicense INTEGER DEFAULT 1;",
                "ALTER TABLE Pilots ADD COLUMN HasCPLicense INTEGER DEFAULT 0;",
                "ALTER TABLE Pilots ADD COLUMN HasIFRRating INTEGER DEFAULT 0;",
                "ALTER TABLE Pilots ADD COLUMN HasMultiEngineRating INTEGER DEFAULT 0;",
                "ALTER TABLE Pilots ADD COLUMN HasATPLicense INTEGER DEFAULT 0;",
                "ALTER TABLE Pilots ADD COLUMN HasCFIInstructor INTEGER DEFAULT 0;",

                "ALTER TABLE PilotAircrafts ADD COLUMN EngineTboRemainingHours REAL DEFAULT 1800;",
                "ALTER TABLE PilotAircrafts ADD COLUMN HoursUntilNext50hInspection REAL DEFAULT 50;",
                "ALTER TABLE PilotAircrafts ADD COLUMN HoursUntilNext100hInspection REAL DEFAULT 100;",
                "ALTER TABLE PilotAircrafts ADD COLUMN IsInterdicted INTEGER DEFAULT 0;",
                "ALTER TABLE PilotAircrafts ADD COLUMN InterdictionReason TEXT DEFAULT '';",
                "ALTER TABLE PilotAircrafts ADD COLUMN Configuration TEXT DEFAULT 'Passageiro';",
                "ALTER TABLE PilotAircrafts ADD COLUMN AvionicsCondition REAL DEFAULT 100.0;",
                "ALTER TABLE PilotAircrafts ADD COLUMN InsurancePlanId TEXT DEFAULT 'basic';",
                "ALTER TABLE PilotAircrafts ADD COLUMN YearOfManufacture INTEGER DEFAULT 0;",
                "ALTER TABLE PilotAircrafts ADD COLUMN HoursUntilNext500hInspection REAL DEFAULT 500.0;",
                "ALTER TABLE PilotAircrafts ADD COLUMN MagnetosCondition REAL DEFAULT 100.0;",
                "ALTER TABLE PilotAircrafts ADD COLUMN OilCondition REAL DEFAULT 100.0;",
                "ALTER TABLE PilotAircraft ADD COLUMN HoursUntilNext500hInspection REAL DEFAULT 500.0;",
                "ALTER TABLE PilotAircraft ADD COLUMN MagnetosCondition REAL DEFAULT 100.0;",
                "ALTER TABLE PilotAircraft ADD COLUMN OilCondition REAL DEFAULT 100.0;",

                "ALTER TABLE Missions ADD COLUMN RequiredTier INTEGER DEFAULT 1;",
                "ALTER TABLE Missions ADD COLUMN RequiredCategory INTEGER DEFAULT 1;",
                "UPDATE Missions SET RequiredCategory = RequiredTier WHERE RequiredTier IS NOT NULL AND (RequiredCategory IS NULL OR RequiredCategory = 1);",
                "ALTER TABLE Missions ADD COLUMN MissionCategoryType TEXT DEFAULT 'Instrucao';",

                // 7 Fases da Carreira por Nível de Experiência (FASES-1: 1→1, 2→2, 3→3, 4→5, 5→6)
                "ALTER TABLE Pilots ADD COLUMN CareerPhase INTEGER DEFAULT 1;",
                "UPDATE Pilots SET CareerPhase = CASE PilotCategory WHEN 1 THEN 1 WHEN 2 THEN 2 WHEN 3 THEN 3 WHEN 4 THEN 5 WHEN 5 THEN 6 ELSE 1 END WHERE PilotCategory IS NOT NULL AND (CareerPhase IS NULL OR CareerPhase = 1);",
                "ALTER TABLE Missions ADD COLUMN RequiredPhase INTEGER DEFAULT 1;",
                "UPDATE Missions SET RequiredPhase = CASE RequiredCategory WHEN 1 THEN 1 WHEN 2 THEN 2 WHEN 3 THEN 3 WHEN 4 THEN 5 WHEN 5 THEN 6 ELSE 1 END WHERE RequiredCategory IS NOT NULL AND (RequiredPhase IS NULL OR RequiredPhase = 1);",

                // Cenário MSFS 2024 e Divergências de ICAO
                "ALTER TABLE Airports ADD COLUMN IsInSimulator INTEGER DEFAULT 0;",
                "ALTER TABLE Airports ADD COLUMN MsfsIdent TEXT DEFAULT '';",
                "ALTER TABLE Airports ADD COLUMN ElevationFt INTEGER DEFAULT 0;",
                "CREATE INDEX IF NOT EXISTS IX_Airports_IsInSimulator ON Airports(IsInSimulator);",
                "CREATE INDEX IF NOT EXISTS IX_Airports_MsfsIdent ON Airports(MsfsIdent);",

                // Sinais de Estrutura e Tier por Movimento (TIER-A)
                "ALTER TABLE Airports ADD COLUMN IlsEnds INTEGER DEFAULT 0;",
                "ALTER TABLE Airports ADD COLUMN Approaches INTEGER DEFAULT 0;",
                "ALTER TABLE Airports ADD COLUMN Gates INTEGER DEFAULT 0;",
                "ALTER TABLE Airports ADD COLUMN CargoParking INTEGER DEFAULT 0;",
                "ALTER TABLE Airports ADD COLUMN HasTower INTEGER DEFAULT 0;",
                "ALTER TABLE Airports ADD COLUMN LongestRunwayFt INTEGER DEFAULT 0;",
                "ALTER TABLE Airports ADD COLUMN LongestRunwayPaved INTEGER DEFAULT 0;",
                "ALTER TABLE Airports ADD COLUMN TierScore INTEGER DEFAULT 0;",
                "ALTER TABLE Airports ADD COLUMN IsMilitary INTEGER DEFAULT 0;",
                "ALTER TABLE Airports ADD COLUMN CsvType TEXT DEFAULT NULL;",
                "ALTER TABLE Airports ADD COLUMN ScheduledService INTEGER DEFAULT 0;",
                "ALTER TABLE Airports ADD COLUMN TierRulesVersion INTEGER DEFAULT 0;",
                "ALTER TABLE Missions ADD COLUMN OriginMsfsIdent TEXT DEFAULT '';",
                "ALTER TABLE Missions ADD COLUMN DestinationMsfsIdent TEXT DEFAULT '';",
                "ALTER TABLE Missions ADD COLUMN SubId TEXT DEFAULT NULL;",
                "ALTER TABLE Missions ADD COLUMN RequiredTouchAndGoes INTEGER DEFAULT 0;",
                "ALTER TABLE Missions ADD COLUMN OverflyWaypoints TEXT DEFAULT NULL;",
                "ALTER TABLE Missions ADD COLUMN ContractData TEXT DEFAULT NULL;",
                "ALTER TABLE Missions ADD COLUMN CargoKind TEXT DEFAULT NULL;",
                "ALTER TABLE Missions ADD COLUMN CargoName TEXT DEFAULT NULL;",
                "ALTER TABLE Missions ADD COLUMN ProgressData TEXT NULL;",
                "ALTER TABLE Missions ADD COLUMN OriginalOriginICAO TEXT NULL;",
                "ALTER TABLE Missions ADD COLUMN OriginalDistanceNM REAL NULL;",
                "ALTER TABLE Missions ADD COLUMN OriginalExperienceGain INTEGER NULL;",
                "ALTER TABLE Missions ADD COLUMN RouteOrder INTEGER NULL;",

                // Normalização de Dados Aeronáuticos e Correção de Bases Existentes
                "UPDATE Airports SET Country = 'BR' WHERE (ICAO LIKE 'SB%' OR ICAO LIKE 'SS%' OR ICAO LIKE 'SW%' OR ICAO LIKE 'SD%' OR ICAO LIKE 'SJ%' OR ICAO LIKE 'SN%' OR ICAO LIKE 'SI%') AND (Country IN ('SB','SS','SW','SJ','SD','SI','SN') OR Country = '' OR Country IS NULL);",
                "UPDATE Airports SET City = 'Ribeirão Branco', Country = 'BR' WHERE ICAO = 'SBWM' AND (City IS NULL OR City = '' OR City = 'SB');",
                "UPDATE Airports SET City = TRIM(SUBSTR(Name, 14)) WHERE (City IS NULL OR City = '' OR City IN ('SB','SS','SW','SJ','SD','SI','SN')) AND Name LIKE 'Aeroporto de %' AND length(Name) > 13;",
                "UPDATE Airports SET City = TRIM(SUBSTR(Name, 13)) WHERE (City IS NULL OR City = '' OR City IN ('SB','SS','SW','SJ','SD','SI','SN')) AND (Name LIKE 'Aeródromo de %' OR Name LIKE 'Aerodromo de %') AND length(Name) > 12;",
                "UPDATE Airports SET City = TRIM(SUBSTR(Name, 24)) WHERE (City IS NULL OR City = '' OR City IN ('SB','SS','SW','SJ','SD','SI','SN')) AND Name LIKE 'Aeroporto Municipal de %' AND length(Name) > 23;",

                // Mercado Vivo (MarketListing)
                @"CREATE TABLE IF NOT EXISTS MarketListings (
                    Id TEXT PRIMARY KEY,
                    AircraftTypeId TEXT NOT NULL,
                    Prefix TEXT NOT NULL,
                    EngineCondition REAL NOT NULL,
                    TiresCondition REAL NOT NULL,
                    AirframeCondition REAL NOT NULL,
                    AvionicsCondition REAL NOT NULL,
                    AirframeHours REAL NOT NULL,
                    YearOfManufacture INTEGER NOT NULL,
                    TboHours REAL NOT NULL,
                    TsmoHours REAL NOT NULL,
                    StructuralIncidentHistory TEXT NOT NULL,
                    FuelAmount REAL NOT NULL,
                    BaseMarketValue REAL NOT NULL,
                    AskingPrice REAL NOT NULL,
                    OriginalAskingPrice REAL NOT NULL,
                    PriceDropsCount INTEGER NOT NULL,
                    ListedAtUtc TEXT NOT NULL,
                    LastPriceDropAtUtc TEXT NULL,
                    IsSold INTEGER NOT NULL,
                    SoldAtUtc TEXT NULL,
                    IsPlayerOwned INTEGER NOT NULL,
                    PlayerAircraftId TEXT NULL,
                    PilotId TEXT NULL,
                    CategoryBadge TEXT NOT NULL,
                    FOREIGN KEY (AircraftTypeId) REFERENCES AircraftTypes(Id)
                );",
                "CREATE INDEX IF NOT EXISTS IX_MarketListings_IsSold ON MarketListings(IsSold);",
                "CREATE INDEX IF NOT EXISTS IX_MarketListings_IsPlayerOwned ON MarketListings(IsPlayerOwned);",
                "ALTER TABLE MarketListings ADD COLUMN LocationICAO TEXT NULL;",

                // Barras de saúde por componente (motor, óleo, ignição/seção quente, elétrico, trem, pneus, freios, célula)
                @"CREATE TABLE IF NOT EXISTS AircraftComponents (
                    Id TEXT NOT NULL CONSTRAINT PK_AircraftComponents PRIMARY KEY,
                    PilotAircraftId TEXT NOT NULL,
                    Kind INTEGER NOT NULL,
                    Health REAL NOT NULL,
                    HoursSinceOverhaul REAL NOT NULL,
                    CyclesSinceOverhaul INTEGER NOT NULL,
                    LastInspectionAirframeHours REAL NOT NULL,
                    InspectionPrecision REAL NOT NULL,
                    InspectionBias REAL NOT NULL,
                    LastShopServiceAtUtc TEXT NULL,
                    LastShopServiceAirframeHours REAL NULL,
                    LastShopServiceAirframeCycles INTEGER NULL,
                    CONSTRAINT FK_AircraftComponents_PilotAircrafts_PilotAircraftId FOREIGN KEY (PilotAircraftId) REFERENCES PilotAircrafts (Id) ON DELETE CASCADE
                );",
                "CREATE UNIQUE INDEX IF NOT EXISTS IX_AircraftComponents_PilotAircraftId_Kind ON AircraftComponents(PilotAircraftId, Kind);",
                // Panes persistentes (addon + nativas do simulador)
                @"CREATE TABLE IF NOT EXISTS AircraftDefects (
                    Id TEXT NOT NULL PRIMARY KEY,
                    PilotAircraftId TEXT NOT NULL,
                    Code TEXT NOT NULL,
                    Origin INTEGER NOT NULL,
                    Title TEXT NOT NULL,
                    Description TEXT NOT NULL,
                    Cause TEXT NOT NULL,
                    FlightPhase TEXT NOT NULL,
                    IsGrounding INTEGER NOT NULL,
                    RepairCost REAL NOT NULL,
                    Parameter REAL NOT NULL,
                    EngineIndex INTEGER NOT NULL DEFAULT 0,
                    DetectedAtUtc TEXT NOT NULL,
                    IsResolved INTEGER NOT NULL,
                    ResolvedAtUtc TEXT NULL
                );",
                "CREATE INDEX IF NOT EXISTS IX_AircraftDefects_PilotAircraftId_IsResolved ON AircraftDefects(PilotAircraftId, IsResolved);",
                "ALTER TABLE AircraftDefects ADD COLUMN EngineIndex INTEGER NOT NULL DEFAULT 0;",

                // Catálogo de limites de aeronaves
                @"CREATE TABLE IF NOT EXISTS AircraftLimitProfiles (
                    Id TEXT NOT NULL PRIMARY KEY,
                    AircraftTypeModel TEXT NOT NULL,
                    Class TEXT NOT NULL,
                    DataVersion INTEGER NOT NULL,
                    SimMatchJson TEXT NOT NULL
                );",
                "CREATE UNIQUE INDEX IF NOT EXISTS IX_AircraftLimitProfiles_AircraftTypeModel ON AircraftLimitProfiles(AircraftTypeModel);",
                @"CREATE TABLE IF NOT EXISTS AircraftLimits (
                    Id TEXT NOT NULL PRIMARY KEY,
                    ProfileId TEXT NOT NULL,
                    Key TEXT NOT NULL,
                    Value REAL NOT NULL,
                    Unit TEXT NOT NULL,
                    Source INTEGER NOT NULL,
                    Reference TEXT NOT NULL,
                    Notes TEXT NULL,
                    CONSTRAINT FK_AircraftLimits_AircraftLimitProfiles_ProfileId FOREIGN KEY (ProfileId) REFERENCES AircraftLimitProfiles (Id) ON DELETE CASCADE
                );",
                "CREATE INDEX IF NOT EXISTS IX_AircraftLimits_ProfileId ON AircraftLimits(ProfileId);",

                // Características (features), contagem de motores e Peças com saúde oculta (F2.1)
                "ALTER TABLE AircraftLimitProfiles ADD COLUMN FeaturesJson TEXT DEFAULT '[]';",
                "ALTER TABLE AircraftLimitProfiles ADD COLUMN EngineCount INTEGER NOT NULL DEFAULT 1;",
                "ALTER TABLE AircraftParts ADD COLUMN EngineIndex INTEGER NOT NULL DEFAULT 0;",
                @"CREATE TABLE IF NOT EXISTS AircraftParts (
                    Id TEXT NOT NULL PRIMARY KEY,
                    PilotAircraftId TEXT NOT NULL,
                    PartId TEXT NOT NULL,
                    EngineIndex INTEGER NOT NULL DEFAULT 0,
                    Health REAL NOT NULL,
                    HoursSinceReplacement REAL NOT NULL,
                    CyclesSinceReplacement INTEGER NOT NULL,
                    LastReplacedAtUtc TEXT NOT NULL,
                    LastReplacedAirframeHours REAL NOT NULL,
                    Flag INTEGER NOT NULL,
                    FlaggedBy INTEGER NOT NULL,
                    FlaggedAtUtc TEXT NULL,
                    IsBroken INTEGER NOT NULL,
                    BrokenAtUtc TEXT NULL,
                    LastShopServiceAtUtc TEXT NULL,
                    LastShopServiceAirframeHours REAL NULL,
                    LastShopServiceCycles INTEGER NULL,
                    FlaggedAirframeHours REAL NULL,
                    KnownHealth REAL NULL,
                    KnownAtAirframeHours REAL NULL,
                    FoundRedAtAnnualAirframeHours REAL NULL,
                    CONSTRAINT FK_AircraftParts_PilotAircrafts_PilotAircraftId FOREIGN KEY (PilotAircraftId) REFERENCES PilotAircrafts (Id) ON DELETE CASCADE
                );",
                "DROP INDEX IF EXISTS IX_AircraftParts_PilotAircraftId_PartId;",
                "CREATE UNIQUE INDEX IF NOT EXISTS IX_AircraftParts_PilotAircraftId_PartId_EngineIndex ON AircraftParts(PilotAircraftId, PartId, EngineIndex);",

                // Migração de peças e rastreamento de serviço de oficina (F2.3)
                "ALTER TABLE PilotAircrafts ADD COLUMN PartsMigratedAtUtc TEXT NULL;",
                "ALTER TABLE AircraftComponents ADD COLUMN LastShopServiceAtUtc TEXT NULL;",
                "ALTER TABLE AircraftComponents ADD COLUMN LastShopServiceAirframeHours REAL NULL;",
                "ALTER TABLE AircraftComponents ADD COLUMN LastShopServiceAirframeCycles INTEGER NULL;",
                "ALTER TABLE AircraftParts ADD COLUMN LastShopServiceAtUtc TEXT NULL;",
                "ALTER TABLE AircraftParts ADD COLUMN LastShopServiceAirframeHours REAL NULL;",
                "ALTER TABLE AircraftParts ADD COLUMN LastShopServiceCycles INTEGER NULL;",
                "ALTER TABLE AircraftParts ADD COLUMN FlaggedAirframeHours REAL NULL;",
                "ALTER TABLE AircraftParts ADD COLUMN KnownHealth REAL NULL;",
                "ALTER TABLE AircraftParts ADD COLUMN KnownAtAirframeHours REAL NULL;",
                "ALTER TABLE AircraftParts ADD COLUMN FoundRedAtAnnualAirframeHours REAL NULL;",

                // Compressão de tempo ÷ 4: limites regulatórios de inspeção e TBO para carreiras existentes (CALIBRA-F4)
                "UPDATE PilotAircrafts SET HoursUntilNext50hInspection = 12.0 WHERE HoursUntilNext50hInspection > 12.0;",
                "UPDATE PilotAircrafts SET HoursUntilNext100hInspection = 25.0 WHERE HoursUntilNext100hInspection > 25.0;",
                "UPDATE PilotAircrafts SET HoursUntilNext500hInspection = 125.0 WHERE HoursUntilNext500hInspection > 125.0;",
                "UPDATE PilotAircrafts SET EngineTboRemainingHours = 900.0 WHERE EngineTboRemainingHours > 900.0 AND (EXISTS (SELECT 1 FROM AircraftComponents ac WHERE ac.PilotAircraftId = PilotAircrafts.Id AND ac.Kind = 3) OR EXISTS (SELECT 1 FROM AircraftTypes at WHERE at.Id = PilotAircrafts.AircraftTypeId AND (at.FuelType LIKE '%JET%' OR at.Type LIKE '%Turboprop%' OR at.Type LIKE '%Jet%')));",
                "UPDATE PilotAircrafts SET EngineTboRemainingHours = 500.0 WHERE EngineTboRemainingHours > 500.0 AND NOT (EXISTS (SELECT 1 FROM AircraftComponents ac WHERE ac.PilotAircraftId = PilotAircrafts.Id AND ac.Kind = 3) OR EXISTS (SELECT 1 FROM AircraftTypes at WHERE at.Id = PilotAircrafts.AircraftTypeId AND (at.FuelType LIKE '%JET%' OR at.Type LIKE '%Turboprop%' OR at.Type LIKE '%Jet%')));",

                // Relógio de carreira por piloto (CALENDARIO-JOGO)
                "ALTER TABLE Pilots ADD COLUMN CareerClockUtc TEXT NULL;",
                "UPDATE Pilots SET CareerClockUtc = datetime('now') WHERE CareerClockUtc IS NULL OR CareerClockUtc = '';",

                // Cabine conversível por tipo de aeronave (CABINE)
                "ALTER TABLE AircraftTypes ADD COLUMN HasConvertibleCabin INTEGER NOT NULL DEFAULT 0;",

                // Sincronização de Aeroportos com o Simulador (AIRSIM-1)
                "ALTER TABLE Airports ADD COLUMN Source TEXT DEFAULT '';",
                "ALTER TABLE Airports ADD COLUMN SimRegion TEXT DEFAULT NULL;",
                "ALTER TABLE Airports ADD COLUMN SimFingerprint TEXT DEFAULT NULL;",
                "ALTER TABLE Airports ADD COLUMN SimCheckedUtc TEXT DEFAULT NULL;",
                @"CREATE TABLE IF NOT EXISTS SimSyncStates (
                    Id INTEGER PRIMARY KEY,
                    SimVersion TEXT NOT NULL DEFAULT '',
                    ListDigest TEXT NOT NULL DEFAULT '',
                    LastListUtc TEXT NULL,
                    ListCount INTEGER NOT NULL DEFAULT 0
                );",
                @"CREATE TABLE IF NOT EXISTS SimAirportQueue (
                    Ident TEXT PRIMARY KEY,
                    Region TEXT NOT NULL DEFAULT '',
                    Latitude REAL NOT NULL DEFAULT 0,
                    Longitude REAL NOT NULL DEFAULT 0,
                    AltitudeM REAL NOT NULL DEFAULT 0,
                    Fingerprint TEXT NOT NULL DEFAULT '',
                    Priority INTEGER NOT NULL DEFAULT 0,
                    Attempts INTEGER NOT NULL DEFAULT 0,
                    EnqueuedUtc TEXT NOT NULL
                );",
                @"CREATE TABLE IF NOT EXISTS MarketStates (
                    Id INTEGER PRIMARY KEY,
                    LastTickUtc TEXT NULL
                );",
                "ALTER TABLE MarketStates ADD COLUMN RulesVersion INTEGER NOT NULL DEFAULT 0;",
                // B-45: panes de aviões vendidos ou descartados antes da limpeza em SaveChanges
                "DELETE FROM AircraftDefects WHERE upper(PilotAircraftId) NOT IN (SELECT upper(Id) FROM PilotAircrafts);",

                // Seguro sem lucro na perda total e histórico de acidentes (SEGURO-FRAUDE)
                "ALTER TABLE PilotAircrafts ADD COLUMN PurchasePricePaid REAL NULL;",
                "UPDATE PilotAircrafts SET PurchasePricePaid = COALESCE((SELECT t.Amount FROM FinancialTransactions t WHERE upper(t.PilotId)=upper(PilotAircrafts.PilotId) AND t.Category='Aeronave' AND t.Type=1 AND abs(julianday(t.Date)-julianday(PilotAircrafts.PurchaseDate))*86400 < 5 LIMIT 1), 0) WHERE PurchasePricePaid IS NULL;",
                "ALTER TABLE PilotAircrafts ADD COLUMN LossHullValue REAL NULL;",
                "ALTER TABLE PilotAircrafts ADD COLUMN LossPriorAccidents INTEGER NULL;",
                "ALTER TABLE Flights ADD COLUMN IsTotalLoss INTEGER NULL;",
                "UPDATE Flights SET IsTotalLoss = CASE WHEN Revenue = 0 AND XP = 0 THEN 1 ELSE 0 END WHERE IsTotalLoss IS NULL;"
            };

            foreach (var stmt in migrationStatements.Concat(GuidIdNormalizationSql))
            {
                try
                {
                    command.CommandText = stmt;
                    await command.ExecuteNonQueryAsync();
                }
                catch
                {
                    // Coluna já existente (ignorar)
                }
            }

            // Higienização e extração inteligente de municípios via AviationDataNormalizer para aeroportos com City vazio
            try
            {
                using var selectCmd = connection.CreateCommand();
                selectCmd.CommandText = "SELECT Id, Name, ICAO, Country FROM Airports WHERE City IS NULL OR City = '' OR City IN ('SB','SS','SW','SJ','SD','SI','SN');";

                var pendingUpdates = new System.Collections.Generic.List<(string Id, string City, string Country)>();
                using (var reader = await selectCmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        var id = reader.GetString(0);
                        var name = reader.IsDBNull(1) ? "" : reader.GetString(1);
                        var icao = reader.IsDBNull(2) ? "" : reader.GetString(2);
                        var country = reader.IsDBNull(3) ? "" : reader.GetString(3);

                        if (FlightCareer.Infrastructure.Services.AviationDataNormalizer.TryExtractCityFromName(name, out var extractedCity))
                        {
                            var resolvedCountry = FlightCareer.Infrastructure.Services.AviationDataNormalizer.ResolveCountryFromIcao(icao, country);
                            pendingUpdates.Add((id, extractedCity, resolvedCountry));
                        }
                    }
                }

                if (pendingUpdates.Count > 0)
                {
                    using var updateCmd = connection.CreateCommand();
                    using var trans = connection.BeginTransaction();
                    updateCmd.Transaction = trans;
                    updateCmd.CommandText = "UPDATE Airports SET City = @city, Country = @country WHERE Id = @id;";
                    var pCity = updateCmd.CreateParameter(); pCity.ParameterName = "@city"; updateCmd.Parameters.Add(pCity);
                    var pCountry = updateCmd.CreateParameter(); pCountry.ParameterName = "@country"; updateCmd.Parameters.Add(pCountry);
                    var pId = updateCmd.CreateParameter(); pId.ParameterName = "@id"; updateCmd.Parameters.Add(pId);

                    foreach (var (id, city, country) in pendingUpdates)
                    {
                        pCity.Value = city;
                        pCountry.Value = country;
                        pId.Value = id;
                        await updateCmd.ExecuteNonQueryAsync();
                    }
                    await trans.CommitAsync();
                }
            }
            catch
            {
                // Ignorar em caso de primeira inicialização antes da criação da tabela Airports
            }
        }
    }
}
