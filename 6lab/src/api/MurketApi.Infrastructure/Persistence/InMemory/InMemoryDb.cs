using MurketApi.Domain.Cart;
using MurketApi.Domain.Catalog;
using MurketApi.Domain.Orders;
using MurketApi.Domain.Promos;
using MurketApi.Domain.Security;
using MurketApi.Domain.Users;

namespace MurketApi.Infrastructure.Persistence.InMemory;

/// <summary>
/// Хранилище в памяти процесса — вторая реализация хранилища после PostgreSQL (EF Core + «сырой»
/// SQL). Включается переменной Database__InMemory=true (только в Development): на ней работают
/// юнит-тесты и интеграционные зоны B-01…B-22, которым настоящая БД не нужна. Транзакционную
/// атомарность, ограничения и каскады схемы на реальной PostgreSQL проверяет зона B-23.
///
/// Все операции выполняются под одним асинхронным замком: единица работы держит его всю операцию
/// (аналог транзакции), одиночное чтение или запись репозитория — на время одного вызова.
/// Отката нет: в отличие от транзакции PostgreSQL, изменения, сделанные до исключения внутри
/// единицы работы, остаются в памяти.
/// </summary>
public sealed class InMemoryDb
{
    /// <summary>Хранилище, замок которого принадлежит текущему асинхронному потоку выполнения.</summary>
    private static readonly AsyncLocal<InMemoryDb?> Owner = new();

    private readonly SemaphoreSlim gate = new(1, 1);

    public List<User> Users { get; } = [];

    public List<Category> Categories { get; } = [];

    public List<Brand> Brands { get; } = [];

    public List<Product> Products { get; } = [];

    public List<Address> Addresses { get; } = [];

    public List<PromoCode> Promos { get; } = [];

    public Dictionary<string, ShoppingCart> Carts { get; } = [];

    public List<Order> Orders { get; } = [];

    /// <summary>Следующий номер заказа — аналог sequence order_number_seq.</summary>
    public int NextOrderNumber { get; set; } = 1001;

    public List<RefreshToken> RefreshTokens { get; } = [];

    public List<RecoveryCode> RecoveryCodes { get; } = [];

    public List<ResetToken> ResetTokens { get; } = [];

    /// <summary>
    /// Выполняет операцию под исключительным замком хранилища. Вызовы изнутри уже выполняющейся
    /// операции (репозитории внутри единицы работы, вложенная единица работы) реентерабельны:
    /// замок принадлежит асинхронному потоку выполнения (AsyncLocal), а не потоку ОС.
    /// </summary>
    public async Task<T> ExclusiveAsync<T>(Func<Task<T>> operation)
    {
        if (ReferenceEquals(Owner.Value, this))
        {
            return await operation();
        }

        await gate.WaitAsync();
        Owner.Value = this;
        try
        {
            return await operation();
        }
        finally
        {
            Owner.Value = null;
            gate.Release();
        }
    }

    public Task ExclusiveAsync(Func<Task> operation) =>
        ExclusiveAsync(async () =>
        {
            await operation();
            return true;
        });

    public Task<T> ExclusiveAsync<T>(Func<T> operation) =>
        ExclusiveAsync<T>(() => Task.FromResult(operation()));

    public Task ExclusiveAsync(Action operation) =>
        ExclusiveAsync<bool>(() =>
        {
            operation();
            return true;
        });
}
