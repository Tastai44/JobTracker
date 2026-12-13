using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace JobTracker.Infrastructure.Identity;

/// <summary>Settings for issuing and validating access tokens, bound from the <c>Jwt</c> configuration section.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>HMAC-SHA256 needs a key of at least 256 bits.</summary>
    public const int MinSigningKeyBytes = 32;

    public string Issuer { get; set; } = "";
    public string Audience { get; set; } = "";

    /// <summary>Secret used to sign tokens. Supply it from user secrets or an environment variable outside development.</summary>
    public string SigningKey { get; set; } = "";

    public int AccessTokenLifetimeMinutes { get; set; } = 60;

    public SymmetricSecurityKey GetSigningKey() => new(Encoding.UTF8.GetBytes(SigningKey));
}
