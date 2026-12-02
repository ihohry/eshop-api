using System.ComponentModel.DataAnnotations;
using System.Net;

namespace EShop.Api.Https;

public sealed class HttpsOptions : IValidatableObject
{
    public const string SectionName = "Https";

    public bool TrustForwardedHeaders { get; init; }

    public string[] KnownProxies { get; init; } = [];

    public string[] KnownNetworks { get; init; } = [];

    [Range(1, 730)]
    public int HstsMaxAgeDays { get; init; } = 365;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (TrustForwardedHeaders && KnownProxies.Length == 0 && KnownNetworks.Length == 0)
        {
            yield return new ValidationResult(
                "Forwarded headers are trusted, but no known proxy or network is configured.",
                [nameof(TrustForwardedHeaders)]);
        }

        foreach (var proxy in KnownProxies)
        {
            if (!IPAddress.TryParse(proxy, out _))
            {
                yield return new ValidationResult(
                    $"'{proxy}' is not a valid IP address.",
                    [nameof(KnownProxies)]);
            }
        }

        foreach (var network in KnownNetworks)
        {
            if (!IPNetwork.TryParse(network, out _))
            {
                yield return new ValidationResult(
                    $"'{network}' is not a valid network in CIDR notation.",
                    [nameof(KnownNetworks)]);
            }
        }
    }
}