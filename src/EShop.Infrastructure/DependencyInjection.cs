using EShop.Infrastructure.Orders;
using EShop.Domain.Orders;
using EShop.Infrastructure.Images;
using EShop.Domain.Catalog;
using EShop.Infrastructure.Catalog;
using EShop.Domain.Identity;
using EShop.Infrastructure.Identity;
using EShop.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.DataProtection;
using EShop.Infrastructure.Email;
using EShop.Domain.Carts;
using EShop.Infrastructure.Carts;
using EShop.Domain.Returns;
using EShop.Infrastructure.Returns;
using EShop.Infrastructure.Payments;
using EShop.Domain.Payments;
using EShop.Domain.Email;

namespace EShop.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");

        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        {
            var database = serviceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;

            options.UseNpgsql(
                connectionString,
                npgsql => npgsql.CommandTimeout(database.CommandTimeoutSeconds));

            if (database.EnableSensitiveDataLogging)
            {
                options.EnableSensitiveDataLogging();
            }
        });

        services.AddIdentityServices(configuration);
        services.AddScoped<ICatalogAdminService, CatalogAdminService>();
        services.AddScoped<CatalogSeeder>();

        services.AddOptions<ImageStorageOptions>()
            .BindConfiguration(ImageStorageOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IImageStorage, LocalImageStorage>();

        services.AddOptions<OrderOptions>()
            .BindConfiguration(OrderOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddScoped<ICartService, CartService>();
        services.AddScoped<ICheckoutService, CheckoutService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IAdminOrderService, AdminOrderService>();
        services.AddScoped<IAdminOrderRefundService, AdminOrderRefundService>();
        services.AddScoped<OrderExpiryService>();
        services.AddHostedService<OrderExpiryWorker>();
        services.AddScoped<IReturnService, ReturnService>();
        services.AddScoped<IAdminReturnService, AdminReturnService>();

        services.AddOptions<StripeOptions>()
            .BindConfiguration(StripeOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IPaymentGateway, StripePaymentGateway>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IPaymentWebhookService, StripeWebhookService>();
        services.AddScoped<IPaymentSessionCloser, PaymentSessionCloser>();

        return services;
    }

    private static void AddIdentityServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<PasswordPolicyOptions>()
            .Bind(configuration.GetSection(PasswordPolicyOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.Configure<DataProtectionTokenProviderOptions>(
            options => options.TokenLifespan = TimeSpan.FromHours(24));

        services.AddOptions<EmailConfirmationOptions>()
            .BindConfiguration(EmailConfirmationOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<PasswordResetOptions>()
            .BindConfiguration(PasswordResetOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddDataProtection()
            .SetApplicationName("EShop.Api")
            .PersistKeysToDbContext<AppDbContext>();

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();

        // The password rules come from our validated options, not from hard-coded values.
        services.AddOptions<IdentityOptions>()
            .Configure<IOptions<PasswordPolicyOptions>>((identity, policy) =>
            {
                var password = policy.Value;

                identity.Password.RequiredLength = password.RequiredLength;
                identity.Password.RequiredUniqueChars = password.RequiredUniqueChars;
                identity.Password.RequireDigit = password.RequireDigit;
                identity.Password.RequireLowercase = password.RequireLowercase;
                identity.Password.RequireUppercase = password.RequireUppercase;
                identity.Password.RequireNonAlphanumeric = password.RequireNonAlphanumeric;
            });

        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ITokenService, JwtTokenService>();

        services.AddOptions<EmailOptions>()
                .BindConfiguration(EmailOptions.SectionName)
                .ValidateDataAnnotations()
                .ValidateOnStart();
        services.AddSingleton<EShop.Domain.Email.IEmailSender, SmtpEmailSender>();
        services.AddSingleton<BackgroundEmailDispatcher>();
        services.AddSingleton<IEmailDispatcher>(sp => sp.GetRequiredService<BackgroundEmailDispatcher>());
        services.AddHostedService<EmailSendingWorker>();

        services.AddSingleton<DummyPasswordHash>();
        services.AddSingleton<AccountEmailLinks>();

        services.AddOptions<EmailRateLimitOptions>()
            .BindConfiguration(EmailRateLimitOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IEmailRateLimiter, EmailRateLimiter>();
        services.AddSingleton<AccountEmails>();
    }
}