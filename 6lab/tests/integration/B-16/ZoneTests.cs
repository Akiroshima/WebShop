using System.Net;
using System.Net.Http.Json;
using MurketApi.Infrastructure.Seeding;
using MurketApi.TestKit;

namespace MurketApi.Integration.B16;

/// <summary>
/// B-16 · Личный кабинет: профиль (чтение, обновление, конфликты уникальности), смена пароля
/// и адреса доставки — HTTP-контракты /api/v1/me. Экраны смены пароля и адресов со стороны
/// клиента проверяют Angular-зоны B-17 и B-18 (Karma).
/// </summary>
public sealed class ZoneTests
{
    private static readonly Task<ZoneApi> Api = ZoneApi.CreateAsync();

    // ----- Профиль -----

    [Fact]
    public async Task Профиль_Чтение()
    {
        var api = await Api;
        using var client = await api.LoginAsync("customer", "customer123");

        var response = await client.GetAsync("/api/v1/me/profile");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ZoneApi.BodyAsync(response);
        Assert.Equal("Анна Смирнова", ZoneApi.String(body, "fullName"));
        Assert.Equal("anna.smirnova@example.com", ZoneApi.String(body, "email"));
        Assert.Equal("+79991234567", ZoneApi.String(body, "phone"));
    }

    [Fact]
    public async Task Профиль_ОбновлениеФИО()
    {
        var api = await Api;
        using var client = await api.LoginAsync("customer", "customer123");

        try
        {
            var response = await client.PutAsJsonAsync("/api/v1/me/profile",
                new { fullName = "Анна Кошкина", email = "anna.smirnova@example.com", phone = "+79991234567" });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await ZoneApi.BodyAsync(response);
            Assert.Equal("Анна Кошкина", ZoneApi.String(body, "fullName"));
        }
        finally
        {
            // Возврат демо-имени: другие тесты зоны читают профиль.
            var restore = await client.PutAsJsonAsync("/api/v1/me/profile",
                new { fullName = "Анна Смирнова", email = "anna.smirnova@example.com", phone = "+79991234567" });
            ZoneApi.EnsureSuccess(restore, "возврат демо-профиля");
        }
    }

