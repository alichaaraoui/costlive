using System.Net;
using System.Reflection;
using System.Threading.RateLimiting;
using CostLive.Api.Pricing;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.StackExchangeRedis;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StackExchange.Redis;

namespace CostLive.Api.Platform;

/// <summary>
/// M12 platform wiring (spec 08 §7–10): logging, OpenTelemetry, Redis backplane + project ownership, health checks,
/// rate limiting, request limits, forwarded headers, graceful shutdown, connector release endpoint.
/// Everything is opt-in by configuration except the cheap parts (metrics instruments, health endpoints); a
/// Development run with no extra configuration behaves exactly as before.
/// </summary>
public static class PlatformExtensions
{
    public static WebApplicationBuilder AddPlatform(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var services = builder.Services;

        services.Configure<RedisOptions>(config.GetSection(RedisOptions.Section));
        services.Configure<TelemetryOptions>(config.GetSection(TelemetryOptions.Section));
        services.Configure<RateLimitingOptions>(config.GetSection(RateLimitingOptions.Section));
        services.Configure<RequestLimitsOptions>(config.GetSection(RequestLimitsOptions.Section));
        services.Configure<ForwardedHeadersSettings>(config.GetSection(ForwardedHeadersSettings.Section));
        services.Configure<ConnectorReleaseOptions>(config.GetSection(ConnectorReleaseOptions.Section));

        AddLogging(builder);
        AddTelemetry(builder);
        var redis = AddScaleOut(builder);
        AddHealth(builder, redis);
        AddRateLimiting(builder);
        AddRequestLimits(builder);
        AddForwardedHeaders(builder);

        services.AddSingleton<ShutdownCoordinator>();
        services.AddHostedService(sp => sp.GetRequiredService<ShutdownCoordinator>());
        services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(config.GetValue("Shutdown:TimeoutSeconds", 20)));
        return builder;
    }

    /// <summary>Middleware, in order: forwarded headers, HSTS, body limits, rate limiter. Project ownership is separate
    /// (<see cref="UseProjectOwnership"/>) so it runs after authentication (M11): a refused caller never takes a lease.</summary>
    public static WebApplication UsePlatform(this WebApplication app)
    {
        if (app.Services.GetRequiredService<IOptions<ForwardedHeadersSettings>>().Value.Enabled) app.UseForwardedHeaders();
        if (!app.Environment.IsDevelopment()) app.UseHsts();

        var limits = app.Services.GetRequiredService<IOptions<RequestLimitsOptions>>().Value;
        app.Use((ctx, next) =>
        {
            var max = ctx.Request.Path.StartsWithSegments("/hubs") ? limits.MaxHubBodyBytes : limits.MaxRestBodyBytes;
            if (ctx.Request.ContentLength > max)
                return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Request body too large",
                    detail: $"The limit is {max:N0} bytes.").ExecuteAsync(ctx);
            if (ctx.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature) feature.MaxRequestBodySize = max;
            return next(ctx);
        });

        if (RateLimitingEnabled(app.Configuration, app.Environment)) app.UseRateLimiter();
        return app;
    }

    /// <summary>Spec 08 §7: REST writes to a project need its lease (only with Redis).</summary>
    public static WebApplication UseProjectOwnership(this WebApplication app)
    {
        if (app.Services.GetRequiredService<IOptions<RedisOptions>>().Value.Enabled) app.UseMiddleware<ProjectOwnershipMiddleware>();
        return app;
    }

    public static WebApplication MapPlatformEndpoints(this WebApplication app)
    {
        app.MapHealthEndpoints();
        app.MapConnectorReleaseEndpoint();
        return app;
    }

    private static void AddLogging(WebApplicationBuilder builder)
    {
        if (builder.Environment.IsDevelopment()) return;
        // One JSON object per line: Container Apps / Log Analytics parse it into columns.
        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole(o =>
        {
            o.IncludeScopes = true;
            o.UseUtcTimestamp = true;
            o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        });
    }

    private static void AddTelemetry(WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection(TelemetryOptions.Section).Get<TelemetryOptions>() ?? new TelemetryOptions();
        var endpoint = string.IsNullOrWhiteSpace(options.OtlpEndpoint) ? builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] : options.OtlpEndpoint;
        var protocolName = builder.Configuration["OTEL_EXPORTER_OTLP_PROTOCOL"] ?? options.OtlpProtocol;

        // Instruments exist always (tests read them with a MeterListener); exporting needs an endpoint.
        builder.Services.AddSingleton<CostLiveMetrics>();
        builder.Services.Configure<HubOptions>(o => o.AddFilter<TelemetryHubFilter>());
        if (string.IsNullOrWhiteSpace(endpoint)) return;

        var version = typeof(PlatformExtensions).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r
                .AddService(options.ServiceName, serviceVersion: version, serviceInstanceId: Environment.MachineName)
                .AddAttributes([new("deployment.environment.name", builder.Environment.EnvironmentName)]))
            .WithTracing(t => t
                .AddAspNetCoreInstrumentation(o => o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/api/health"))
                .AddHttpClientInstrumentation()
                .AddSource("Microsoft.AspNetCore.SignalR.Server") // one span per hub method invocation (.NET 9+)
                .AddSource("Npgsql")                              // every SQL command, EF Core included
                .AddSource(CostLiveMetrics.MeterName))
            .WithMetrics(m => m
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(CostLiveMetrics.MeterName, "Npgsql", "Microsoft.AspNetCore.Http.Connections",
                    "Microsoft.AspNetCore.Server.Kestrel", "Microsoft.AspNetCore.RateLimiting"))
            .UseOtlpExporter(
                protocolName.Equals("http/protobuf", StringComparison.OrdinalIgnoreCase) ? OtlpExportProtocol.HttpProtobuf : OtlpExportProtocol.Grpc,
                new Uri(endpoint));
    }

    /// <summary>Redis backplane + project ownership lease, or the single-instance default.</summary>
    private static Lazy<Task<IConnectionMultiplexer>>? AddScaleOut(WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection(RedisOptions.Section).Get<RedisOptions>() ?? new RedisOptions();
        if (!options.Enabled)
        {
            builder.Services.AddSingleton<IProjectOwnership, SingleInstanceOwnership>();
            return null;
        }

        var redisConfig = ConfigurationOptions.Parse(options.ConnectionString!);
        redisConfig.AbortOnConnectFail = false; // start even if Redis is briefly down; readiness reports it
        var multiplexer = new Lazy<Task<IConnectionMultiplexer>>(
            async () => await ConnectionMultiplexer.ConnectAsync(redisConfig));

        builder.Services.AddSingleton(_ => multiplexer.Value.GetAwaiter().GetResult());
        builder.Services.AddSignalR().AddStackExchangeRedis(o =>
        {
            o.Configuration.ChannelPrefix = RedisChannel.Literal($"{options.KeyPrefix}:signalr");
            o.ConnectionFactory = _ => multiplexer.Value;
        });
        builder.Services.AddSingleton<RedisProjectOwnership>();
        builder.Services.AddSingleton<IProjectOwnership>(sp => sp.GetRequiredService<RedisProjectOwnership>());
        builder.Services.AddHostedService<ProjectLeaseRenewer>();
        builder.Services.Configure<HubOptions>(o => o.AddFilter<OwnershipHubFilter>());
        return multiplexer;
    }

    private static void AddHealth(WebApplicationBuilder builder, Lazy<Task<IConnectionMultiplexer>>? redis)
    {
        var checks = builder.Services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("db", tags: [HealthEndpoints.ReadyTag])
            .AddCheck<ShutdownHealthCheck>("shutdown", tags: [HealthEndpoints.ReadyTag]);
        if (redis is not null) checks.AddCheck<RedisHealthCheck>("redis", tags: [HealthEndpoints.ReadyTag]);
    }

    internal static bool RateLimitingEnabled(IConfiguration config, IHostEnvironment env) =>
        config.GetSection(RateLimitingOptions.Section).Get<RateLimitingOptions>()?.Enabled ?? !env.IsDevelopment();

    private static void AddRateLimiting(WebApplicationBuilder builder)
    {
        if (!RateLimitingEnabled(builder.Configuration, builder.Environment)) return;
        var o = builder.Configuration.GetSection(RateLimitingOptions.Section).Get<RateLimitingOptions>() ?? new RateLimitingOptions();
        var window = TimeSpan.FromSeconds(Math.Max(1, o.WindowSeconds));

        builder.Services.AddRateLimiter(r =>
        {
            r.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            r.OnRejected = (ctx, _) =>
            {
                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    ctx.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            };
            r.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
            {
                var path = ctx.Request.Path;
                var client = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                if (path.StartsWithSegments("/api/health")) return RateLimitPartition.GetNoLimiter("health");
                // Every SignalR connection attempt starts with negotiate (WebSockets, SSE and long polling alike).
                if (path.StartsWithSegments("/hubs") && path.Value!.EndsWith("/negotiate", StringComparison.Ordinal))
                    return FixedWindow($"hub:{client}", o.HubConnectsPerWindow, window);
                if (path.StartsWithSegments("/api")) return FixedWindow($"rest:{client}", o.RestPermitsPerWindow, window);
                return RateLimitPartition.GetNoLimiter("other");
            });
        });
    }

    private static RateLimitPartition<string> FixedWindow(string key, int permits, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, permits),
            Window = window,
            QueueLimit = 0,
        });

    private static void AddRequestLimits(WebApplicationBuilder builder)
    {
        var limits = builder.Configuration.GetSection(RequestLimitsOptions.Section).Get<RequestLimitsOptions>() ?? new RequestLimitsOptions();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Limits.MaxRequestBodySize = Math.Max(limits.MaxHubBodyBytes, limits.MaxRestBodyBytes);
            k.Limits.MaxRequestHeadersTotalSize = 32 * 1024;
            k.AddServerHeader = false;
        });
    }

    private static void AddForwardedHeaders(WebApplicationBuilder builder)
    {
        var s = builder.Configuration.GetSection(ForwardedHeadersSettings.Section).Get<ForwardedHeadersSettings>() ?? new ForwardedHeadersSettings();
        builder.Services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.ForwardLimit = Math.Max(1, s.ForwardLimit);
            // Container Apps ingress addresses aren't fixed; the API has no public ingress of its own (spec 08 §10),
            // so only our proxies can reach it and ForwardLimit bounds how many hops are believed.
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });
    }

    /// <summary>Spec 08 §7: REST writes to a project need its lease; reads on a non-owner come fresh from Postgres.</summary>
    private sealed class ProjectOwnershipMiddleware(RequestDelegate next, IProjectOwnership ownership, ProjectStateStore store)
    {
        public async Task InvokeAsync(HttpContext ctx)
        {
            if (ProjectIdFromPath(ctx.Request.Path) is { } projectId)
            {
                if (HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method))
                {
                    if (!ownership.IsOwnedHere(projectId)) store.Evict(projectId);
                }
                else if (!await ownership.TryAcquireAsync(projectId, ctx.RequestAborted))
                {
                    ctx.Response.Headers.RetryAfter = "5";
                    await Results.Problem(statusCode: (int)HttpStatusCode.ServiceUnavailable,
                        title: "Project is live on another server instance",
                        detail: OwnershipHubFilter.OwnedElsewhereMessage(projectId)).ExecuteAsync(ctx);
                    return;
                }
            }
            await next(ctx);
        }

        internal static Guid? ProjectIdFromPath(PathString path)
        {
            if (!path.StartsWithSegments("/api/projects", out var rest) || !rest.HasValue) return null;
            var segment = rest.Value!.TrimStart('/').Split('/', 2)[0];
            return Guid.TryParse(segment, out var id) ? id : null;
        }
    }
}
