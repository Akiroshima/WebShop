namespace MurketApi.Domain.Users;

/// <summary>Пользователи. Реализации — EF Core (PostgreSQL) и хранилище в памяти; все операции асинхронны.</summary>
public interface IUserRepository
{
    Task<User?> FindByIdAsync(string id);

    /// <summary>Поиск для входа: совпадение по логину, email (без регистра) или телефону (E.164).</summary>
    Task<User?> FindForLoginAsync(string login);

    Task<bool> EmailInUseAsync(string email, string? exceptUserId = null);

    Task<bool> PhoneInUseAsync(string phone, string? exceptUserId = null);

    Task AddAsync(User user);

    /// <summary>Есть ли в хранилище хотя бы один пользователь (сид пропускается, если есть).</summary>
    Task<bool> AnyAsync();

    Task<IReadOnlyList<User>> AllAsync();
}
