using System;
using System.Windows;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using FlightCareer.Application.Interfaces;
using FlightCareer.Application.Services;
using FlightCareer.Infrastructure.Persistence;
using FlightCareer.Infrastructure.Repositories;
using FlightCareer.Infrastructure.Services;
using FlightCareer.Domain.Repositories;
using FlightCareer.Domain.Services;
using FlightCareer.UI.ViewModels;
using FlightCareer.UI.Views;
using FlightCareer.UI.Services;

namespace FlightCareer.UI
{
    public partial class App : System.Windows.Application
    {
        public IServiceProvider ServiceProvider { get; private set; } = null!;

        public App()
        {
            // Forçar cultura en-US (moeda genérica $) ANTES de qualquer código assíncrono.
            // Definida dentro do async OnStartup, a cultura ficava presa ao contexto assíncrono do método
            // e o thread da UI voltava à cultura do Windows (pt-BR → "R$ 1.200") depois do primeiro await.
            var culture = new System.Globalization.CultureInfo("en-US");
            System.Threading.Thread.CurrentThread.CurrentCulture = culture;
            System.Threading.Thread.CurrentThread.CurrentUICulture = culture;
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
            System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(
                System.Windows.Markup.XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
        }

        protected override async void OnStartup(StartupEventArgs e)
        {

            // Tratamento global de erros para capturar o 0xc000041d
            DispatcherUnhandledException += (s, args) =>
            {
                AppErrorLog.Write("DispatcherUnhandledException", args.Exception);
                Views.AppMessageBox.Show($"Erro de UI não tratado:\n\n{args.Exception.Message}\n\n{args.Exception.StackTrace}", "Erro Crítico", MessageBoxButton.OK, MessageBoxImage.Error);
                args.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                var ex = (Exception)args.ExceptionObject;
                AppErrorLog.Write("UnhandledException", ex);
                Views.AppMessageBox.Show($"Erro de Domínio não tratado:\n\n{ex.Message}", "Erro Fatal", MessageBoxButton.OK, MessageBoxImage.Error);
            };

            // Inicializar GMap.NET
            GMap.NET.GMaps.Instance.Mode = GMap.NET.AccessMode.ServerAndCache;

            var serviceCollection = new ServiceCollection();
            ConfigureServices(serviceCollection);

            ServiceProvider = serviceCollection.BuildServiceProvider();
            ServiceProvider.GetRequiredService<SensorFrameReader>();

            // 1. Mostrar Splash
            var splash = new SplashWindow();
            splash.Show();

            try
            {
                // 2. Inicializar Banco e Carregar CSVs
                using (var scope = ServiceProvider.CreateScope())
                {
                    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    await dbContext.Database.EnsureCreatedAsync();

                    await dbContext.EnsureSchemaUpdatedAsync();

                    // Catálogo fixo de limites por aeronave (F2.0): roda em toda inicialização, para bancos
                    // existentes receberem os perfis e para dataVersion maior atualizar os limites.
                    try
                    {
                        var applied = await new FlightCareer.Infrastructure.Services.AircraftLimitSeeder(dbContext).SeedLimitsAsync();
                        System.Diagnostics.Debug.WriteLine($"[Limites] Perfis de limites aplicados: {applied}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Limites] Falha ao semear o catálogo de limites: {ex.Message}");
                    }

                    // Barras de saúde por componente: cria/migra os componentes das aeronaves do hangar
                    try
                    {
                        var provisioner = scope.ServiceProvider.GetRequiredService<FlightCareer.Infrastructure.Services.AircraftComponentProvisioner>();
                        await provisioner.EnsureComponentsAsync(dbContext);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Componentes] Falha ao provisionar componentes: {ex.Message}");
                    }

                    // Peças individuais com saúde oculta (F2.1): cria as peças faltantes para as aeronaves do hangar
                    try
                    {
                        var partsProvisioner = scope.ServiceProvider.GetRequiredService<FlightCareer.Infrastructure.Services.AircraftPartProvisioner>();
                        await partsProvisioner.EnsurePartsAsync(dbContext);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Peças] Falha ao provisionar peças: {ex.Message}");
                    }

                    // Migração de peças para aeronaves existentes do hangar (F2.3)
                    try
                    {
                        var migrationService = scope.ServiceProvider.GetRequiredService<FlightCareer.Infrastructure.Services.PartMigrationService>();
                        await migrationService.MigrateAllPendingAsync(dbContext);
                        int usageRepaired = await migrationService.RepairInflatedUsageAsync(dbContext);
                        System.Diagnostics.Debug.WriteLine($"[Peças] Horas/pousos inflados corrigidos: {usageRepaired}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Peças] Falha ao migrar peças de aeronaves: {ex.Message}");
                    }

                    var seeder = scope.ServiceProvider.GetRequiredService<IDataSeeder>();
                    await seeder.EnsureReadyAsync((status, progress) =>
                    {
                        Dispatcher.Invoke(() =>
                        {
                            splash.StatusLabel.Text = status;
                            splash.ProgressBar.Value = progress * 100;
                        });
                    });

                    // Bancos existentes: dados das aeronaves corrigidos no CSV (passageiros, tanque, carga, consumo, combustível)
                    await seeder.SyncAircraftSpecsAsync();

                    // Sincronização automática com cenários do MSFS 2024 (Little Navmap DB)
                    var msfsSync = scope.ServiceProvider.GetRequiredService<IMsfsScenerySyncService>();
                    if (await msfsSync.NeedsSyncAsync())
                    {
                        await msfsSync.SyncAirportsAsync((status, progress) =>
                        {
                            Dispatcher.Invoke(() =>
                            {
                                splash.StatusLabel.Text = status;
                                splash.ProgressBar.Value = progress * 100;
                            });
                        });
                    }

                    // Nomes de aeroportos com acentos quebrados (depois da sincronização, que traz nomes novos)
                    try
                    {
                        int repaired = await seeder.RepairAirportTextAsync();
                        System.Diagnostics.Debug.WriteLine($"[Aeroportos] Nomes com acentos corrigidos: {repaired}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Aeroportos] Falha ao corrigir acentos: {ex.Message}");
                    }

                    // Contratos fechados (vfr_triangle / round_trip) devolvidos ao quadro com origem trocada (MISSAO-ORIGEM)
                    try
                    {
                        var contextFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
                        int repairedMissions = await new FlightCareer.Infrastructure.Services.MissionOriginRepair(contextFactory).RepairAsync();
                        System.Diagnostics.Debug.WriteLine($"[Missoes] Contratos com origem reparada: {repairedMissions}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Missoes] Falha ao reparar origem de contratos: {ex.Message}");
                    }
                }

                // 3. Fechar Splash e abrir Login
                var loginWindow = ServiceProvider.GetRequiredService<LoginWindow>();
                MainWindow = loginWindow;
                splash.Close();
                loginWindow.Show();

                // Cartão de objetivo (OBJ-CARD-1): inicializar serviço para ativar timer e atalho global
                ServiceProvider.GetRequiredService<Services.ObjectiveCardService>();
                ServiceProvider.GetRequiredService<Services.SimAirportImporter>();
            }
            catch (Exception ex)
            {
                Views.AppMessageBox.Show($"Erro fatal durante a inicialização:\n\n{ex.Message}\n\n{ex.StackTrace}", "Erro de Inicialização", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
            }

            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // Fecha a ligação com o simulador e o timer de reconexão, senão o processo continua vivo
            try
            {
                (ServiceProvider as IServiceProvider)?.GetService<SimConnectService>()?.Shutdown();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[App] Falha ao encerrar o SimConnect: {ex.Message}");
            }
            base.OnExit(e);
        }

