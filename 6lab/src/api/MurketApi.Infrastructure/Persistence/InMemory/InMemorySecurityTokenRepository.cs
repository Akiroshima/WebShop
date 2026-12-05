using MurketApi.Domain.Security;

namespace MurketApi.Infrastructure.Persistence.InMemory;

/// <summary>
/// Репозиторий токенов безопасности (refresh, коды восстановления, сброс пароля) в памяти.
/// Сущности хранятся по ссылке: отзыв токена или пометка кода использованным видны сразу.
/// </summary>
public sealed class InMemorySecurityTokenRepository(InMemoryDb db) : ISecurityTokenRepository
{
    // ----- Refresh-токены -----

    public Task AddRefreshTokenAsync(RefreshToken token) =>
        db.ExclusiveAsync(() => db.RefreshTokens.Add(token));

    public Task<RefreshToken?> FindRefreshTokenAsync(string hash) =>
        db.ExclusiveAsync(() => db.RefreshTokens.FirstOrDefault(token => token.Hash == hash));

    public Task<IReadOnlyList<RefreshToken>> RefreshTokensOfAsync(string userId) =>
        db.ExclusiveAsync<IReadOnlyList<RefreshToken>>(() =>
        [
            .. db.RefreshTokens.Where(token => token.UserId == userId),
        ]);

    public Task RevokeRefreshTokenAsync(RefreshToken token, DateTimeOffset now) =>
        db.ExclusiveAsync(() => token.Revoke(now));

    public Task RevokeAllRefreshTokensAsync(string userId, DateTimeOffset now) =>
        db.ExclusiveAsync(() =>
        {
            foreach (var token in db.RefreshTokens.Where(token => token.UserId == userId))
            {
                token.Revoke(now);
            }
        });

    // ----- Коды восстановления -----

    public Task ReplaceRecoveryCodeAsync(string contact, RecoveryCode code) =>
        db.ExclusiveAsync(() =>
        {
            db.RecoveryCodes.RemoveAll(existing => existing.Contact == contact);
            db.RecoveryCodes.Add(code);
        });

    public Task<RecoveryCode?> FindLiveRecoveryCodeAsync(string contact) =>
        db.ExclusiveAsync(() => db.RecoveryCodes.FirstOrDefault(
            existing => existing.Contact == contact && !existing.Used));

    public Task SaveRecoveryCodeAsync(RecoveryCode code) =>
        db.ExclusiveAsync(() => Upsert(db.RecoveryCodes, code, existing => existing.Id == code.Id));

    // ----- Reset-токены -----

    public Task AddResetTokenAsync(ResetToken token) =>
        db.ExclusiveAsync(() => db.ResetTokens.Add(token));

    public Task RevokeResetTokensAsync(string userId) =>
        db.ExclusiveAsync(() => db.ResetTokens.RemoveAll(token => token.UserId == userId));

    public Task<ResetToken?> FindResetTokenAsync(string hash) =>
        db.ExclusiveAsync(() => db.ResetTokens.FirstOrDefault(token => token.Hash == hash));

    public Task SaveResetTokenAsync(ResetToken token) =>
        db.ExclusiveAsync(() => Upsert(db.ResetTokens, token, existing => existing.Hash == token.Hash));

    private static void Upsert<T>(List<T> items, T entity, Func<T, bool> same)
    {
        var index = items.FindIndex(item => same(item));
        if (index >= 0)
        {
            items[index] = entity;
        }
        else
        {
            items.Add(entity);
        }
    }
}
