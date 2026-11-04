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

// Prototype has no auth (spec 04 §6): refuse to run anywhere but Development.
if (!builder.Environment.IsDevelopment() && !builder.Configuration.GetValue<bool>("Auth:Configured"))
    throw new InvalidOperationException("CostLive API has no authentication yet and only runs in the Development environment.");

var connectionString = builder.Configuration.GetConnectionString("Db")
    ?? throw new InvalidOperationException("ConnectionStrings:Db is not configured");

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContextFactory<CostLiveDbContext>(o => o.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());
builder.Services.Configure<LiveOptions>(builder.Configuration.GetSection(LiveOptions.Section));
builder.Services.AddSingleton<ProjectStateStore>();
builder.Services.AddSingleton<ConnectionRegistry>();
builder.Services.AddSingleton<BroadcastCoalescer>();
builder.Services.AddSingleton<LivePipeline>();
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
    await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<CostLiveDbContext>>().CreateDbContextAsync();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(db, app.Services.GetRequiredService<TimeProvider>());
}

app.UsePlatform();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();

app.MapGet("/api/health", async (CostLiveDbContext db, CancellationToken ct) =>
{
    var dbOk = await db.Database.CanConnectAsync(ct);
    return Results.Json(new { status = dbOk ? "ok" : "degraded", db = dbOk ? "ok" : "unreachable" },
        statusCode: dbOk ? 200 : 503);
});
app.MapPlatformEndpoints();
app.MapProjectEndpoints();
app.MapMappingEndpoints();
app.MapLibraryEndpoints();
app.MapRatesAndReportingEndpoints();   // M10: versions, rate import, milestones, export, benchmarks
app.MapHub<LiveHub>(HubNames.Path);

app.Run();

public partial class Program;
