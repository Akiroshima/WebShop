using MurketApi.Domain.Common;
using MurketApi.Domain.Orders;

namespace MurketApi.Infrastructure.Persistence.InMemory;

/// <summary>
/// Репозиторий заказов в памяти; выдача упорядочена по дате и номеру по убыванию — как ORDER BY
/// в «сыром» SQL репозитория PostgreSQL.
/// </summary>
public sealed class InMemoryOrderRepository(InMemoryDb db) : IOrderRepository
{
    public Task<int> NextNumberAsync() =>
        db.ExclusiveAsync(() =>
        {
            var number = db.NextOrderNumber;
            db.NextOrderNumber++;
            return number;
        });

    public Task AddAsync(Order order) => db.ExclusiveAsync(() => db.Orders.Add(order));

    public Task<Order?> FindByIdAsync(string id) =>
        db.ExclusiveAsync(() => db.Orders.FirstOrDefault(order => order.Id == id));

    public Task<PagedResult<Order>> ForUserAsync(string userId, PageRequest page) =>
        db.ExclusiveAsync(() => Page(db.Orders.Where(order => order.UserId == userId), page));

    public Task<PagedResult<Order>> AllAsync(OrderStatus? status, PageRequest page) =>
        db.ExclusiveAsync(() => Page(
            db.Orders.Where(order => status is null || order.Status == status), page));

    public Task SaveStatusAsync(Order order)
    {
        // Заказ хранится по ссылке: смена статуса на агрегате уже видна хранилищу.
        return Task.CompletedTask;
    }

    /// <summary>Следующий выданный номер станет равен nextNumber (как setval для sequence).</summary>
    public Task SetNextNumberAsync(int nextNumber) =>
        db.ExclusiveAsync(() => db.NextOrderNumber = nextNumber);

    private static PagedResult<Order> Page(IEnumerable<Order> orders, PageRequest page)
    {
        var materialized = orders
            .OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.Number)
            .ToList();
        return new PagedResult<Order>(
            materialized.Skip(page.Skip).Take(page.PageSize).ToList(), materialized.Count, page.Page, page.PageSize);
    }
}
