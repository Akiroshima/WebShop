using System.Net;
using System.Net.Http.Json;
using MurketApi.Infrastructure.Seeding;
using MurketApi.TestKit;

namespace MurketApi.Integration.B23;

/// <summary>
/// B-23 · Сквозные проверки на настоящей PostgreSQL: единственная зона, которой нужна БД.
/// Подключение — service-контейнер postgres:16 (хостовый порт 5434), схема и демо-данные —
/// идемпотентные скрипты src/api/db. Проверяет то, чего нет в хранилище в памяти: оформление
/// атомарно, снимки заказа неизменяемы, каскады внешних ключей живы.
/// </summary>
public sealed class ZoneTests
{
    private static readonly Task<PostgresZoneApi> Api = PostgresZoneApi.CreateAsync();

    private static async Task<string> CheckoutAsync(HttpClient client, string? extraProductId)
    {
        if (extraProductId is not null)
        {
            var add = await client.PostAsJsonAsync("/api/v1/cart/items",
                new { productId = extraProductId, quantity = 1 });
            PostgresZoneApi.EnsureSuccess(add, "наполнение корзины");
        }

        var checkout = await client.PostAsJsonAsync("/api/v1/orders", new
        {
            recipientName = "Анна Смирнова",
            recipientPhone = "+79991234567",
            address = new { city = "Москва", street = "ул. Лесная", house = "7" },
            deliveryMethod = "courier",
        });
        PostgresZoneApi.EnsureSuccess(checkout, "оформление заказа");
        return PostgresZoneApi.String(await PostgresZoneApi.BodyAsync(checkout), "id");
    }

    [Fact]
    public async Task ЗонаРаботаетНаСобственнойБазе_СДемоДанными()
    {
        var api = await Api;

        var users = await api.QueryAsync("SELECT count(*) FROM users");
        var products = await api.QueryAsync("SELECT count(*) FROM products");
        Assert.Equal(2L, users[0]);
        Assert.Equal(41L, products[0]);

        // HTTP-вход пишет refresh-токен именно в базу зоны — строка подключения дошла до приложения.
        using var client = await api.LoginAsync("customer", "customer123");
        var tokens = await api.QueryAsync("SELECT count(*) FROM refresh_tokens");
        Assert.True((long)tokens[0]! >= 1);
    }

    [Fact]
    public async Task Оформление_АтомарноСписываетОстатокИПромокод()
    {
        var api = await Api;
        using var client = await api.LoginAsync("customer", "customer123");

        // Состав корзины восстанавливается явно: тест не зависит от порядка методов зоны.
        foreach (var (sku, quantity) in new[] { ("RC-001", 1), ("EC-001", 2), ("TR-005", 1) })
        {
            var add = await client.PostAsJsonAsync("/api/v1/cart/items",
                new { productId = DemoData.ProductId(sku), quantity });
            PostgresZoneApi.EnsureSuccess(add, $"наполнение корзины ({sku})");
        }

        var apply = await client.PostAsJsonAsync("/api/v1/cart/promo", new { code = "МУР10" });
        PostgresZoneApi.EnsureSuccess(apply, "применение МУР10");

        var stockBefore = (int)(await api.QueryAsync(
            "SELECT stock FROM products WHERE id = @p0", Guid.Parse(DemoData.ProductId("EC-001"))))[0]!;
        var orderId = await CheckoutAsync(client, DemoData.ProductId("EC-001"));

        // Одна транзакция: заказ вставлен, остаток списан, used_count промокода вырос, корзина очищена.
        var stockAfter = (int)(await api.QueryAsync(
            "SELECT stock FROM products WHERE id = @p0", Guid.Parse(DemoData.ProductId("EC-001"))))[0]!;
        Assert.Equal(stockBefore - 3, stockAfter); // 2 позиции корзины + 1 добавленная

        var promo = await api.QueryAsync(
            "SELECT used_count FROM promos WHERE code = 'МУР10'");
        Assert.Equal(4, Convert.ToInt32(promo[0])); // сид: 3 использования

        var orderRow = await api.QueryAsync(
            "SELECT promo_id, subtotal, discount FROM orders WHERE id = @p0", Guid.Parse(orderId));
        Assert.NotNull(orderRow[0]);
        Assert.Equal(5350m, (decimal)orderRow[1]!); // 4460 + 890

        var cartRows = await api.QueryAsync("SELECT count(*) FROM cart_items");
        Assert.Equal(0L, cartRows[0]);
    }