        private void ConfigureServices(IServiceCollection services)
        {
            services.AddDbContextFactory<AppDbContext>(options =>
            {
                string dbPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "flightcareer.db");
                if (!System.IO.File.Exists(dbPath) && System.IO.File.Exists("flightcareer.db"))
                {
                    dbPath = System.IO.Path.GetFullPath("flightcareer.db");
                }
                options.UseSqlite($"Data Source={dbPath}");
            });

            // Registrar AppDbContext transient a partir da fábrica para compatibilidade de DI direta
            services.AddTransient<AppDbContext>(sp => sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());
            services.AddTransient<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

            services.AddSingleton<IPilotRepository, PilotRepository>();
            services.AddSingleton<IDataSeeder, DataSeeder>();
            services.AddSingleton<IHubDataService, HubDataService>();
            services.AddSingleton<IPlacesDataService, PlacesDataService>();
            services.AddSingleton<IMsfsScenerySyncService, MsfsScenerySyncService>();
            services.AddSingleton<SimAirportSyncStore>();
            services.AddSingleton<Services.SimAirportImporter>();
            services.AddSingleton<IMissionGenerator, MissionGenerator>();
            services.AddSingleton<IMarketSimulationService, MarketSimulationService>();
            services.AddSingleton<FlightService>();
            services.AddSingleton(_ => FlightCareer.Domain.Components.ComponentCatalog.LoadDefault());
            services.AddSingleton<FlightCareer.Infrastructure.Services.AircraftComponentProvisioner>(sp =>
                new FlightCareer.Infrastructure.Services.AircraftComponentProvisioner(sp.GetRequiredService<FlightCareer.Domain.Components.ComponentCatalog>()));
            services.AddSingleton(_ => FlightCareer.Domain.Parts.PartCatalog.LoadDefault());
            services.AddSingleton(_ => FlightCareer.Domain.Parts.WearRuleCatalog.LoadDefault());
            services.AddSingleton(_ => new FlightCareer.Infrastructure.Services.AircraftLimitCatalogLoader().CreateResolver());
            services.AddSingleton<FlightCareer.Infrastructure.Services.PartMigrationService>(sp =>
                new FlightCareer.Infrastructure.Services.PartMigrationService(sp.GetRequiredService<FlightCareer.Domain.Parts.PartCatalog>(),
                    componentCatalog: sp.GetRequiredService<FlightCareer.Domain.Components.ComponentCatalog>()));
            services.AddSingleton<FlightCareer.Infrastructure.Services.AircraftPartProvisioner>(sp =>
                new FlightCareer.Infrastructure.Services.AircraftPartProvisioner(sp.GetRequiredService<FlightCareer.Domain.Parts.PartCatalog>()));