    [Fact]
    public async Task Профиль_EmailЗанятАдмином_409()
    {
        var api = await Api;
        using var client = await api.LoginAsync("customer", "customer123");

        var response = await client.PutAsJsonAsync("/api/v1/me/profile",
            new { fullName = "Анна", email = "admin@murket.ru", phone = "+79991234567" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Пользователь с таким email уже существует",
            ZoneApi.Message(await ZoneApi.BodyAsync(response)));
    }

    [Fact]
    public async Task Профиль_НекорректныйТелефон_400()
    {
        var api = await Api;
        using var client = await api.LoginAsync("customer", "customer123");

        var response = await client.PutAsJsonAsync("/api/v1/me/profile",
            new { fullName = "Анна", email = "anna.smirnova@example.com", phone = "+7123" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ZoneApi.BodyAsync(response);
        Assert.True(body.GetProperty("errors").TryGetProperty("phone", out _));
    }

    // ----- Смена пароля -----
    // Смена пароля необратима политикой (демо-пароль без спецзнака нельзя установить через API),
    // поэтому каждый тест работает на собственном экземпляре хранилища зоны.

    [Fact]
    public async Task СменаПароля_НеверныйТекущий_400()
    {
        await using var isolated = await ZoneApi.CreateAsync();
        using var client = await isolated.LoginAsync("customer", "customer123");

        var response = await client.PutAsJsonAsync("/api/v1/me/password",
            new { currentPassword = "wrong!", password = "НовыйПароль7!" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Неверный текущий пароль", ZoneApi.Message(await ZoneApi.BodyAsync(response)));
    }

    [Fact]
    public async Task СменаПароля_НовыйРаботаетСтарыйОтказывает()
    {
        await using var isolated = await ZoneApi.CreateAsync();
        using var client = await isolated.LoginAsync("customer", "customer123");

        var change = await client.PutAsJsonAsync("/api/v1/me/password",
            new { currentPassword = "customer123", password = "НовыйПароль7!" });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        // Сессия жива, вход по старому паролю отклоняется.
        var me = await client.GetAsync("/api/v1/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        using var fresh = isolated.CreateClient();
        var oldLogin = await fresh.PostAsJsonAsync("/api/v1/auth/login",
            new { login = "customer", password = "customer123" });
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

        var newLogin = await fresh.PostAsJsonAsync("/api/v1/auth/login",
            new { login = "customer", password = "НовыйПароль7!" });
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
    }

    [Fact]
    public async Task СменаПароля_ОтзываетПрочиеСессии()
    {
        await using var isolated = await ZoneApi.CreateAsync();
        using var other = await isolated.LoginAsync("customer", "customer123");
        var otherRefresh = await other.PostAsync("/api/v1/auth/refresh", null);
        ZoneApi.EnsureSuccess(otherRefresh, "refresh второй сессии");

        using var current = await isolated.LoginAsync("customer", "customer123");
        var change = await current.PutAsJsonAsync("/api/v1/me/password",
            new { currentPassword = "customer123", password = "ЕщёПароль7!" });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        // Вторая сессия отозвана: её refresh больше не действует.
        var revived = await other.PostAsync("/api/v1/auth/refresh", null);
        Assert.Equal(HttpStatusCode.Unauthorized, revived.StatusCode);
    }

    // ----- Адреса доставки -----

    private static object AddressDraft(string house, bool isDefault) => new
    {
        label = "Тест",
        recipient = "Анна Смирнова",
        phone = "+79991234567",
        city = "Москва",
        street = "ул. Тестовая",
        house,
        apartment = "1",
        entrance = "2",
        floor = "3",
        intercom = "45",
        postalCode = "101000",
        isDefault,
    };

    [Fact]
    public async Task Адрес_Создать_201ИВозвратВДжсоне()
    {
        var api = await Api;
        using var client = await api.LoginAsync("customer", "customer123");

        var response = await client.PostAsJsonAsync("/api/v1/me/addresses", AddressDraft("101", false));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await ZoneApi.BodyAsync(response);
        Assert.Equal("Тест", ZoneApi.String(body, "label"));
        Assert.False(body.GetProperty("isDefault").GetBoolean());
    }

    [Fact]
    public async Task Адрес_НовыйПоУмолчанию_СбрасываетПрежний()
    {
        var api = await Api;
        using var client = await api.LoginAsync("customer", "customer123");

        var created = await client.PostAsJsonAsync("/api/v1/me/addresses", AddressDraft("102", true));
        ZoneApi.EnsureSuccess(created, "создание адреса по умолчанию");

        var list = await ZoneApi.BodyAsync(await client.GetAsync("/api/v1/me/addresses"));
        var defaults = list.EnumerateArray()
            .Where(address => address.GetProperty("isDefault").GetBoolean()).ToList();
        var address = Assert.Single(defaults);
        Assert.Equal("102", ZoneApi.String(address, "house"));
    }

    [Fact]
    public async Task Адрес_Чужой_404()
    {
        var api = await Api;
        using var admin = await api.LoginAsync("admin", "admin123");

        var response = await admin.PutAsJsonAsync($"/api/v1/me/addresses/{DemoData.HomeAddressId}",
            AddressDraft("103", false));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Адрес не найден", ZoneApi.Message(await ZoneApi.BodyAsync(response)));
    }

    [Fact]
    public async Task Адрес_Удалить_204()
    {
        var api = await Api;
        using var client = await api.LoginAsync("customer", "customer123");
        var created = await client.PostAsJsonAsync("/api/v1/me/addresses", AddressDraft("104", false));
        var id = ZoneApi.String(await ZoneApi.BodyAsync(created), "id");

        var response = await client.DeleteAsync($"/api/v1/me/addresses/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var list = await ZoneApi.BodyAsync(await client.GetAsync("/api/v1/me/addresses"));
        Assert.DoesNotContain(list.EnumerateArray(),
            address => address.GetProperty("id").GetString() == id);
    }
}
