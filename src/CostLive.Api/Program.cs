using CostLive.Api.Auth;
using CostLive.Api.Data;
using CostLive.Api.Features;
using CostLive.Api.Live;
using CostLive.Api.Platform;
using CostLive.Api.Pricing;
using CostLive.Contracts;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Release step (spec 08 §10): apply migrations and exit.
if (MigrateCommand.Requested(args))
{
    await MigrateCommand.RunAsync(builder.Configuration);
    return;
}

var connectionString = builder.Configuration.GetConnectionString("Db")
    ?? throw new InvalidOperationException("ConnectionStrings:Db is not configured");

builder.Services.AddSingleton(TimeProvider.System);
// M11: tenant connections drop to the non-owner role with the caller's organization set (RLS); SystemDb is the owner.
SystemDb.AddDbContexts(builder.Services, builder.Configuration, connectionString);
builder.Services.Configure<LiveOptions>(builder.Configuration.GetSection(LiveOptions.Section));
builder.Services.AddSingleton<ProjectStateStore>();
builder.Services.AddSingleton<ConnectionRegistry>();
builder.Services.AddSingleton<BroadcastCoalescer>();
builder.Services.AddSingleton<LivePipeline>();
// M11 (spec 04 §6): refuses to start outside Development unless Auth:Mode=Oidc is configured. Before AddPlatform so
// the hub access filter runs ahead of the scale-out filters.
builder.AddCostLiveAuth();
builder.AddPlatform(); // M12: telemetry, Redis scale-out, health, rate limits, shutdown (Platform/)

builder.Services.ConfigureHttpJsonOptions(o => ContractJson.Configure(o.SerializerOptions));
builder.Services.AddProblemDetails();
builder.Services
    .AddSignalR(o =>
    {
        o.MaximumReceiveMessageSize = 32 * 1024 * 1024;
        o.KeepAliveInterval = TimeSpan.FromSeconds(15);
        o.ClientTimeoutInterval = TimeSpan.FromSeconds(60);
        o.EnableDetailedErrors = builder.Environment.IsDevelopment();
    })
    .AddJsonProtocol(o => ContractJson.Configure(o.PayloadSerializerOptions));

var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
    ?? builder.Configuration["Cors:Origins"]?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    await using var db = scope.ServiceProvider.GetRequiredService<SystemDb>().Create();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(db, app.Services.GetRequiredService<TimeProvider>());
}

app.UsePlatform();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
app.UseCostLiveAuth();       // M11: authentication, caller + tenant, authorization
app.UseProjectOwnership();   // M12 scale-out lease, after auth

app.MapGet("/api/health", async (SystemDb system, CancellationToken ct) =>
{
    await using var db = system.Create();
    var dbOk = await db.Database.CanConnectAsync(ct);
    return Results.Json(new { status = dbOk ? "ok" : "degraded", db = dbOk ? "ok" : "unreachable" },
        statusCode: dbOk ? 200 : 503);
}).AllowAnonymous();
app.MapPlatformEndpoints();
app.MapProjectEndpoints();
app.MapMappingEndpoints();
app.MapLibraryEndpoints();
app.MapRatesAndReportingEndpoints();   // M10: versions, rate import, milestones, export, benchmarks
app.MapAccountEndpoints();             // M11: sign-in, me, organizations, team, invites
app.MapDeviceEndpoints();              // M11: connector device tokens
app.MapSharingEndpoints();             // M11: share links, comments, rate proposals, overrides (UC8)
app.MapHub<LiveHub>(HubNames.Path).RequireAuthorization();
ProjectRouteGuard.Verify(app);         // every /api/projects/{id} route declares its ProjectAccess

app.Run();

public partial class Program;
