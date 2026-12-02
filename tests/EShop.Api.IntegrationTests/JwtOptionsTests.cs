using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace EShop.Api.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class JwtOptionsTests(ApiFactory factory)
{
    private WebApplicationFactory<Program> CreateApp(string signingKey) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Identity:Jwt:SigningKey"] = signingKey,
                })));

    [Theory]
    [InlineData(1)]
    [InlineData(32)]
    [InlineData(42)]
    public async Task Signing_key_shorter_than_43_characters_stops_the_startup(int length)
    {
        await using var app = CreateApp(new string('a', length));

        var exception = Record.Exception(() => app.CreateClient());

        Assert.NotNull(exception);
        Assert.Contains("SigningKey", exception.ToString(), StringComparison.Ordinal);
        Assert.Contains("43", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Signing_key_of_43_characters_is_accepted()
    {
        await using var app = CreateApp(new string('a', 43));

        var exception = Record.Exception(() => app.CreateClient());

        Assert.Null(exception);
    }
}