using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RmExtrator.DTOs;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace RmExtrator.Services;

public class DatabaseService
{
    private readonly string _connStr;
    private readonly ILogger<DatabaseService> _logger;
    private readonly string _regexDataIso;

    public DatabaseService(IConfiguration config, ILogger<DatabaseService> logger, IOptions<ConfiguracoesExtrator> options)
    {
        _connStr = config.GetConnectionString("SqlServer");
        _logger = logger;
        _regexDataIso = options.Value.RegexDataIso;
    }

    public async Task ProcessarJsonAsync(string json, string codSentenca, string codColigada, string codSistema, string nomeTabela, string campoChave)
    {
        using var conn = new SqlConnection(_connStr);
        await conn.OpenAsync();

        try
        {
            var registros = JsonSerializer.Deserialize<List<Dictionary<string, object>>>(json);
            if (registros == null || registros.Count == 0)
            {
                _logger.LogWarning($"⚠️ Nenhum registro encontrado para {nomeTabela}.");
                return;
            }

            var campos = registros[0];

            // 1. Cria a tabela se não existir
            var sbCreate = new System.Text.StringBuilder($@"
                IF NOT EXISTS (
                    SELECT * FROM INFORMATION_SCHEMA.TABLES
                    WHERE TABLE_NAME = '{nomeTabela}'
                )
                CREATE TABLE [{nomeTabela}] (
                    Id INT IDENTITY(1,1) PRIMARY KEY
            ");

            foreach (var campo in campos)
            {
                var tipo = InferirTipo(campo.Value);
                sbCreate.Append($", [{campo.Key}] {tipo}");
            }

            sbCreate.Append(");");
            await new SqlCommand(sbCreate.ToString(), conn).ExecuteNonQueryAsync();

            // 2. Atualiza estrutura da tabela se necessário
            foreach (var campo in campos)
            {
                var checkColumn = $@"
                    IF NOT EXISTS (
                        SELECT * FROM INFORMATION_SCHEMA.COLUMNS
                        WHERE TABLE_NAME = '{nomeTabela}' AND COLUMN_NAME = '{campo.Key}'
                    )
                    ALTER TABLE [{nomeTabela}] ADD [{campo.Key}] {InferirTipo(campo.Value)};
                ";
                await new SqlCommand(checkColumn, conn).ExecuteNonQueryAsync();
            }

            // 3. Insere os dados
            var insertedCount = 0;
            var updatedCount = 0;
            foreach (var registro in registros)
            {
                // Verifica duplicidade com base em chave composta
                bool registroExiste = false;

                var camposChave = campoChave?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (camposChave != null && camposChave.Length > 0 && camposChave.All(c => registro.ContainsKey(c)))
                {
                    var whereClause = string.Join(" AND ", camposChave.Select(c => $"[{c}] = @{c}"));
                    var checkSql = $"SELECT COUNT(*) FROM [{nomeTabela}] WHERE {whereClause}";

                    using var checkCmd = new SqlCommand(checkSql, conn);
                    foreach (var campo in camposChave)
                    {
                        var valor = registro[campo];

                        if (valor is JsonElement je && je.ValueKind == JsonValueKind.String)
                        {
                            var str = je.GetString();

                            // Detecta se é uma data ISO 8601
                            if (!string.IsNullOrEmpty(str) && Regex.IsMatch(str, _regexDataIso))
                            {
                                if (DateTime.TryParse(str, out var dt))
                                {
                                    checkCmd.Parameters.AddWithValue($"@{campo}", dt);
                                    continue;
                                }
                            }

                            checkCmd.Parameters.AddWithValue($"@{campo}", str ?? "");
                        }
                        else
                        {
                            checkCmd.Parameters.AddWithValue($"@{campo}", valor?.ToString() ?? "");
                        }
                    }

                    var exists = (int)await checkCmd.ExecuteScalarAsync();
                    registroExiste = exists > 0;
                }

                if (registroExiste)
                {
                    //_logger.LogInformation("🔁 Registro duplicado ignorado: {Campos}", string.Join(", ", camposChave));
                    updatedCount++;
                    continue;
                }

                // Monta colunas e valores com tratamento de data
                var colunas = string.Join(",", registro.Keys.Select(k => $"[{k}]"));
                var valores = string.Join(",", registro.Select(kvp =>
                {
                    var valor = kvp.Value;
                    if (valor is JsonElement je && je.ValueKind == JsonValueKind.String)
                    {
                        var str = je.GetString();
                        if (!string.IsNullOrEmpty(str) && Regex.IsMatch(str, _regexDataIso))
                        {
                            if (DateTime.TryParse(str, out var dt))
                            {
                                var formatado = dt.ToString("dd/MM/yyyy HH:mm:ss");
                                return $"'{formatado}'";
                            }
                        }
                    }

                    return $"'{valor?.ToString()?.Replace("'", "''")}'";

                }));

                var insert = $"INSERT INTO [{nomeTabela}] ({colunas}) VALUES ({valores});";
                await new SqlCommand(insert, conn).ExecuteNonQueryAsync();
                insertedCount++;
            }

            // 4. Atualiza ControleImportacoes
            var updateControle = $@"
                UPDATE ControleImportacoes
                SET UltimaAtualizacao = GETDATE(), TotalRegistros = {registros.Count}
                WHERE CodSentenca = '{codSentenca}' AND CodColigada = '{codColigada}' AND CodSistema = '{codSistema}';
            ";
            await new SqlCommand(updateControle, conn).ExecuteNonQueryAsync();

            _logger.LogInformation($"✅ Dados inseridos com sucesso em {nomeTabela} ({registros.Count} get) ({insertedCount} inseridos) ({updatedCount} atualizados).");
        }
        catch (SqlException sqlEx)
        {
            _logger.LogError($"❌ Erro SQL ao processar {nomeTabela}: {sqlEx.Message}");
        }
        catch (JsonException jsonEx)
        {
            _logger.LogError($"❌ Erro ao interpretar JSON para {nomeTabela}: {jsonEx.Message}");
        }
        catch (Exception ex)
        {
            _logger.LogError($"❌ Erro inesperado ao processar {nomeTabela}: {ex.Message}");
        }

        await conn.CloseAsync();

    }

    private string InferirTipo(object valor)
    {
        if (valor is JsonElement je)
        {
            if (je.ValueKind == JsonValueKind.Number)
                return je.TryGetDouble(out _) ? "FLOAT" : "INT";

            if (je.ValueKind == JsonValueKind.String)
            {
                var str = je.GetString();

                // Verifica se é uma data no formato ISO 8601 com timezone
                if (!string.IsNullOrEmpty(str) && Regex.IsMatch(str, _regexDataIso))
                    return "DATETIME";

                return "VARCHAR(MAX)";
            }
        }

        return "VARCHAR(MAX)";
    }
}