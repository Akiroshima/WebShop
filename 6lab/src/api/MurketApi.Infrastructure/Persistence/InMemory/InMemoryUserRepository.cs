using MurketApi.Domain.Common;
using MurketApi.Domain.Users;

namespace MurketApi.Infrastructure.Persistence.InMemory;

/// <summary>Репозиторий пользователей в памяти. Email сопоставляется без регистра — как ci-индекс схемы.</summary>
public sealed class InMemoryUserRepository(InMemoryDb db) : IUserRepository
{
    public Task<User?> FindByIdAsync(string id) =>
        db.ExclusiveAsync(() => db.Users.FirstOrDefault(user => user.Id == id));

    public Task<User?> FindForLoginAsync(string login)
    {
        var trimmed = login.Trim();
        var phone = Phone.Normalize(trimmed);
        return db.ExclusiveAsync(() => db.Users.FirstOrDefault(user =>
            string.Equals(user.Login, trimmed, StringComparison.OrdinalIgnoreCase)
            || string.Equals(user.Email, trimmed, StringComparison.OrdinalIgnoreCase)
            || (user.Phone is not null && user.Phone == phone)));
    }

    public Task<bool> EmailInUseAsync(string email, string? exceptUserId = null) =>
        db.ExclusiveAsync(() => db.Users.Any(user =>
            user.Id != exceptUserId
            && string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase)));

    public Task<bool> PhoneInUseAsync(string phone, string? exceptUserId = null) =>
        db.ExclusiveAsync(() => db.Users.Any(user => user.Id != exceptUserId && user.Phone == phone));

    public Task AddAsync(User user) => db.ExclusiveAsync(() => db.Users.Add(user));

    public Task<bool> AnyAsync() => db.ExclusiveAsync(() => db.Users.Count > 0);

    public Task<IReadOnlyList<User>> AllAsync() =>
        db.ExclusiveAsync<IReadOnlyList<User>>(() =>
            [.. db.Users.OrderBy(user => user.CreatedAt).ThenBy(user => user.Id)]);
}
