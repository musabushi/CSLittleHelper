using CSLittleHelper.Services;
using Krypton.Toolkit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Serilog;
using Serilog.Events;

namespace CSLittleHelper;

internal static class Program
{
    private static IServiceProvider? _services;

    [STAThread]
    private static void Main()
    {
        Directory.CreateDirectory(AppPaths.LogDirectory);

        // Initialize Serilog
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Console()
            .WriteTo.File(Path.Combine(AppPaths.LogDirectory, "cslh-.txt"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7)
            .CreateLogger();

        try
        {
            Log.Information("Starting CS Little Helper");

            // Build dependency injection container
            _services = BuildServiceProvider();
            Log.Information("DI container built");

            // Apply the saved palette before any control is constructed.
            var settings = AppSettings.Load();
            Theme.SetMode(settings.ThemeMode);
            Log.Information("Theme set to {Theme}", Theme.Mode);

            ApplicationConfiguration.Initialize();
            // Use SparkleBlue as base palette
            var manager = new KryptonManager();
            manager.GlobalPaletteMode = PaletteMode.SparkleBlue;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Handle unhandled exceptions
            Application.ThreadException += (s, e) => {
                Log.Fatal(e.Exception, "Unhandled thread exception");
                Environment.Exit(1);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => {
                Log.Fatal(e.ExceptionObject as Exception, "Unhandled app domain exception");
                Environment.Exit(1);
            };

            Log.Information("Creating MainForm");
            // Resolve MainForm through DI so constructor-injected services are available
            var form = _services.GetRequiredService<MainForm>();
            Log.Information("MainForm created");
            form.FormClosed += (s, e) => Log.Information("FormClosed: {CloseReason}", e.CloseReason);
            form.Load += (s, e) => Log.Information("Form Load event fired");
            form.Shown += (s, e) => Log.Information("Form Shown event fired");
            form.FormClosing += (s, e) => Log.Information("FormClosing: {CloseReason}", e.CloseReason);
            form.Disposed += (s, e) => Log.Information("Form Disposed");
            form.VisibleChanged += (s, e) => Log.Information("VisibleChanged: {Visible}", form.Visible);
            form.HandleCreated += (s, e) => Log.Information("HandleCreated");
            form.HandleDestroyed += (s, e) => Log.Information("HandleDestroyed");
            Log.Information("Calling Application.Run");
            Application.Run(form);
            Log.Information("Application.Run returned - application should exit now");
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Application terminated unexpectedly");
            Environment.Exit(1);
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    private static IServiceProvider BuildServiceProvider()
    {
        var services = new ServiceCollection();

        // --- Services ---
        // AuditService writes account change records to a file-based audit log.
        services.AddSingleton<AuditService>();

        // ServiceNow settings from %LOCALAPPDATA%\CSLittleHelper\settings.json
        services.AddSingleton<ServiceNowSettings>(sp =>
        {
            var appSettings = AppSettings.Load();
            return appSettings.ServiceNow;
        });

        // ServiceNow REST client (SSO via Windows Integrated Authentication).
        services.AddHttpClient<IServiceNowClient, ServiceNowClient>()
            .ConfigurePrimaryHttpMessageHandler(sp =>
            {
                var settings = sp.GetRequiredService<ServiceNowSettings>();
                return new HttpClientHandler
                {
                    // Use the current Windows identity for ServiceNow SSO when enabled.
                    UseDefaultCredentials = settings.UseSso,
                    PreAuthenticate = true,
                };
            });

        // Business wrapper: creates tickets and audits every attempt.
        services.AddTransient<IIncidentService, IncidentService>();

        // Holds the admin sign-in entered in the app and supplies it to AD/remote services.
        services.AddSingleton<AdminCredentialStore>();

        // DirectoryService is created per server via factory (GLOBAL/XDS can switch at runtime).
        services.AddSingleton<Func<string, DirectoryService>>(sp => server =>
            new DirectoryService(server, sp.GetRequiredService<AdminCredentialStore>()));

        // ConfigMgrClientService needs a connection (created at runtime when user configures it),
        // so we register a factory that MainForm can call when needed.
        services.AddSingleton<Func<ClientCenterConnectionSettings, ConfigMgrClientService>>(
            sp => connection => new ConfigMgrClientService(connection));

        // MainForm is the root UI component
        services.AddTransient<MainForm>();

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Access the DI container from anywhere in the app (temporary bridge until
    /// constructor injection is fully rolled out to all pages).
    /// </summary>
    internal static IServiceProvider Services => _services!;
}
