using MurketApi.Domain.Users;

namespace MurketApi.Infrastructure.Persistence.InMemory;

/// <summary>Репозиторий адресов доставки в памяти; порядок выдачи — как у EF-реализации.</summary>
public sealed class InMemoryAddressRepository(InMemoryDb db) : IAddressRepository
{
    public Task<IReadOnlyList<Address>> ForUserAsync(string userId) =>
        db.ExclusiveAsync<IReadOnlyList<Address>>(() =>
        [
            .. db.Addresses
                .Where(address => address.UserId == userId)
                .OrderByDescending(address => address.IsDefault)
                // NULL-метки в PostgreSQL идут в конце (NULLS LAST) — повторяем тот же порядок.
                .ThenBy(address => address.Label is null)
                .ThenBy(address => address.Label),
        ]);

    public Task<Address?> FindForUserAsync(string userId, string addressId) =>
        db.ExclusiveAsync(() => db.Addresses.FirstOrDefault(
            address => address.Id == addressId && address.UserId == userId));

    public Task<int> CountForUserAsync(string userId) =>
        db.ExclusiveAsync(() => db.Addresses.Count(address => address.UserId == userId));

    public Task AddAsync(Address address) => db.ExclusiveAsync(() => db.Addresses.Add(address));

    public Task RemoveAsync(Address address) => db.ExclusiveAsync(() => db.Addresses.Remove(address));
}
