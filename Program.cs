using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RmExtrator.DTOs;
using RmExtrator.Services;
using System;
using System.IO;

var logFilePath = Path.Combine(AppContext.BaseDirectory, "Logs");

var host = Host.CreateDefaultBuilder(args)
    .ConfigureLogging(logging =>
    {
        logging.ClearProviders();
        logging.AddProvider(new FileLoggerProvider(logFilePath));
        logging.SetMinimumLevel(LogLevel.Information);
    })
    .ConfigureServices((context, services) =>
    {
        services.AddHostedService<Worker>();
        services.AddSingleton<ApiService>();
        services.AddSingleton<DatabaseService>();
        services.AddSingleton<MigrationControleImportacoes>();
        services.Configure<ConfiguracoesExtrator>(context.Configuration.GetSection("ConfiguracoesExtrator"));
    })
    .UseWindowsService()
    .Build();

using var scope = host.Services.CreateScope();
var migrator = scope.ServiceProvider.GetRequiredService<MigrationControleImportacoes>();
await migrator.InicializarAsync();

await host.RunAsync();