using MurketApi.Domain.Promos;

namespace MurketApi.Infrastructure.Persistence.InMemory;

/// <summary>Репозиторий промокодов в памяти; коды сопоставляются без регистра (нормализуются к верхнему).</summary>
public sealed class InMemoryPromoRepository(InMemoryDb db) : IPromoRepository
{
    public Task<PromoCode?> FindByCodeAsync(string code)
    {
        var normalized = code.Trim().ToUpperInvariant();
        return db.ExclusiveAsync(() => db.Promos.FirstOrDefault(promo => promo.Code == normalized));
    }

    public Task SaveAsync(PromoCode promo) =>
        db.ExclusiveAsync(() =>
        {
            var index = db.Promos.FindIndex(existing => existing.Id == promo.Id);
            if (index >= 0)
            {
                db.Promos[index] = promo;
            }
            else
            {
                db.Promos.Add(promo);
            }
        });
}
