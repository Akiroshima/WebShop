using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

using MurketApi.Api;

namespace MurketApi.TestKit;

/// <summary>
/// Общая часть HTTP-контекста интеграционной зоны: WebApplicationFactory поверх настоящего
/// Program, клиенты с собственными CookieContainer (сессии на httpOnly-cookie изолированы по
/// клиенту) и помощники утверждений. Один экземпляр на зону: тесты зоны выполняются
/// последовательно и работают с одним и тем же состоянием.
/// Потомки выбирают хранилище: ZoneApi — память процесса (без БД), PostgresZoneApi — настоящая
/// PostgreSQL.
/// </summary>
public abstract class ZoneContext : IAsyncDisposable
{
    /// <summary>
    /// Фиксированный «перец» хэша секретов в зонах. Тесты восстанавливают 6-значный код
    /// восстановления по хэшу из хранилища: в HTTP-контракте код не раскрывается (в Development
    /// его пишут в журнал dev-отправители).
    /// </summary>
    public const string Pepper = "zone-tests-pepper";

    private readonly WebApplicationFactory<Program> factory;

    private protected ZoneContext(WebApplicationFactory<Program> factory)
    {
        this.factory = factory;
    }

    /// <summary>Клиент без сессии (гость).</summary>
    public HttpClient CreateClient() => factory.CreateClient();

    /// <summary>Клиент, прошедший вход под указанной демо-учёткой.</summary>
    public async Task<HttpClient> LoginAsync(string login, string password)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { login, password });
        EnsureSuccess(response, "вход в демо-учётку");
        return client;
    }

    /// <summary>
    /// Восстанавливает 6-значный код восстановления по хэшу для контакта: последний живой код
    /// (не использованный и не сгоревший).
    /// </summary>
    public async Task<string> ReadRecoveryCodeAsync(string contact)
    {
        var hash = await ReadLiveRecoveryCodeHashAsync(contact)
            ?? throw new InvalidOperationException($"Код восстановления для «{contact}» не найден в хранилище зоны");
        for (var i = 0; i < 1_000_000; i++)
        {
            var candidate = i.ToString("D6");
            if (HashSecret(candidate) == hash)
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("Код восстановления не подобран по хэшу");
    }

    /// <summary>Хэш живого кода восстановления для контакта или null.</summary>
    protected abstract Task<string?> ReadLiveRecoveryCodeHashAsync(string contact);

    /// <summary>Тот же хэш, что SaltedSha256TokenHasher приложения с «перцем» зон.</summary>
    private static string HashSecret(string secret)
    {
        var pepper = SHA256.HashData(Encoding.UTF8.GetBytes(Pepper));
        var hash = SHA256.HashData([.. pepper, .. Encoding.UTF8.GetBytes(secret)]);
        return Convert.ToHexString(hash);
    }

    public ValueTask DisposeAsync()
    {
        factory.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Фабрика с общими настройками зон: Development, «перец» и быстрый PBKDF2.</summary>
    internal static WebApplicationFactory<Program> CreateFactory(Action<IWebHostBuilder> configure) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder
                .UseSetting("ASPNETCORE_ENVIRONMENT", "Development")
                .UseSetting("Auth__TokenHashSalt", Pepper)
                .UseSetting("Auth__Pbkdf2Iterations", "1000");
            configure(builder);
        });

    // ----- Помощники утверждений -----

    public static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        using var document = await response.Content.ReadFromJsonAsync<JsonDocument>();
        return document!.RootElement.Clone();
    }

    public static void EnsureSuccess(HttpResponseMessage response, string action)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Ожидался успех при «{action}», получен {(int)response.StatusCode} {response.StatusCode}");
        }
    }

    public static string Message(JsonElement body) => body.GetProperty("message").GetString()!;

    public static string String(JsonElement element, string property) => element.GetProperty(property).GetString()!;
}
