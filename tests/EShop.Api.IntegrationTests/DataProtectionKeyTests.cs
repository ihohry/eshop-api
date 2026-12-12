using System.Net.Http.Json;
using EShop.Api.Auth;
using EShop.Infrastructure.Identity;
using EShop.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace EShop.Api.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class DataProtectionKeyTests(ApiFactory factory)
{
    private const string NewPassword = "New-Password1!";

    private WebApplicationFactory<Program> CreateHost() => factory.WithWebHostBuilder(_ => { });

    private static string Describe(IdentityResult result) =>
        string.Join(", ", result.Errors.Select(error => error.Code));

    [Fact]
    public void Application_name_is_fixed()
    {
        var options = factory.Services.GetRequiredService<IOptions<DataProtectionOptions>>().Value;

        Assert.Equal("EShop.Api", options.ApplicationDiscriminator);
    }

    [Fact]
    public async Task Identity_tokens_from_one_host_work_on_a_new_host()
    {
        var ct = TestContext.Current.CancellationToken;
        var email = $"user-{Guid.NewGuid():N}@test.local";
        string confirmationToken;
        string resetToken;

        await using (var firstHost = CreateHost())
        {
            using var client = firstHost.CreateClient();
            using var register = await client.PostAsJsonAsync(
                "/auth/register", new RegisterRequest(email, AuthHelper.DefaultPassword), ct);
            register.EnsureSuccessStatusCode();

            using var scope = firstHost.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync(email)
                ?? throw new InvalidOperationException("The registered user was not found.");
            confirmationToken = await users.GenerateEmailConfirmationTokenAsync(user);
            resetToken = await users.GeneratePasswordResetTokenAsync(user);

            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.True(await db.DataProtectionKeys.AnyAsync(ct), "The key ring was not saved in the database.");
        }

        await using var secondHost = CreateHost();
        using var secondScope = secondHost.Services.CreateScope();
        var secondUsers = secondScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var secondUser = await secondUsers.FindByEmailAsync(email)
            ?? throw new InvalidOperationException("The registered user was not found.");

        var confirmed = await secondUsers.ConfirmEmailAsync(secondUser, confirmationToken);
        Assert.True(confirmed.Succeeded, Describe(confirmed));

        var reset = await secondUsers.ResetPasswordAsync(secondUser, resetToken, NewPassword);
        Assert.True(reset.Succeeded, Describe(reset));
    }
}