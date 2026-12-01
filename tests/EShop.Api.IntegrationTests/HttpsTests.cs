using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EShop.Api.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class HttpsTests(ApiFactory factory)
{
    private const string ProxyAddress = "10.0.0.1";
    private const string OtherAddress = "10.0.0.2";

    private static readonly object Credentials = new { email = "a@b.c", password = "wrong" };

    private WebApplicationFactory<Program> CreateApp(
        Dictionary<string, string?> settings,
        string remoteAddress = ProxyAddress) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IStartupFilter>(
                    new RemoteAddressStartupFilter(IPAddress.Parse(remoteAddress))));
        });

    private WebApplicationFactory<Program> CreateLimitedApp(
        Dictionary<string, string?> settings,
        string remoteAddress = ProxyAddress)
    {
        settings["RateLimiting:AuthPermitLimit"] = "2";
        return CreateApp(settings, remoteAddress);
    }

    private static async Task<HttpStatusCode> LoginAsync(HttpClient client, string forwardedFor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/auth/login")
        {
            Content = JsonContent.Create(Credentials),
        };
        request.Headers.Add("X-Forwarded-For", forwardedFor);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    [Theory]
    [InlineData("Https:KnownProxies:0", ProxyAddress)]
    [InlineData("Https:KnownNetworks:0", "10.0.0.0/24")]
    public async Task Trusted_proxy_gives_each_forwarded_client_its_own_rate_limit(string key, string value)
    {
        await using var app = CreateLimitedApp(new()
        {
            ["Https:TrustForwardedHeaders"] = "true",
            [key] = value,
        });
        using var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "203.0.113.2"));
    }

    [Fact]
    public async Task Headers_from_an_unknown_proxy_are_ignored()
    {
        await using var app = CreateLimitedApp(
            new()
            {
                ["Https:TrustForwardedHeaders"] = "true",
                ["Https:KnownProxies:0"] = OtherAddress,
            });
        using var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "203.0.113.2"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "203.0.113.3"));
    }

    [Fact]
    public async Task Headers_are_ignored_when_trust_is_off()
    {
        await using var app = CreateLimitedApp(new());
        using var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "203.0.113.2"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "203.0.113.3"));
    }

    [Theory]
    [InlineData("Https:TrustForwardedHeaders", "true", "no known proxy")]
    [InlineData("Https:KnownProxies:0", "not-an-ip", "not a valid IP address")]
    [InlineData("Https:KnownNetworks:0", "10.0.0.0/99", "not a valid network")]
    [InlineData("Https:HstsMaxAgeDays", "0", "HstsMaxAgeDays")]
    public async Task Invalid_settings_stop_the_startup(string key, string value, string expectedText)
    {
        await using var app = CreateApp(new() { [key] = value });

        var exception = Record.Exception(() => app.CreateClient());

        Assert.NotNull(exception);
        Assert.Contains(expectedText, exception.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("10", "max-age=864000")]
    [InlineData(null, "max-age=31536000")]
    public async Task Https_responses_carry_the_hsts_header(string? days, string expectedHeader)
    {
        var settings = new Dictionary<string, string?>();
        if (days is not null)
        {
            settings["Https:HstsMaxAgeDays"] = days;
        }

        await using var app = CreateApp(settings);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://shop.example"),
        });

        using var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expectedHeader, response.Headers.GetValues("Strict-Transport-Security").Single());
    }

    private sealed class RemoteAddressStartupFilter(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = address;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}