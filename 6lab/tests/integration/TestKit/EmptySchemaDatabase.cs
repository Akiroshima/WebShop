using Microsoft.AspNetCore.Mvc.Testing;

using MurketApi.Api;

using Npgsql;

namespace MurketApi.TestKit;

/// <summary>
/// Пустая схема в базе зоны B-23: отдельная schema PostgreSQL с таблицами по 02_schema.sql
/// и без демо-скрипта 03. Строка подключения с search_path направляет в неё хранилище
/// приложения (EF Core и «сырой» SQL обращаются к таблицам без имени схемы) — так на
/// настоящей PostgreSQL проверяется сид приложения: схему наполняет он и только он.
/// </summary>
public sealed class EmptySchemaDatabase : IAsyncDisposable
{
    private readonly string schema;

    private EmptySchemaDatabase(string schema, string connectionString)
    {
        this.schema = schema;
        ConnectionString = connectionString;
    }

    /// <summary>Строка подключения зоны B-23 с search_path, указывающим на пустую схему.</summary>
    public string ConnectionString { get; }

    /// <summary>Прямой SQL к схеме. Параметры — @p0, @p1, …</summary>
    public async Task<object?[]> QueryAsync(string sql, params object[] parameters)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        for (var i = 0; i < parameters.Length; i++)
        {
            command.Parameters.AddWithValue($"p{i}", parameters[i]);
        }

        await using var reader = await command.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            var values = new object?[reader.FieldCount];
            reader.GetValues(values!);
            return values;
        }

        return [];
    }

    /// <summary>Приложение поверх настоящего Program, подключённое к пустой схеме.</summary>
    public WebApplicationFactory<Program> CreateApp() =>
        ZoneContext.CreateFactory(builder => builder.UseSetting("Database__ConnectionString", ConnectionString));

    public static async Task<EmptySchemaDatabase> CreateAsync()
    {
        var schema = $"murket_seed_{Guid.NewGuid():N}";
        await ExecuteAsync(PostgresZoneApi.ConnectionString, $"CREATE SCHEMA \"{schema}\"");
        var connectionString = new NpgsqlConnectionStringBuilder(PostgresZoneApi.ConnectionString)
        {
            SearchPath = schema,
        }.ConnectionString;
        await ExecuteAsync(connectionString,
            await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "db", "02_schema.sql")));
        return new EmptySchemaDatabase(schema, connectionString);
    }

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        // Приложение к этому моменту остановлено; схема удаляется целиком вместе с данными.
        await ExecuteAsync(PostgresZoneApi.ConnectionString, $"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE");
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
