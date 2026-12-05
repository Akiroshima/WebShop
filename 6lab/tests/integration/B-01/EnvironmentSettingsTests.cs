using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Mvc.Testing;

using MurketApi.Api;

namespace MurketApi.Integration.B01;

/// <summary>
/// Настройки приложения приходят только переменными окружения (Auth__*, Database__*, Seed__*).
/// Здесь приложение стартует по настоящим переменным процесса — без значений, подложенных фабрикой
/// теста (UseSetting): именно так оно получает настройки в контейнере. Значения фабрики имеют
/// приоритет над окружением, поэтому параллельные тесты зоны своими настройками не затрагиваются.
/// </summary>
public sealed class EnvironmentSettingsTests
{
    [Fact]
    public async Task НастройкиИзПеременныхОкружения_ПриложениеРаботает()
    {
        // Только переменные процесса: хранилище в памяти (без PostgreSQL) и быстрые хэши паролей.
        Set("Database__InMemory", "true");
        Set("Auth__Pbkdf2Iterations", "1000");
        try
        {
            using var factory = Start();
            using var client = factory.CreateClient();

            var health = await client.GetAsync("/health");
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);

            // Вход по демо-учётке: сид и проверка пароля выполнились на настройках из окружения.
            var login = await client.PostAsJsonAsync("/api/v1/auth/login",
                new { login = "customer", password = "customer123" });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }
        finally
        {
            Set("Database__InMemory", null);
            Set("Auth__Pbkdf2Iterations", null);
        }
    }

    [Fact]
    public async Task НеверноеЗначениеПеременной_ОстанавливаетСтартСоИменемНастройки()
    {
        // Значение видно приложению, только если переменная окружения дошла до настройки.
        Set("Auth__Pbkdf2Iterations", "bogus");
        try
        {
            using var factory = Start();
            var failure = await Assert.ThrowsAnyAsync<Exception>(() => Task.Run(factory.CreateClient));

            Assert.Contains("Auth__Pbkdf2Iterations", failure.ToString());
        }
        finally
        {
            Set("Auth__Pbkdf2Iterations", null);
        }
    }

    private static WebApplicationFactory<Program> Start() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ASPNETCORE_ENVIRONMENT", "Development"));

    private static void Set(string name, string? value) => Environment.SetEnvironmentVariable(name, value);
}
