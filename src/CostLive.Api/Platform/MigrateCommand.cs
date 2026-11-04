using CostLive.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Platform;

/// <summary>
/// <c>dotnet CostLive.Api.dll --migrate</c>: apply pending EF migrations and exit (spec 08 §10). Deploys run it as a
/// one-off ECS task from the same image before the API service moves to the new image. Never seeds demo data.
/// </summary>
public static class MigrateCommand
{
    public const string Flag = "--migrate";

    public static bool Requested(string[] args) => args.Contains(Flag, StringComparer.Ordinal);

    public static async Task RunAsync(IConfiguration config)
    {
        var connectionString = config.GetConnectionString("Db")
            ?? throw new InvalidOperationException("ConnectionStrings:Db is not configured");
        var options = new DbContextOptionsBuilder<CostLiveDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var db = new CostLiveDbContext(options);
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        Console.WriteLine(pending.Count == 0 ? "Database is up to date." : $"Applying {pending.Count} migration(s): {string.Join(", ", pending)}");
        await db.Database.MigrateAsync();
        Console.WriteLine("Migrations applied.");
    }
}
