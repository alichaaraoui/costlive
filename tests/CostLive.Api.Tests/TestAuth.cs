using System.Net.Http.Headers;
using CostLive.Api.Auth;
using CostLive.Api.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CostLive.Api.Tests;

/// <summary>M11: tests sign in with dev tokens minted by the host's own <see cref="DevTokenIssuer"/>.</summary>
internal static class TestAuth
{
    /// <summary>A dev token for a user that exists in the host's database (default: Demo Firm's owner).</summary>
    public static string TokenFor(this WebApplicationFactory<Program> factory, Guid? userId = null)
    {
        var id = userId ?? DbSeeder.DemoUserId;
        using var db = factory.Services.GetRequiredService<SystemDb>().Create();
        var user = db.Users.AsNoTracking().Single(u => u.Id == id);
        return factory.Services.GetRequiredService<DevTokenIssuer>().Issue(user).Token;
    }

    /// <summary>An HttpClient carrying <paramref name="token"/> (default: the Demo Firm owner's).</summary>
    public static HttpClient AuthedClient(this WebApplicationFactory<Program> factory, string? token = null)
    {
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token ?? factory.TokenFor());
        return http;
    }

    public static HttpClient ClientAs(this WebApplicationFactory<Program> factory, Guid userId) => factory.AuthedClient(factory.TokenFor(userId));

    /// <summary>A second tenant: a new organization with one user in <paramref name="role"/>. Written through the owner connection.</summary>
    public static async Task<(Guid OrgId, Guid UserId)> CreateOrganizationAsync(this WebApplicationFactory<Program> factory, string role = "owner")
    {
        await using var db = factory.Services.GetRequiredService<SystemDb>().Create();
        var now = DateTimeOffset.UtcNow;
        var org = new Organization { Id = Guid.CreateVersion7(), Name = $"Other Firm {Guid.NewGuid():N}"[..20], Slug = $"other-{Guid.NewGuid():N}", CreatedAt = now };
        var user = new User { Id = Guid.CreateVersion7(), Email = $"{Guid.NewGuid():N}@other.test", DisplayName = "Olive Other", CreatedAt = now };
        db.Organizations.Add(org);
        db.Users.Add(user);
        db.OrganizationMembers.Add(new OrganizationMember { OrganizationId = org.Id, UserId = user.Id, Role = role, CreatedAt = now });
        await db.SaveChangesAsync();
        return (org.Id, user.Id);
    }

    /// <summary>Adds an existing user to an organization with a role.</summary>
    public static async Task<Guid> AddMemberAsync(this WebApplicationFactory<Program> factory, Guid orgId, string role)
    {
        await using var db = factory.Services.GetRequiredService<SystemDb>().Create();
        var user = new User { Id = Guid.CreateVersion7(), Email = $"{Guid.NewGuid():N}@member.test", DisplayName = $"Test {role}", CreatedAt = DateTimeOffset.UtcNow };
        db.Users.Add(user);
        db.OrganizationMembers.Add(new OrganizationMember { OrganizationId = orgId, UserId = user.Id, Role = role, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        return user.Id;
    }
}
