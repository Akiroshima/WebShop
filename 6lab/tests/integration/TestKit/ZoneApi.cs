using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using MurketApi.Api;
using MurketApi.Infrastructure.Persistence.InMemory;

namespace MurketApi.TestKit;

/// <summary>
/// HTTP-контекст интеграционной зоны на хранилище в памяти (Database__InMemory=true): настоящий
/// Program — контроллеры, сервисы, сид и единица работы, — но без PostgreSQL. Так работают
/// зоны B-01…B-22: каждая получает собственное пустое хранилище, которое наполняет сид.
/// </summary>
public sealed class ZoneApi : ZoneContext
{
    private readonly InMemoryDb db;

    private ZoneApi(InMemoryDb db, WebApplicationFactory<Program> factory) : base(factory)
    {
        this.db = db;
    }

    /// <inheritdoc />
    protected override Task<string?> ReadLiveRecoveryCodeHashAsync(string contact) =>
        db.ExclusiveAsync(() => db.RecoveryCodes
            .Where(code => code.Contact == contact && !code.Used)
            .OrderByDescending(code => code.CreatedAt)
            .Select(code => code.CodeHash)
            .FirstOrDefault());

    public static Task<ZoneApi> CreateAsync()
    {
        var db = new InMemoryDb();
        var factory = CreateFactory(builder => builder
            .UseSetting("Database__InMemory", "true")
            // Экземпляр хранилища — тот же, что у приложения: зона читает из него коды восстановления.
            .ConfigureServices(services => services.AddSingleton(db)));
        return Task.FromResult(new ZoneApi(db, factory));
    }
}