    [Fact]
    public async Task СнимкиЗаказаНеМеняютсяПриИзмененииЦены()
    {
        var api = await Api;
        using var customer = await api.LoginAsync("customer", "customer123");
        using var admin = await api.LoginAsync("admin", "admin123");
        var orderId = await CheckoutAsync(customer, DemoData.ProductId("RC-001"));

        try
        {
            // Менеджер меняет цену и наличие уже после оформления.
            var change = await admin.PutAsJsonAsync($"/api/v1/admin/products/{DemoData.ProductId("RC-001")}",
                new
                {
                    sku = "RC-001",
                    name = "Royal Canin Sterilised 37, сухой корм для стерилизованных котов, 2 кг",
                    description = "Полнорационный корм.",
                    categoryId = DemoData.FoodCategoryId,
                    brandId = DemoData.RoyalCaninBrandId,
                    price = 9999m,
                    stock = 1,
                    imageUrl = "assets/img/products/korm.svg",
                    isActive = true,
                });
            PostgresZoneApi.EnsureSuccess(change, "изменение цены после оформления");

            // Позиция заказа хранит снимок цены на момент покупки.
            var snapshot = await api.QueryAsync(
                "SELECT price FROM order_items WHERE order_id = @p0 AND sku = 'RC-001'",
                Guid.Parse(orderId));
            Assert.Equal(2290m, (decimal)snapshot[0]!);
        }
        finally
        {
            // Возврат демо-состояния: другие тесты зоны считают суммы с этой ценой.
            var restore = await admin.PutAsJsonAsync($"/api/v1/admin/products/{DemoData.ProductId("RC-001")}",
                new
                {
                    sku = "RC-001",
                    name = "Royal Canin Sterilised 37, сухой корм для стерилизованных котов, 2 кг",
                    description = "Полнорационный корм.",
                    categoryId = DemoData.FoodCategoryId,
                    brandId = DemoData.RoyalCaninBrandId,
                    price = 2290m,
                    stock = 14,
                    imageUrl = "assets/img/products/korm.svg",
                    isActive = true,
                });
            PostgresZoneApi.EnsureSuccess(restore, "возврат демо-цены");
        }
    }

    [Fact]
    public async Task УдалениеТовара_ОчищаетКорзинуИПомечаетПозицииЗаказов()
    {
        var api = await Api;
        using var customer = await api.LoginAsync("customer", "customer123");
        using var admin = await api.LoginAsync("admin", "admin123");
        var orderId = await CheckoutAsync(customer, DemoData.ProductId("TR-012"));

        var removed = await admin.DeleteAsync($"/api/v1/admin/products/{DemoData.ProductId("TR-012")}");
        PostgresZoneApi.EnsureSuccess(removed, "удаление товара");

        // Позиции корзин ссылаются на товары каскадом — строк больше нет.
        var cartRows = await api.QueryAsync(
            "SELECT count(*) FROM cart_items WHERE product_id = @p0", Guid.Parse(DemoData.ProductId("TR-012")));
        Assert.Equal(0L, cartRows[0]);

        // Позиция заказа сохраняет снимок: product_id обнулился (ON DELETE SET NULL), имя и цена живы.
        var item = await api.QueryAsync(
            "SELECT product_id, name, price FROM order_items WHERE order_id = @p0 AND sku = 'TR-012'",
            Guid.Parse(orderId));
        Assert.Equal(DBNull.Value, item[0]);
        Assert.Equal(690m, (decimal)item[2]!);
        Assert.False(string.IsNullOrEmpty((string)item[1]!));
    }

    [Fact]
    public async Task НомераЗаказов_УникальныИВозрастают()
    {
        var api = await Api;
        using var client = await api.LoginAsync("customer", "customer123");
        await CheckoutAsync(client, DemoData.ProductId("MG-001"));
        await CheckoutAsync(client, DemoData.ProductId("MG-002"));

        var duplicates = await api.QueryAsync(
            """
            SELECT count(*) FROM (
                SELECT number FROM orders GROUP BY number HAVING count(*) > 1
            ) d
            """);
        Assert.Equal(0L, duplicates[0]);

        var max = await api.QueryAsync("SELECT max(number) FROM orders");
        var seq = await api.QueryAsync("SELECT last_value FROM order_number_seq");
        Assert.True(Convert.ToInt32(seq[0]) >= Convert.ToInt32(max[0]));
    }

