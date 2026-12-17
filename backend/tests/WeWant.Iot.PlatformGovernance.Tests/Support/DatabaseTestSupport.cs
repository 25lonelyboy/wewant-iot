using Npgsql;

namespace WeWant.Iot.PlatformGovernance.Tests.Support;

internal static class DatabaseTestSupport
{
    internal static async Task ResetSchemaAsync(string connectionString)
    {
        await ExecuteAsync(connectionString, "DROP SCHEMA IF EXISTS platform_governance CASCADE");
    }

    internal static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    internal static async Task<long> ScalarAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    internal static Task<long> CountAsync(string connectionString, string table) =>
        ScalarAsync(
            connectionString,
            $"SELECT count(*) FROM platform_governance.\"{table}\"");
}
