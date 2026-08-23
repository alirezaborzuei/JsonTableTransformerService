using Dapper;
using JsonTableTransformerService.Services;
using Npgsql;

namespace JsonTableTransformerService
{
    public class DatabaseService : IDatabaseService
    {
        private readonly string _connectionString;

        public DatabaseService(string connectionString)
        {
            _connectionString = connectionString;
        }

        public async Task<bool> SaveTableDataAsync(List<Dictionary<string, object>> rows, string tableName)
        {
            if (rows == null || rows.Count == 0)
                return true;

            using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            using var transaction = await connection.BeginTransactionAsync();

            try
            {
                string safeTableName = tableName.Replace("\"", "").Replace(";", "");

                var firstRow = rows.First();
                string createTableSql = GenerateCreateTableSQL(safeTableName, firstRow.Keys);
                await connection.ExecuteAsync(createTableSql, transaction: transaction);

                foreach (var row in rows)
                {
                    var parameters = new DynamicParameters();
                    foreach (var kvp in row)
                    {
                        parameters.Add($"@{kvp.Key}", kvp.Value ?? DBNull.Value);
                    }

                    var columns = string.Join(", ", row.Keys.Select(k => $"\"{k}\""));
                    var values = string.Join(", ", row.Keys.Select(k => $"@{k}"));
                    var insertSql = $"INSERT INTO \"{safeTableName}\" ({columns}) VALUES ({values})";

                    await connection.ExecuteAsync(insertSql, parameters, transaction: transaction);
                }

                await transaction.CommitAsync();
                return true;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        private string GenerateCreateTableSQL(string tableName, IEnumerable<string> columns)
        {
            var columnDefs = columns.Select(col => $"\"{col.Replace("\"", "")}\" TEXT");
            return $"CREATE TABLE IF NOT EXISTS \"{tableName}\" (\"Id\" SERIAL PRIMARY KEY, {string.Join(", ", columnDefs)})";
        }
    }
}