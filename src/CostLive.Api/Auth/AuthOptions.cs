using System.Security.Cryptography;
using System.Text;

namespace CostLive.Api.Auth;

/// <summary>Spec 04 §6.6. Bound from the <c>Auth</c> section.</summary>
public sealed class AuthOptions
{
    public const string Section = "Auth";
    public const string DevMode = "Dev";
    public const string OidcMode = "Oidc";

    /// <summary><c>Dev</c> (Development only) or <c>Oidc</c>.</summary>
    public string? Mode { get; set; }

    /// <summary>OIDC issuer; discovery at <c>{Authority}/.well-known/openid-configuration</c>.</summary>
    public string? Authority { get; set; }
    /// <summary>Explicit discovery document URL when it isn't under the authority.</summary>
    public string? MetadataAddress { get; set; }
    /// <summary>Alternative to discovery: a plain JWKS URL, used with <see cref="Issuer"/>.</summary>
    public string? JwksUri { get; set; }
    /// <summary>Expected <c>iss</c>; defaults to the discovery document's issuer.</summary>
    public string? Issuer { get; set; }
    /// <summary>Expected <c>aud</c>; unset = not validated.</summary>
    public string? Audience { get; set; }
    /// <summary>Public client id the dashboard uses for authorization code + PKCE.</summary>
    public string? ClientId { get; set; }
    public string Scope { get; set; } = "openid profile email";
    public string EmailClaim { get; set; } = "email";
    public string NameClaim { get; set; } = "name";

    public DevAuthOptions Dev { get; set; } = new();

    public bool IsDev => string.Equals(Mode, DevMode, StringComparison.OrdinalIgnoreCase);
    public bool IsOidc => string.Equals(Mode, OidcMode, StringComparison.OrdinalIgnoreCase);
}

public sealed class DevAuthOptions
{
    public const string Issuer = "costlive-dev";
    public const string Audience = "costlive";

    /// <summary>HMAC key for dev tokens, at least 32 bytes. Development default lives in appsettings.Development.json.</summary>
    public string? SigningKey { get; set; }
    public int TokenHours { get; set; } = 12;
}

/// <summary><c>App</c> section: where the dashboard lives (base of invite and share links).</summary>
public sealed class AppOptions
{
    public const string Section = "App";
    public string PublicUrl { get; set; } = "http://localhost:5174";

    public string Link(string path) => $"{PublicUrl.TrimEnd('/')}/{path.TrimStart('/')}";
}

/// <summary>Opaque credentials: <c>cld_</c> device tokens, <c>cls_</c> share links, <c>cli_</c> invites. Stored as SHA-256 only.</summary>
public static class OpaqueTokens
{
    public const string DevicePrefix = "cld_";
    public const string SharePrefix = "cls_";
    public const string InvitePrefix = "cli_";

    /// <summary>A new token (prefix + 32 random bytes, base64url) and its stored hash and display prefix.</summary>
    public static (string Token, string Hash, string Display) Create(string prefix)
    {
        var token = prefix + Base64Url(RandomNumberGenerator.GetBytes(32));
        return (token, Hash(token), token[..(prefix.Length + 6)]);
    }

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