            services.AddSingleton<SimConnectService>();
            services.AddSingleton<SensorFrameReader>();
            services.AddSingleton<ContextSnapshotReader>();
            services.AddSingleton<SensorRecorder>();
            services.AddSingleton<ISimConnectService>(sp => sp.GetRequiredService<SimConnectService>());
            services.AddSingleton<Services.FlightMonitor>(sp => new Services.FlightMonitor(
                sp.GetRequiredService<SimConnectService>(),
                sp.GetRequiredService<FlightService>(),
                sp.GetRequiredService<IDbContextFactory<AppDbContext>>(),
                sp.GetRequiredService<FlightCareer.Domain.Components.ComponentCatalog>(),
                sp.GetRequiredService<SensorFrameReader>(),
                sp.GetRequiredService<FlightCareer.Domain.Parts.PartCatalog>(),
                sp.GetRequiredService<FlightCareer.Domain.Parts.WearRuleCatalog>(),
                sp.GetRequiredService<FlightCareer.Domain.Limits.AircraftLimitResolver>()));
            services.AddSingleton<MetarService>(sp => new MetarService(
                sp.GetRequiredService<IDbContextFactory<AppDbContext>>()));

            services.AddSingleton<LoginViewModel>();
            services.AddSingleton<LoginWindow>(s => new LoginWindow
            {
                DataContext = s.GetRequiredService<LoginViewModel>()
            });

            services.AddTransient<CreatePilotViewModel>();
            services.AddTransient<CreatePilotWindow>(s => new CreatePilotWindow
            {
                DataContext = s.GetRequiredService<CreatePilotViewModel>()
            });

            services.AddSingleton<MarketViewModel>();
            services.AddSingleton<HangarViewModel>();
            services.AddSingleton<FlightLogsViewModel>();
            services.AddSingleton<DebugViewModel>(s => new DebugViewModel(
                s.GetRequiredService<SimConnectService>(),
                s.GetRequiredService<AppDbContext>(),
                s));
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<MainWindow>(s => new MainWindow
            {
                DataContext = s.GetRequiredService<MainViewModel>()
            });

            services.AddTransient<DebugWindow>(s => new DebugWindow
            {
                DataContext = s.GetRequiredService<DebugViewModel>()
            });

            services.AddSingleton<Services.HudPresence>();
            services.AddSingleton<Services.AlertOverlayService>();
            services.AddSingleton<Services.ObjectiveCardService>();
            services.AddSingleton<DebugOverlayViewModel>();
            services.AddTransient<DebugOverlayWindow>(s => new DebugOverlayWindow
            {
                DataContext = s.GetRequiredService<DebugOverlayViewModel>()
            });
        }
    }
}

