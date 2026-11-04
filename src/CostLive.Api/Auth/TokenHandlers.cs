using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostLive.Api.Auth;

/// <summary>Where every credential travels: <c>Authorization: Bearer</c>, or <c>access_token</c> on hub requests.</summary>
public static class BearerToken
{
    public static string? Read(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return header["Bearer ".Length..].Trim();
        if (request.Path.StartsWithSegments("/hubs") && request.Query.TryGetValue("access_token", out var q) && !string.IsNullOrEmpty(q))
            return q.ToString();
        return null;
    }
}

/// <summary>Connector device tokens (<c>cld_…</c>, spec 04 §6.2). Revoked or unknown → 401.</summary>
public sealed class DeviceTokenHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, SystemDb system, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Device";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = BearerToken.Read(Request);
        if (token is null || !token.StartsWith(OpaqueTokens.DevicePrefix, StringComparison.Ordinal)) return AuthenticateResult.NoResult();

        var hash = OpaqueTokens.Hash(token);
        await using var db = system.Create();
        var device = await db.DeviceTokens.AsNoTracking().SingleOrDefaultAsync(d => d.TokenHash == hash, Context.RequestAborted);
        if (device is null) return AuthenticateResult.Fail("Unknown device token");
        if (device.RevokedAt is not null) return AuthenticateResult.Fail("This device token was revoked");

        var now = clock.GetUtcNow();
        if (device.LastUsedAt is null || now - device.LastUsedAt >= TimeSpan.FromMinutes(1))
            await db.DeviceTokens.Where(d => d.Id == device.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.LastUsedAt, now), Context.RequestAborted);

        List<Claim> claims =
        [
            new(CostLiveClaims.Kind, "device"),
            new(CostLiveClaims.Org, device.OrganizationId.ToString()),
            new(CostLiveClaims.Device, device.Id.ToString()),
            new(CostLiveClaims.Name, device.Name),
        ];
        if (device.ProjectId is { } p) claims.Add(new(CostLiveClaims.Project, p.ToString()));
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName));
    }
}

/// <summary>Contractor share links (<c>cls_…</c>, spec 04 §10). Revoked, expired or unknown → 401.</summary>
public sealed class ShareLinkHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, SystemDb system, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Share";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = BearerToken.Read(Request);
        if (token is null || !token.StartsWith(OpaqueTokens.SharePrefix, StringComparison.Ordinal)) return AuthenticateResult.NoResult();

        var hash = OpaqueTokens.Hash(token);
        await using var db = system.Create();
        var link = await db.ShareLinks.AsNoTracking().SingleOrDefaultAsync(l => l.TokenHash == hash, Context.RequestAborted);
        var now = clock.GetUtcNow();
        if (link is null) return AuthenticateResult.Fail("Unknown share link");
        if (link.RevokedAt is not null) return AuthenticateResult.Fail("This share link was revoked");
        if (link.ExpiresAt is { } exp && exp <= now) return AuthenticateResult.Fail("This share link has expired");

        if (link.LastUsedAt is null || now - link.LastUsedAt >= TimeSpan.FromMinutes(1))
            await db.ShareLinks.Where(l => l.Id == link.Id).ExecuteUpdateAsync(s => s.SetProperty(l => l.LastUsedAt, now), Context.RequestAborted);

        List<Claim> claims =
        [
            new(CostLiveClaims.Kind, "share"),
            new(CostLiveClaims.Org, link.OrganizationId.ToString()),
            new(CostLiveClaims.Project, link.ProjectId.ToString()),
            new(CostLiveClaims.Share, link.Id.ToString()),
            new(CostLiveClaims.Name, link.Label),
            new(CostLiveClaims.CanComment, link.CanComment ? "true" : "false"),
            new(CostLiveClaims.CanPropose, link.CanProposeRates ? "true" : "false"),
        ];
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName));
    }
}
