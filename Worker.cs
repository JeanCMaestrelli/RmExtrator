using Cronos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RmExtrator.Services;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Threading;
using System.Threading.Tasks;

public class Worker : BackgroundService
{
    private readonly IConfiguration _config;
    private readonly ApiService _api;
    private readonly DatabaseService _db;
    private readonly string _connStr;
    private readonly CronExpression _cron;
    private DateTime _nextRun;
    private readonly ILogger<DatabaseService> _logger;

    public Worker(IConfiguration config, ApiService api, DatabaseService db, ILogger<DatabaseService> logger)
    {
        _config = config;
        _api = api;
        _db = db;
        _connStr = _config.GetConnectionString("SqlServer");
        _logger = logger;

        var cronExpression = _config["Schedule"];
        _cron = CronExpression.Parse(cronExpression);
        _nextRun = _cron.GetNextOccurrence(DateTime.UtcNow) ?? DateTime.UtcNow.AddMinutes(5);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = DateTime.UtcNow;
            if (now >= _nextRun)
            {
                var parametros = await ConsultarParametrosAsync();
                foreach (var p in parametros)
                {
                    try
                    {
                        var json = await _api.ConsultarAsync(p.CodSentenca, p.CodColigada, p.CodSistema);
                        await _db.ProcessarJsonAsync(json, p.CodSentenca, p.CodColigada, p.CodSistema,p.NomeTabela,p.CampoChave);
                        _logger.LogInformation($"✅ Atualizado: {p.NomeTabela} às {DateTime.Now}");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError($"❌ Erro em {p.NomeTabela}: {ex.Message}");
                    }
                }

                _nextRun = _cron.GetNextOccurrence(DateTime.UtcNow) ?? DateTime.UtcNow.AddHours(4);

                _logger.LogInformation($"🔁 Próxima execução agendada para: {_nextRun.ToLocalTime()} \n");
            }

            await Task.Delay(1000, stoppingToken); // Verifica a cada segundo
        }
    }

    private async Task<List<(string CodSentenca, string CodColigada, string CodSistema, string NomeTabela, string CampoChave)>> ConsultarParametrosAsync()
    {
        var lista = new List<(string, string, string, string, string)>();

        using var conn = new SqlConnection(_connStr);
        await conn.OpenAsync();

        var sql = "SELECT CodSentenca, CodColigada, CodSistema, NomeTabela, CampoChave FROM ControleImportacoes";
        using var cmd = new SqlCommand(sql, conn);
        using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            var codSentenca = reader.GetString(0);
            var codColigada = reader.GetString(1);
            var codSistema = reader.GetString(2);
            var nomeTabela = reader.GetString(3);
            var CampoChave = reader.GetString(4);

            lista.Add((codSentenca, codColigada, codSistema, nomeTabela, CampoChave));
        }

        await conn.CloseAsync();

        return lista;
    }
}