using MurketApi.Domain.Cart;

namespace MurketApi.Infrastructure.Persistence.InMemory;

/// <summary>Репозиторий корзин в памяти: корзина хранится по ссылке на объект агрегата.</summary>
public sealed class InMemoryCartRepository(InMemoryDb db) : ICartRepository
{
    public Task<ShoppingCart?> FindByUserAsync(string userId) =>
        db.ExclusiveAsync(() => db.Carts.GetValueOrDefault(userId));

    public Task SaveAsync(ShoppingCart cart) =>
        db.ExclusiveAsync(() => db.Carts[cart.UserId] = cart);
}
