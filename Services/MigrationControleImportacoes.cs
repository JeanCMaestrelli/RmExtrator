using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RmExtrator.Services
{
    public class MigrationControleImportacoes
    {
        private readonly string _connStr;
        private readonly ILogger<DatabaseService> _logger;


        public MigrationControleImportacoes(IConfiguration config, ILogger<DatabaseService> logger)
        {
            _connStr = config.GetConnectionString("SqlServer");
            _logger = logger;

        }

        public async Task InicializarAsync()
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                // 1. Cria a tabela de controle se não existir
                var sqlCreate = @"
                    IF NOT EXISTS (
                        SELECT * FROM INFORMATION_SCHEMA.TABLES
                        WHERE TABLE_NAME = 'ControleImportacoes'
                    )
                    CREATE TABLE ControleImportacoes (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        CodSentenca VARCHAR(50),
                        CodColigada VARCHAR(10),
                        CodSistema VARCHAR(10),
                        NomeTabela VARCHAR(100),
                        UltimaAtualizacao DATETIME,
                        TotalRegistros INT,
                        CampoChave VARCHAR(150)
                    );
                ";

                using var cmd = new SqlCommand(sqlCreate, conn);
                await cmd.ExecuteNonQueryAsync();

                _logger.LogInformation("✅ Tabela ControleImportacoes verificada/criada com sucesso.");
            }
            catch (SqlException sqlEx)
            {
                _logger.LogError($"❌ Erro SQL ao criar tabela ControleImportacoes: {sqlEx.Message}");
            }
            catch (Exception ex)
            {
                _logger.LogError($"❌ Erro inesperado ao inicializar ControleImportacoes: {ex.Message}");
            }
            await conn.CloseAsync();
        }
    }
}