using System.Data.Common;
using System.Text.RegularExpressions;
using CostLive.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace CostLive.Api.Auth;

/// <summary>
/// The organization (and user) the current request or hub invocation acts for (spec 04 §6.4). Ambient through
/// <see cref="AsyncLocal{T}"/> so singletons (the pipeline, the state store) open connections for the right tenant.
/// </summary>
public static class TenantContext
{
    private static readonly AsyncLocal<Scope?> Current = new();

    public static Guid? OrganizationId => Current.Value?.OrganizationId;
    public static Guid? UserId => Current.Value?.UserId;

    /// <summary>Acts for <paramref name="organizationId"/> until disposed (restores the previous scope).</summary>
    public static IDisposable Enter(Guid? organizationId, Guid? userId = null)
    {
        var previous = Current.Value;
        Current.Value = new Scope(organizationId, userId);
        return new Restore(previous);
    }

    private sealed record Scope(Guid? OrganizationId, Guid? UserId);

    private sealed class Restore(Scope? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}

/// <summary>
/// Every connection the app opens drops to the non-owner role and carries the tenant, so Postgres row-level security
/// applies (spec 03 §5). A connection opened outside any tenant sees no tenant rows.
/// </summary>
public sealed partial class TenantConnectionInterceptor(string? appRole) : DbConnectionInterceptor
{
    private readonly string? _role = Validate(appRole);

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var batch = Batch((NpgsqlConnection)connection);
        batch.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var batch = Batch((NpgsqlConnection)connection);
        await batch.ExecuteNonQueryAsync(cancellationToken);
    }

    private NpgsqlBatch Batch(NpgsqlConnection connection)
    {
        var batch = new NpgsqlBatch(connection);
        if (_role is not null) batch.BatchCommands.Add(new NpgsqlBatchCommand($"SET ROLE \"{_role}\""));
        var set = new NpgsqlBatchCommand("SELECT set_config('app.organization_id', $1, false), set_config('app.user_id', $2, false)");
        set.Parameters.Add(new NpgsqlParameter { Value = TenantContext.OrganizationId?.ToString() ?? "" });
        set.Parameters.Add(new NpgsqlParameter { Value = TenantContext.UserId?.ToString() ?? "" });
        batch.BatchCommands.Add(set);
        return batch;
    }

    private static string? Validate(string? role)
    {
        if (string.IsNullOrWhiteSpace(role)) return null;
        if (!RoleName().IsMatch(role)) throw new InvalidOperationException($"Database:AppRole \"{role}\" is not a plain role name");
        return role;
    }

    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$")]
    private static partial Regex RoleName();
}

/// <summary>
/// Contexts that run as the login role (the table owner), so RLS does not apply: migrations, seeding and identity
/// lookups that happen before the tenant is known (spec 04 §6.4). A separate pool (Application Name) keeps these
/// connections apart from tenant connections.
/// </summary>
public sealed class SystemDb
{
    private readonly DbContextOptions<CostLiveDbContext> _options;

    public SystemDb(string connectionString)
    {
        var cs = new NpgsqlConnectionStringBuilder(connectionString) { ApplicationName = "costlive-system" }.ConnectionString;
        _options = new DbContextOptionsBuilder<CostLiveDbContext>().UseNpgsql(cs).UseSnakeCaseNamingConvention().Options;
    }

    public CostLiveDbContext Create() => new(_options);

    public static void AddDbContexts(IServiceCollection services, IConfiguration config, string connectionString)
    {
        var appRole = config.GetValue<string?>("Database:AppRole", "costlive_app");
        var interceptor = new TenantConnectionInterceptor(appRole);
        services.AddDbContextFactory<CostLiveDbContext>(o => o.UseNpgsql(connectionString).UseSnakeCaseNamingConvention().AddInterceptors(interceptor));
        services.AddSingleton(new SystemDb(connectionString));
    }
}
