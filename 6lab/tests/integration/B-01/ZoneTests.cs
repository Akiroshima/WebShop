using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;

using MurketApi.TestKit;

namespace MurketApi.Integration.B01;

/// <summary>B-01 · Служебные маршруты, SPA-fallback и единый конверт ошибок.</summary>
public sealed class ZoneTests
{
    private static readonly Task<ZoneApi> Api = ZoneApi.CreateAsync();

    [Fact]
    public async Task Health_ОтвечаетOk()
    {
        var api = await Api;
        using var client = api.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ZoneApi.BodyAsync(response);
        Assert.Equal("ok", ZoneApi.String(body, "status"));
    }

    [Fact]
    public async Task НезанятыйМаршрут_ОтдаётСобранныйКлиент()
    {
        var api = await Api;
        using var client = api.CreateClient();

        var response = await client.GetAsync("/some/spa/route");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("html", response.Content.Headers.ContentType?.MediaType, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task СкриптыИСтилиКлиента_ОтдаютсяКакСтатика()
    {
        var api = await Api;
        using var client = api.CreateClient();

        // index.html ссылается на скрипты и стили с хэшами в именах — каждый должен отдаваться:
        // иначе клиент получает пустую страницу (index.html есть, а main-*.js — 404).
        var index = await client.GetStringAsync("/");
        var assets = Regex.Matches(index, "(?:src|href)=\"([^\"]+\\.(?:js|css))\"")
            .Select(match => match.Groups[1].Value)
            .Distinct()
            .ToList();

        Assert.NotEmpty(assets);
        foreach (var asset in assets)
        {
            var response = await client.GetAsync(asset);

            Assert.True(response.IsSuccessStatusCode, $"{asset}: {(int)response.StatusCode}");
            var expectedType = asset.EndsWith(".css", StringComparison.Ordinal) ? "text/css" : "javascript";
            Assert.Contains(expectedType, response.Content.Headers.ContentType?.MediaType,
                StringComparison.OrdinalIgnoreCase);
            Assert.Equal("nosniff", Header(response, "X-Content-Type-Options", asset));
            Assert.Equal("DENY", Header(response, "X-Frame-Options", asset));
        }
    }

    [Fact]
    public async Task НеизвестныйМаршрутApi_404ЕдиныйКонверт()
    {
        var api = await Api;
        using var client = api.CreateClient();

        // Не страница клиента (HTML с кодом 200), а честный 404 с телом API.
        var response = await client.GetAsync("/api/v1/no-such-route");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await ZoneApi.BodyAsync(response);
        Assert.Equal("Маршрут не найден", ZoneApi.Message(body));
    }

    [Fact]
    public async Task НеподдерживаемыйМетод_404ЕдиныйКонверт()
    {
        var api = await Api;
        using var client = api.CreateClient();

        // Маршрут существует только для POST: маршрута «GET + этот путь» нет — тот же 404,
        // а не страница клиента со статусом 200.
        var response = await client.GetAsync("/api/v1/auth/login");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await ZoneApi.BodyAsync(response);
        Assert.Equal("Маршрут не найден", ZoneApi.Message(body));
    }

    private static string Header(HttpResponseMessage response, string name, string asset)
    {
        Assert.True(response.Headers.TryGetValues(name, out var values), $"{asset}: нет заголовка {name}");
        return values.Single();
    }

    [Fact]
    public async Task НесуществующийТовар_404ЕдиныйКонверт()
    {
        var api = await Api;
        using var client = api.CreateClient();

        var response = await client.GetAsync("/api/v1/catalog/products/00000000-0000-0000-0000-000000000000");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await ZoneApi.BodyAsync(response);
        Assert.Equal("Товар не найден", ZoneApi.Message(body));
    }

    [Fact]
    public async Task НекорректныйQuery_400СОшибкойПоля()
    {
        var api = await Api;
        using var client = api.CreateClient();

        var response = await client.GetAsync("/api/v1/catalog/products?priceMin=abc");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await ZoneApi.BodyAsync(response);
        Assert.Equal("Данные заполнены неверно", ZoneApi.Message(body));
        Assert.True(body.GetProperty("errors").TryGetProperty("priceMin", out _));
    }
}
