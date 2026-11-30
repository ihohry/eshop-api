using EShop.Api.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using EShop.Api.Common;
using EShop.Infrastructure;
using EShop.Infrastructure.Persistence;
using Serilog;
using Scalar.AspNetCore;
using EShop.Domain.Identity;
using EShop.Api.Catalog;
using EShop.Infrastructure.Catalog;
using EShop.Api.Carts;
using EShop.Api.Orders;
using EShop.Api.Returns;
using EShop.Api.Payments;
using EShop.Api.RateLimiting;
using EShop.Api.Https;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, loggerConfiguration) => loggerConfiguration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddValidation();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database");
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();
builder.Services.ConfigureOptions<ConfigureJwtBearerOptions>();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.AdminOnly, policy => policy.RequireRole(Roles.Admin));
builder.Services.AddAuthRateLimiting();
builder.Services.AddHttpsSupport();

var app = builder.Build();

if (app.Services.GetRequiredService<IOptions<HttpsOptions>>().Value.TrustForwardedHeaders)
{
    app.UseForwardedHeaders();
}
app.UseStatusCodePages();
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
{
    app.MapOpenApi();
}

if (app.Environment.IsDevelopment())
{
    app.MapScalarApiReference();
    using (var scope = app.Services.CreateScope())
    {
        await scope.ServiceProvider.GetRequiredService<CatalogSeeder>().SeedAsync();
    }
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.MapHealthChecks("/health");
app.MapAuthEndpoints();
app.MapMeEndpoints();
app.MapCatalogAdminEndpoints();
app.MapImageEndpoints();
app.MapCatalogEndpoints();
app.MapCartEndpoints();
app.MapOrderEndpoints();
app.MapAdminOrderEndpoints();
app.MapReturnEndpoints();
app.MapAdminReturnEndpoints();
app.MapWebhookEndpoints();

app.Run();

public partial class Program { } // needed later for integration tests