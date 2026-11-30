using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Options;

namespace EShop.Api.Https;

public static class HttpsExtensions
{
    public static IServiceCollection AddHttpsSupport(this IServiceCollection services)
    {
        services.AddOptions<HttpsOptions>()
            .BindConfiguration(HttpsOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<HttpsOptions>>((forwarded, https) =>
            {
                forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                forwarded.KnownProxies.Clear();
                forwarded.KnownIPNetworks.Clear();

                foreach (var proxy in https.Value.KnownProxies)
                {
                    forwarded.KnownProxies.Add(IPAddress.Parse(proxy));
                }

                foreach (var network in https.Value.KnownNetworks)
                {
                    forwarded.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
                }
            });

        services.AddOptions<HstsOptions>()
            .Configure<IOptions<HttpsOptions>>((hsts, https) =>
            {
                hsts.MaxAge = TimeSpan.FromDays(https.Value.HstsMaxAgeDays);
                hsts.IncludeSubDomains = false;
                hsts.Preload = false;
            });

        return services;
    }
}