using FileManagerService;
using Serilog;
using Serilog.Events;

try
{
    IHostBuilder hostBuilder = Host.CreateDefaultBuilder(args)
        .UseWindowsService()
        .ConfigureAppConfiguration((context, config) =>
        {
            var exePath = AppContext.BaseDirectory;
            config.AddJsonFile(
                Path.Combine(exePath, "appsettings.json"),
                optional: false,
                reloadOnChange: true);
        })
        .ConfigureServices((hostContext, services) =>
        {
            services.AddHostedService<FileManagementService>();
            services.Configure<FileManagerSettings>(hostContext.Configuration.GetSection("FileManagerSettings"));
        })
        .UseSerilog((context, configuration) =>
        {
            var logPath = context.Configuration["FileManagerSettings:ArchivePath"] ?? "D:\\Data\\U\\OBMENCOPY";
            
            try
            {
                if (!Directory.Exists(logPath))
                    Directory.CreateDirectory(logPath);
                if (!Directory.Exists(Path.Combine(logPath, "logs")))
                    Directory.CreateDirectory(Path.Combine(logPath, "logs"));
            }
            catch { }
            
            configuration
                .MinimumLevel.Information()
                .WriteTo.Console()
                .WriteTo.File(
                    Path.Combine(logPath, "logs\\service_.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 30,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}");
        });

    IHost host = hostBuilder.Build();
    
    Log.Information("Запуск службы FileManagerService...");
    
    await host.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Служба завершилась аварийно");
    
    // Запись в файл событий Windows
    System.Diagnostics.EventLog.WriteEntry(
        "FileManagerService",
        $"Критическая ошибка при запуске: {ex.Message}\n{ex.StackTrace}",
        System.Diagnostics.EventLogEntryType.Error);
    
    throw;
}
finally
{
    Log.CloseAndFlush();
}
