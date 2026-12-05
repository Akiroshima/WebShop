using Microsoft.Extensions.Logging.Abstractions;

using MurketApi.Application.Abstractions;
using MurketApi.Application.Services;
using MurketApi.Domain.Common;
using MurketApi.Infrastructure.Metrics;
using MurketApi.Infrastructure.Persistence.InMemory;
using MurketApi.Infrastructure.RateLimiting;
using MurketApi.Infrastructure.Security;
using MurketApi.Infrastructure.Seeding;

namespace MurketApi.Tests;

/// <summary>Управляемые часы: тесты двигают время явным образом.</summary>
public sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    public void Advance(TimeSpan span) => UtcNow += span;
}

/// <summary>Захват «отправленных» писем и SMS: тесты читают код восстановления.</summary>
public sealed class SpyEmailSender : IEmailSender
{
    public List<(string To, string Code)> Sent { get; } = [];

    public void SendRecoveryCode(string to, string code) => Sent.Add((to, code));
}

public sealed class SpySmsSender : ISmsSender
{
    public List<(string To, string Code)> Sent { get; } = [];

    public void SendRecoveryCode(string to, string code) => Sent.Add((to, code));
}

/// <summary>
/// Композиция сервисов на хранилище в памяти (без PostgreSQL): каждый тест получает собственное
/// пустое хранилище и работает с настоящими репозиториями, сидом и единицей работы. Время
/// управляемое, письма/SMS перехватываются, PBKDF2 ускорен до 1000 итераций.
/// </summary>
public sealed class TestHost : IAsyncDisposable
{
    private TestHost(FakeClock clock, IPasswordHasher hasher, SpyEmailSender emails,
        SpySmsSender sms, SlidingWindowRateLimiter rateLimiter, AuthService auth, CatalogService catalog,
        CartService cart, OrderService orders, ProfileService profile, AdminService admin)
    {
        Clock = clock;
        Hasher = hasher;
        Emails = emails;
        Sms = sms;
        RateLimiter = rateLimiter;
        Auth = auth;
        Catalog = catalog;
        Cart = cart;
        Orders = orders;
        Profile = profile;
        Admin = admin;
    }

    public FakeClock Clock { get; }

    public SpyEmailSender Emails { get; }

    public SpySmsSender Sms { get; }

    public SlidingWindowRateLimiter RateLimiter { get; }

    public IPasswordHasher Hasher { get; }

    public AuthService Auth { get; }

    public CatalogService Catalog { get; }

    public CartService Cart { get; }

    public OrderService Orders { get; }

    public ProfileService Profile { get; }

    public AdminService Admin { get; }

    public static async Task<TestHost> CreateAsync(bool seedDemoData = true)
    {
        var db = new InMemoryDb();
        var emails = new SpyEmailSender();
        var sms = new SpySmsSender();
        var rateLimiter = new SlidingWindowRateLimiter();
        var clock = new FakeClock();
        var kdf = new KdfCounter(NullLogger<KdfCounter>.Instance);
        var hasher = new Pbkdf2PasswordHasher(iterations: 1_000, kdf);
        var tokenHasher = new SaltedSha256TokenHasher("unit-tests-pepper");

        var users = new InMemoryUserRepository(db);
        var addresses = new InMemoryAddressRepository(db);
        var catalogRepo = new InMemoryCatalogRepository(db);
        var carts = new InMemoryCartRepository(db);
        var orderRepo = new InMemoryOrderRepository(db);
        var promos = new InMemoryPromoRepository(db);
        var tokens = new InMemorySecurityTokenRepository(db);
        var unitOfWork = new InMemoryUnitOfWork(db);

        var auth = new AuthService(users, tokens, hasher,
            new JwtAccessTokenService(new string('k', 64), TimeSpan.FromMinutes(15)),
            new CryptoSecretGenerator(), tokenHasher, emails, sms, rateLimiter, kdf, clock, unitOfWork);
        var catalog = new CatalogService(catalogRepo);
        var cart = new CartService(carts, catalogRepo, promos, unitOfWork, clock);
        var orders = new OrderService(orderRepo, catalogRepo, carts, promos, addresses, unitOfWork, clock);
        var profile = new ProfileService(users, addresses, tokens, hasher, tokenHasher, kdf, clock, unitOfWork);
        var admin = new AdminService(catalogRepo, users, carts, unitOfWork, clock);

        // Клон шаблона с демо-данными не нужен — хранилище пустое: сид наполняет его с нуля
        // (при seedDemoData = false — только пользователей и каталог).
        await new Seeder(users, catalogRepo, carts, addresses, promos, orderRepo, unitOfWork, hasher,
            new SeedOptions
            {
                AdminPassword = "admin123",
                CustomerPassword = "customer123",
                DemoData = seedDemoData,
            }, NullLogger<Seeder>.Instance).RunAsync(isDevelopment: true);

        return new TestHost(clock, hasher, emails, sms, rateLimiter, auth, catalog, cart, orders, profile, admin);
    }

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    public const string CustomerId = DemoData.CustomerId;

    public const string AdminId = DemoData.AdminId;
}
