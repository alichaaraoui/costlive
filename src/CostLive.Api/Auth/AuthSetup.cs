using System.Security.Claims;
using System.Text;
using CostLive.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace CostLive.Api.Auth;

/// <summary>M11 composition (spec 04 §6): schemes, policies, caller resolution, tenancy, hub filter.</summary>
public static class AuthSetup
{
    private const string SelectorScheme = "CostLive";

    /// <summary>
    /// Validates the mode for the environment and registers everything. Call before <c>AddPlatform()</c> so the hub
    /// access filter runs before the scale-out filters (a refused call never takes a project lease).
    /// </summary>
    public static WebApplicationBuilder AddCostLiveAuth(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var services = builder.Services;
        var options = config.GetSection(AuthOptions.Section).Get<AuthOptions>() ?? new AuthOptions();
        if (string.IsNullOrWhiteSpace(options.Mode) && builder.Environment.IsDevelopment()) options.Mode = AuthOptions.DevMode;
        Validate(options, builder.Environment);

        services.Configure<AuthOptions>(config.GetSection(AuthOptions.Section));
        services.PostConfigure<AuthOptions>(o => o.Mode ??= options.Mode);
        services.Configure<AppOptions>(config.GetSection(AppOptions.Section));
        services.AddSingleton<CallerResolver>();
        services.AddSingleton<DevTokenIssuer>();
        services.AddSingleton<IInviteNotifier, LogInviteNotifier>();

        services.AddAuthentication(SelectorScheme)
            .AddPolicyScheme(SelectorScheme, "Bearer, device token or share link", o => o.ForwardDefaultSelector = ctx =>
                BearerToken.Read(ctx.Request) switch
                {
                    { } t when t.StartsWith(OpaqueTokens.DevicePrefix, StringComparison.Ordinal) => DeviceTokenHandler.SchemeName,
                    { } t when t.StartsWith(OpaqueTokens.SharePrefix, StringComparison.Ordinal) => ShareLinkHandler.SchemeName,
                    _ => JwtBearerDefaults.AuthenticationScheme,
                })
            .AddJwtBearer(o => ConfigureJwt(o, options, builder.Environment))
            .AddScheme<AuthenticationSchemeOptions, DeviceTokenHandler>(DeviceTokenHandler.SchemeName, null)
            .AddScheme<AuthenticationSchemeOptions, ShareLinkHandler>(ShareLinkHandler.SchemeName, null);

        services.AddAuthorization(Access.AddPolicies);
        services.Configure<HubOptions>(o => o.AddFilter<HubAccessFilter>());
        return builder;
    }

