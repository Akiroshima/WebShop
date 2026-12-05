using Microsoft.Extensions.Logging;

using MurketApi.Application.Abstractions;
using MurketApi.Domain.Cart;
using MurketApi.Domain.Catalog;
using MurketApi.Domain.Orders;
using MurketApi.Domain.Promos;
using MurketApi.Domain.Users;

namespace MurketApi.Infrastructure.Seeding;

/// <summary>
/// Сид: выполняется при старте до обслуживания запросов, идемпотентен (при наличии пользователей
/// пропускается — повторный запуск не дублирует и не изменяет существующие записи). Пишет через
/// те же репозитории, что и приложение, поэтому одинаково работает и с PostgreSQL, и с хранилищем
/// в памяти. В Development пароли по умолчанию разрешены; в Production старт блокируется снаружи
/// (guard SEC-001 в Program). Демо-набор идентичен SQL-скрипту src/api/db/03_seed_demo.sql
/// (те же фиксированные uuid).
/// </summary>
public sealed class Seeder(
    IUserRepository users,
    ICatalogRepository catalog,
    ICartRepository carts,
    IAddressRepository addresses,
    IPromoRepository promos,
    IOrderRepository orders,
    IUnitOfWork unitOfWork,
    IPasswordHasher hasher,
    SeedOptions options,
    ILogger<Seeder> logger)
{
    public async Task RunAsync(bool isDevelopment)
    {
        if (await users.AnyAsync())
        {
            logger.LogInformation("Сид пропущен: в базе уже есть пользователи");
            return;
        }

        var adminPassword = options.AdminPassword
            ?? (isDevelopment ? "admin123" : null)
            ?? throw new InvalidOperationException(
                "Seed__AdminPassword: обязательна в Production (см. SEC-001 в README)");
        var customerPassword = options.CustomerPassword
            ?? (isDevelopment ? "customer123" : null)
            ?? throw new InvalidOperationException(
                "Seed__CustomerPassword: обязательна в Production (см. SEC-001 в README)");

        var demoEnabled = options.DemoData ?? isDevelopment;

        await unitOfWork.ExecuteAsync(async () =>
        {
            foreach (var (id, login, fullName, email, phone, _, role, createdAt) in DemoData.Users)
            {
                var seedLogin = login == "admin" ? options.AdminLogin : options.CustomerLogin;
                var seedPassword = role == UserRole.Admin ? adminPassword : customerPassword;
                await users.AddAsync(User.Create(id, seedLogin, email, phone,
                    hasher.Hash(seedPassword, "seed"), fullName, role, createdAt));
            }

            foreach (var (id, name) in DemoData.Categories)
            {
                await catalog.AddCategoryAsync(new Category(id, name));
            }

            foreach (var (id, name) in DemoData.Brands)
            {
                await catalog.AddBrandAsync(new Brand(id, name));
            }

            var idBySku = DemoData.ProductIds.ToDictionary(pair => pair.Sku, pair => pair.Id);
            foreach (var seedProduct in DemoData.Products)
            {
                await catalog.AddProductAsync(Product.Create(
                    idBySku[seedProduct.Sku], seedProduct.Sku, seedProduct.Name, seedProduct.Description,
                    seedProduct.CategoryId, seedProduct.BrandId, seedProduct.Price, seedProduct.Stock,
                    seedProduct.ImageUrl, seedProduct.Rating, seedProduct.IsPopular, seedProduct.IsActive,
                    seedProduct.CreatedAt));
            }

            if (demoEnabled)
            {
                await SeedDemoDataAsync();
            }
        });

        logger.LogInformation(
            "Сид выполнен: пользователей {Users}, товаров {Products}, демо-набор {Demo}",
            DemoData.Users.Length, DemoData.Products.Length, demoEnabled ? "включён" : "выключен");
    }

    private async Task SeedDemoDataAsync()
    {
        foreach (var address in DemoData.Addresses)
        {
            await addresses.AddAsync(Address.Create(
                address.Id, address.UserId, address.Label, address.Recipient, address.Phone,
                address.City, address.Street, address.House, address.Apartment, address.Entrance,
                address.Floor, address.Intercom, address.PostalCode, address.IsDefault));
        }

        foreach (var promo in DemoData.Promos)
        {
            await promos.SaveAsync(PromoCode.Create(
                promo.Id, promo.Code, promo.Type, promo.Value, promo.MinSubtotal,
                promo.StartsAt, promo.EndsAt, promo.MaxUses, promo.UsedCount, promo.IsActive));
        }

        var cart = ShoppingCart.Create(DemoData.CustomerId);
        foreach (var (productId, quantity, addedAt) in DemoData.CartItems)
        {
            var stock = (await catalog.FindProductAsync(productId))!.Stock;
            cart.AddItem(productId, quantity, stock, addedAt);
        }

        await carts.SaveAsync(cart);

        foreach (var seedOrder in DemoData.Orders)
        {
            var order = Order.Place(
                id: seedOrder.Id,
                number: seedOrder.Number,
                userId: DemoData.CustomerId,
                recipientName: "Анна Смирнова",
                recipientPhone: DemoData.CustomerPhone,
                recipientEmail: DemoData.CustomerEmail,
                address: AddressSnapshot.Create("Москва", "125047", "ул. Лесная", "7", "24", "2", "5", "24"),
                comment: seedOrder.Comment,
                deliveryMethod: seedOrder.DeliveryMethod,
                promoCode: seedOrder.PromoCode,
                subtotal: seedOrder.Subtotal,
                discount: seedOrder.Discount,
                items: [.. seedOrder.Items.Select(item => OrderItem.Create(
                    item.ProductId, item.Name, item.Sku, item.Price, item.Quantity))],
                createdAt: seedOrder.CreatedAt);
            // Place создаёт заказ в статусе New; доводим до статуса сида по допустимым переходам.
            if (seedOrder.Status == OrderStatus.Confirmed)
            {
                order.TransitionTo(OrderStatus.Confirmed);
            }
            else if (seedOrder.Status == OrderStatus.Delivered)
            {
                order.TransitionTo(OrderStatus.Confirmed);
                order.TransitionTo(OrderStatus.Delivered);
            }

            await orders.AddAsync(order);
        }

        // Демо-заказы вставлены с явными номерами — сдвигаем счётчик за последний из них.
        await orders.SetNextNumberAsync(DemoData.NextOrderNumber);
    }
}
