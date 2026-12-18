using System.ComponentModel.DataAnnotations;

namespace EShop.Infrastructure.Identity;

public sealed class JwtOptions : IValidatableObject
{
    public const string SectionName = "Identity:Jwt";

    [Required]
    public string Issuer { get; set; } = "eshop-api";

    [Required]
    public string Audience { get; set; } = "eshop-api";

    // No default on purpose: the key is a secret and must come from user-secrets or an environment variable.
    // 43 characters is the length of 32 random bytes in base64 without padding, the 256 bits that HS256 needs.
    // Generate a key with: openssl rand -base64 48
    [Required, MinLength(43)]
    public string SigningKey { get; set; } = string.Empty;

    [Range(1, 1440)]
    public int AccessTokenMinutes { get; set; } = 15;

    [Range(1, 90)]
    public int RefreshTokenDays { get; set; } = 7;

    [Range(1, 365)]
    public int RefreshTokenMaxDays { get; set; } = 30;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (RefreshTokenMaxDays < RefreshTokenDays)
        {
            yield return new ValidationResult(
                $"{nameof(RefreshTokenMaxDays)} must not be smaller than {nameof(RefreshTokenDays)}.",
                [nameof(RefreshTokenMaxDays)]);
        }
    }
}