    /// <summary>Authentication, then the caller + tenant for the rest of the request, then authorization.</summary>
    public static WebApplication UseCostLiveAuth(this WebApplication app)
    {
        app.UseAuthentication();
        app.Use(async (ctx, next) =>
        {
            if (ctx.User.Identity?.IsAuthenticated == true)
            {
                var resolver = ctx.RequestServices.GetRequiredService<CallerResolver>();
                var caller = await resolver.ResolveAsync(ctx.User, ctx.Request.Headers[CallerResolver.OrgHeader].ToString(), ctx.RequestAborted);
                if (caller is null)
                {
                    await Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Unknown user",
                        detail: "Sign in again.").ExecuteAsync(ctx);
                    return;
                }
                Caller.Set(ctx, caller);
                using (TenantContext.Enter(caller.OrganizationId, caller.UserId))
                {
                    await next(ctx);
                }
                return;
            }
            await next(ctx);
        });
        app.UseAuthorization();
        return app;
    }

    public static void Validate(AuthOptions o, IHostEnvironment env)
    {
        if (o.IsDev)
        {
            if (!env.IsDevelopment())
                throw new InvalidOperationException("Auth:Mode=Dev only runs in the Development environment. Configure Auth:Mode=Oidc (spec 04 §6).");
            if (string.IsNullOrEmpty(o.Dev.SigningKey) || Encoding.UTF8.GetByteCount(o.Dev.SigningKey) < 32)
                throw new InvalidOperationException("Auth:Dev:SigningKey must be at least 32 bytes.");
            return;
        }
        if (o.IsOidc)
        {
            if (string.IsNullOrWhiteSpace(o.Authority) && string.IsNullOrWhiteSpace(o.MetadataAddress)
                && (string.IsNullOrWhiteSpace(o.JwksUri) || string.IsNullOrWhiteSpace(o.Issuer)))
                throw new InvalidOperationException("Auth:Mode=Oidc needs Auth:Authority (or Auth:MetadataAddress, or Auth:JwksUri + Auth:Issuer).");
            return;
        }
        throw new InvalidOperationException(
            $"CostLive API needs authentication outside Development: set Auth:Mode=Oidc with Auth:Authority (got \"{o.Mode}\"; spec 04 §6).");
    }

    private static void ConfigureJwt(JwtBearerOptions o, AuthOptions options, IHostEnvironment env)
    {
        o.MapInboundClaims = false;
        o.Events = new JwtBearerEvents
        {
            // Browsers can't set headers on WebSockets/SSE: SignalR sends the token as ?access_token= on /hubs.
            OnMessageReceived = ctx =>
            {
                ctx.Token = BearerToken.Read(ctx.Request);
                return Task.CompletedTask;
            },
        };

        if (options.IsDev)
        {
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = DevAuthOptions.Issuer,
                ValidAudience = DevAuthOptions.Audience,
                IssuerSigningKey = DevTokenIssuer.Key(options.Dev),
                NameClaimType = "name",
                ClockSkew = TimeSpan.FromMinutes(1),
            };
            return;
        }

        o.RequireHttpsMetadata = !env.IsDevelopment();
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateAudience = !string.IsNullOrWhiteSpace(options.Audience),
            ValidAudience = options.Audience,
            ValidateIssuer = true,
            ValidIssuer = string.IsNullOrWhiteSpace(options.Issuer) ? null : options.Issuer,
            NameClaimType = options.NameClaim,
            ClockSkew = TimeSpan.FromMinutes(1),
        };
        if (!string.IsNullOrWhiteSpace(options.Authority) || !string.IsNullOrWhiteSpace(options.MetadataAddress))
        {
            o.Authority = string.IsNullOrWhiteSpace(options.Authority) ? null : options.Authority;
            if (!string.IsNullOrWhiteSpace(options.MetadataAddress)) o.MetadataAddress = options.MetadataAddress;
            return;
        }

        // Plain JWKS (no discovery document), e.g. WorkOS's per-client JWKS URL.
        o.ConfigurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(
            options.JwksUri!, new JwksRetriever(options.Issuer!), new HttpDocumentRetriever { RequireHttps = o.RequireHttpsMetadata });
    }

    /// <summary>Builds an OIDC configuration from a bare JWKS document.</summary>
    private sealed class JwksRetriever(string issuer) : IConfigurationRetriever<OpenIdConnectConfiguration>
    {
        public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(string address, IDocumentRetriever retriever, CancellationToken cancel)
        {
            var json = await retriever.GetDocumentAsync(address, cancel);
            var keys = new JsonWebKeySet(json);
            var config = new OpenIdConnectConfiguration { Issuer = issuer, JsonWebKeySet = keys };
            foreach (var key in keys.GetSigningKeys()) config.SigningKeys.Add(key);
            return config;
        }
    }
}

/// <summary>Signs dev JWTs for <c>POST /api/dev/sign-in</c> and the tests (Dev mode only, spec 04 §6.1).</summary>
public sealed class DevTokenIssuer(IOptions<AuthOptions> options, TimeProvider clock)
{
    public static SymmetricSecurityKey Key(DevAuthOptions dev) => new(Encoding.UTF8.GetBytes(dev.SigningKey ?? ""));

    public (string Token, DateTimeOffset ExpiresAt) Issue(User user)
    {
        var o = options.Value;
        if (!o.IsDev) throw new InvalidOperationException("Dev tokens are only issued in Auth:Mode=Dev");
        var now = clock.GetUtcNow();
        var expires = now.AddHours(Math.Clamp(o.Dev.TokenHours, 1, 24 * 7));
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = DevAuthOptions.Issuer,
            Audience = DevAuthOptions.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime.AddSeconds(-5),
            Expires = expires.UtcDateTime,
            Subject = new ClaimsIdentity([new Claim("sub", user.Id.ToString()), new Claim("email", user.Email), new Claim("name", user.DisplayName)]),
            SigningCredentials = new SigningCredentials(Key(o.Dev), SecurityAlgorithms.HmacSha256),
        });
        return (token, expires);
    }
}

/// <summary>Delivers invite links (spec 04 §6.7). The default only logs; plug an email provider in here.</summary>
public interface IInviteNotifier
{
    Task InviteCreatedAsync(string organizationName, string email, string role, string url, CancellationToken ct);
}

public sealed class LogInviteNotifier(ILogger<LogInviteNotifier> log) : IInviteNotifier
{
    public Task InviteCreatedAsync(string organizationName, string email, string role, string url, CancellationToken ct)
    {
        log.LogInformation("Invite to {Organization} for {Email} as {Role}: {Url} (no email provider configured)", organizationName, email, role, url);
        return Task.CompletedTask;
    }
}
