using System.Globalization;

using MurketApi.Domain.Catalog;
using MurketApi.Domain.Common;

namespace MurketApi.Infrastructure.Persistence.InMemory;

/// <summary>
/// Репозиторий каталога в памяти: фильтры, поиск, сортировка и постраничная выдача повторяют
/// запрос EF-реализации.
/// </summary>
public sealed class InMemoryCatalogRepository(InMemoryDb db) : ICatalogRepository
{
    /// <summary>Русская алфавитная сортировка названий (в PostgreSQL — коллация базы).</summary>
    private static readonly StringComparer NameComparer = CreateNameComparer();

    public Task<IReadOnlyList<Category>> CategoriesAsync() =>
        db.ExclusiveAsync<IReadOnlyList<Category>>(() =>
        [
            .. db.Categories.OrderBy(category => category.Name, StringComparer.Ordinal),
        ]);

    public Task<IReadOnlyList<Brand>> BrandsAsync() =>
        db.ExclusiveAsync<IReadOnlyList<Brand>>(() =>
        [
            .. db.Brands.OrderBy(brand => brand.Name, StringComparer.Ordinal),
        ]);

    public Task<Product?> FindProductAsync(string id) =>
        db.ExclusiveAsync(() => db.Products.FirstOrDefault(product => product.Id == id));

    public Task<Product?> FindProductBySkuAsync(string sku)
    {
        var normalized = sku.Trim().ToUpperInvariant();
        return db.ExclusiveAsync(() => db.Products.FirstOrDefault(product => product.Sku == normalized));
    }

    public Task<bool> SkuInUseAsync(string sku, string? exceptProductId = null)
    {
        var normalized = sku.Trim().ToUpperInvariant();
        return db.ExclusiveAsync(() => db.Products.Any(product =>
            product.Id != exceptProductId && product.Sku == normalized));
    }

    public Task<bool> CategoryExistsAsync(string categoryId) =>
        db.ExclusiveAsync(() => db.Categories.Any(category => category.Id == categoryId));

    public Task AddCategoryAsync(Category category) =>
        db.ExclusiveAsync(() => db.Categories.Add(category));

    public Task AddBrandAsync(Brand brand) => db.ExclusiveAsync(() => db.Brands.Add(brand));

    public Task AddProductAsync(Product product) => db.ExclusiveAsync(() => db.Products.Add(product));

    public Task RemoveProductAsync(Product product) => db.ExclusiveAsync(() => db.Products.Remove(product));

    public Task<PagedResult<Product>> QueryProductsAsync(CatalogQuery query) =>
        db.ExclusiveAsync(() =>
        {
            IEnumerable<Product> items = db.Products;
            if (query.ActiveOnly)
            {
                items = items.Where(product => product.IsActive);
            }

            var search = query.Search?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(search))
            {
                // Поиск по названию, артикулу и имени бренда.
                items = items.Where(product =>
                {
                    var brandName = product.BrandId is null
                        ? string.Empty
                        : db.Brands.FirstOrDefault(brand => brand.Id == product.BrandId)?.Name ?? string.Empty;
                    return product.Name.ToLowerInvariant().Contains(search)
                        || product.Sku.ToLowerInvariant().Contains(search)
                        || brandName.ToLowerInvariant().Contains(search);
                });
            }

            if (!string.IsNullOrWhiteSpace(query.CategoryId))
            {
                items = items.Where(product => product.CategoryId == query.CategoryId);
            }

            if (query.BrandIds.Count > 0)
            {
                items = items.Where(product =>
                    product.BrandId is not null && query.BrandIds.Contains(product.BrandId));
            }

            if (query.PriceMin is > 0)
            {
                items = items.Where(product => product.Price >= query.PriceMin);
            }

            if (query.PriceMax is > 0)
            {
                items = items.Where(product => product.Price <= query.PriceMax);
            }

            if (query.OnlyAvailable)
            {
                items = items.Where(product => product.Stock > 0);
            }

            items = query.Sort switch
            {
                CatalogSort.Newest => items.OrderByDescending(product => product.CreatedAt),
                CatalogSort.PriceAsc => items.OrderBy(product => product.Price),
                CatalogSort.PriceDesc => items.OrderByDescending(product => product.Price),
                CatalogSort.NameAsc => items.OrderBy(product => product.Name, NameComparer),
                _ => items.OrderByDescending(product => product.IsPopular).ThenByDescending(product => product.Rating),
            };

            var materialized = items.ToList();
            var pageItems = materialized.Skip(query.Page.Skip).Take(query.Page.PageSize).ToList();
            return new PagedResult<Product>(
                pageItems, materialized.Count, query.Page.Page, query.Page.PageSize);
        });

    private static StringComparer CreateNameComparer()
    {
        try
        {
            return StringComparer.Create(CultureInfo.GetCultureInfo("ru-RU"), ignoreCase: false);
        }
        catch (CultureNotFoundException)
        {
            // Без ICU/NLS-данных культуры — устойчивый fallback: порядковое сравнение.
            return StringComparer.Ordinal;
        }
    }
}