    [Fact]
    public async Task ПовторноеПрименениеДемоСкрипта_НеОткатываетСчётчикНомеров()
    {
        var api = await Api;
        using var client = await api.LoginAsync("customer", "customer123");
        var orderId = await CheckoutAsync(client, DemoData.ProductId("MG-001"));
        var issued = Convert.ToInt32((await api.QueryAsync(
            "SELECT number FROM orders WHERE id = @p0", Guid.Parse(orderId)))[0]!);

        // Рабочая база «уехала» дальше демо-набора: счётчик номеров сильно впереди max(number)
        // (например, заказы удалены). Деплой применяет 03_seed_demo.sql повторно.
        await api.QueryAsync("SELECT setval('order_number_seq', @p0, true)", issued + 1000);
        await PostgresZoneApi.ApplySeedScriptAsync();

        var seq = Convert.ToInt32((await api.QueryAsync("SELECT last_value FROM order_number_seq"))[0]!);
        Assert.True(seq >= issued + 1000,
            $"Счётчик номеров откатился до {seq}: новый заказ получил бы номер существующего (UNIQUE(number))");

        // Новый заказ оформляется и получает номер за счётчиком, а не за демо-набором.
        var next = await CheckoutAsync(client, DemoData.ProductId("MG-002"));
        var number = Convert.ToInt32((await api.QueryAsync(
            "SELECT number FROM orders WHERE id = @p0", Guid.Parse(next)))[0]!);
        Assert.Equal(issued + 1000 + 1, number);
    }

    [Fact]
    public async Task СидПриложенияНаполняетПустуюСхему()
    {
        // Отдельная пустая схема: только 02_schema.sql, без демо-скрипта 03.
        await using var empty = await EmptySchemaDatabase.CreateAsync();
        Assert.Equal(0L, await CountAsync(empty, "users"));

        // Первый старт на пустой схеме: сид пишет через репозитории PostgreSQL —
        // EF Core (пользователи, каталог, адреса, промокоды, корзина) и «сырой» SQL (заказы).
        using (var app = empty.CreateApp())
        using (var client = app.CreateClient())
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        }

        Assert.Equal(2L, await CountAsync(empty, "users"));
        Assert.Equal(5L, await CountAsync(empty, "categories"));
        Assert.Equal(6L, await CountAsync(empty, "brands"));
        Assert.Equal(41L, await CountAsync(empty, "products"));
        Assert.Equal(2L, await CountAsync(empty, "addresses"));
        Assert.Equal(4L, await CountAsync(empty, "promos"));
        Assert.Equal(3L, await CountAsync(empty, "cart_items"));
        Assert.Equal(3L, await CountAsync(empty, "orders"));
        Assert.Equal(4L, await CountAsync(empty, "order_items"));

        // Счётчик номеров сдвинут за демо-заказы №1001–1003: следующий — 1004.
        var sequence = await empty.QueryAsync("SELECT last_value, is_called FROM order_number_seq");
        Assert.Equal((1003L, true), (Convert.ToInt64(sequence[0]), (bool)sequence[1]!));

        // Хэши паролей сид-учёток верифицируются: вход и оформление первого заказа.
        using (var app = empty.CreateApp())
        using (var client = app.CreateClient())
        {
            var login = await client.PostAsJsonAsync("/api/v1/auth/login",
                new { login = "customer", password = "customer123" });
            PostgresZoneApi.EnsureSuccess(login, "вход под сид-учёткой");

            var orderId = await CheckoutAsync(client, null);
            Assert.Equal(1004, Convert.ToInt32((await empty.QueryAsync(
                "SELECT number FROM orders WHERE id = @p0", Guid.Parse(orderId)))[0]!));
        }

        // Повторный старт идемпотентен: пользователи уже есть — сид пропущен, данные не задвоены.
        using (var app = empty.CreateApp())
        using (var client = app.CreateClient())
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        }

        Assert.Equal(2L, await CountAsync(empty, "users"));
        Assert.Equal(41L, await CountAsync(empty, "products"));
        Assert.Equal(4L, await CountAsync(empty, "orders"));
    }

    private static async Task<long> CountAsync(EmptySchemaDatabase database, string table) =>
        (long)(await database.QueryAsync($"SELECT count(*) FROM {table}"))[0]!;
}
