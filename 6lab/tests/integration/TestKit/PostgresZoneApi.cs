using Microsoft.AspNetCore.Mvc.Testing;

using MurketApi.Api;

using Npgsql;

namespace MurketApi.TestKit;

/// <summary>
/// HTTP-контекст зоны B-23 — единственной зоны на настоящей PostgreSQL. Подключение захардкожено
/// под service-контейнер CI (postgres:16, хостовый порт 5434); база зоны готовится идемпотентными
/// скриптами src/api/db (схема 02_schema.sql + демо-данные 03_seed_demo.sql). Зона проверяет то,
/// чего в памяти нет: транзакционную атомарность, ограничения и каскады схемы.
/// </summary>
public sealed class PostgresZoneApi : ZoneContext
{
    /// <summary>
    /// Подключение к service-контейнеру postgres:16: в GitHub Actions он публикует порт 5434
    /// на localhost (ports: 5434:5432). Локально контейнер запускается той же командой, что в
    /// pr-checks.yml, либо точка подключения переопределяется переменной MurketB23__ConnectionString.
    /// </summary>
    public const string HardcodedConnectionString =
        "Host=127.0.0.1;Port=5434;Database=murket;Username=murket;Password=murket";

    public static string ConnectionString { get; } =
        Environment.GetEnvironmentVariable("MurketB23__ConnectionString")
        ?? HardcodedConnectionString;

    private PostgresZoneApi(WebApplicationFactory<Program> factory) : base(factory)
    {
    }

    /// <summary>Прямой SQL к базе зоны (сквозные проверки). Параметры — @p0, @p1, …</summary>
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

    /// <inheritdoc />
    protected override async Task<string?> ReadLiveRecoveryCodeHashAsync(string contact)
    {
        var row = await QueryAsync(
            "SELECT code_hash FROM recovery_codes WHERE contact = @p0 AND NOT used ORDER BY created_at DESC LIMIT 1",
            contact);
        return row.Length > 0 ? (string)row[0]! : null;
    }

    public static async Task<PostgresZoneApi> CreateAsync()
    {
        await PrepareDatabaseAsync();
        var factory = CreateFactory(builder =>
            builder.UseSetting("Database__ConnectionString", ConnectionString));
        return new PostgresZoneApi(factory);
    }

    /// <summary>
    /// Готовит базу зоны: чистая схема public и идемпотентные скрипты 02_schema.sql (схема 3НФ,
    /// индексы, sequence) и 03_seed_demo.sql (демо-данные). Скрипты скопированы рядом с тестами
    /// (TestKit.csproj) — тот же источник, что применяется при деплое (deploy.yml, джоба db-schema).
    /// </summary>
    public static async Task PrepareDatabaseAsync()
    {
        await ExecuteAsync("DROP SCHEMA public CASCADE; CREATE SCHEMA public;");
        await ApplyScriptAsync("02_schema.sql");
        await ApplySeedScriptAsync();
    }

    /// <summary>
    /// Применяет скрипт демо-данных к текущей базе без сброса схемы — так его применяет деплой
    /// (deploy.yml, джоба db-schema) к уже работающей базе Amvera. Скрипт идемпотентен.
    /// </summary>
    public static Task ApplySeedScriptAsync() => ApplyScriptAsync("03_seed_demo.sql");

    private static async Task ApplyScriptAsync(string fileName)
    {
        await ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "db", fileName)));
    }

    private static async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
