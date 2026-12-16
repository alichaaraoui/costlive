using System.Net;
using System.Net.Http.Json;
using CostLive.Api.Data;
using CostLive.Api.Features;
using CostLive.Contracts;
using Microsoft.EntityFrameworkCore;

namespace CostLive.Api.Tests;

/// <summary>V4 P1: DELETE /api/projects/{id}, owner only, cascades every project table, keeps an audit entry.</summary>
[Collection(ApiCollection.Name)]
public sealed class ProjectDeleteApiTests(ApiFactory factory)
{
    private readonly HttpClient _owner = factory.AuthedClient();

    [Fact]
    public async Task Owner_deletes_a_project_and_everything_under_it()
    {
        var projectId = await CreateProjectWithModelAsync();

        var response = await _owner.DeleteAsync($"/api/projects/{projectId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _owner.GetAsync($"/api/projects/{projectId}")).StatusCode);
        var summaries = await _owner.GetFromJsonAsync<List<ProjectSummary>>("/api/projects", ContractJson.Options);
        Assert.DoesNotContain(summaries!, p => p.Id == projectId);
        Assert.Equal(0, await factory.WithDbAsync(db => db.Models.CountAsync(m => m.ProjectId == projectId)));
        Assert.Equal(0, await factory.WithDbAsync(db => db.Elements.CountAsync(e => e.ProjectId == projectId)));
        Assert.Equal(1, await factory.WithDbAsync(db =>
            db.AuditLog.CountAsync(a => a.Entity == "project" && a.EntityId == projectId.ToString() && a.Action == "delete")));
    }

    [Theory]
    [InlineData("architect")]
    [InlineData("viewer")]
    public async Task Only_the_owner_may_delete(string role)
    {
        var projectId = await CreateProjectWithModelAsync();
        var member = factory.ClientAs(await factory.AddMemberAsync(DbSeeder.DemoOrgId, role));

        var response = await member.DeleteAsync($"/api/projects/{projectId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _owner.GetAsync($"/api/projects/{projectId}")).StatusCode);
    }

    [Fact]
    public async Task Another_firms_owner_sees_no_project()
    {
        var projectId = await CreateProjectWithModelAsync();
        var (_, otherOwner) = await factory.CreateOrganizationAsync();

        var response = await factory.ClientAs(otherOwner).DeleteAsync($"/api/projects/{projectId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _owner.GetAsync($"/api/projects/{projectId}")).StatusCode);
    }

    private async Task<Guid> CreateProjectWithModelAsync()
    {
        var response = await _owner.PostAsJsonAsync("/api/projects",
            new CreateProject($"Delete {Guid.NewGuid():N}", "test", ApiFactory.CharlotteFactorId, DbSeeder.SampleLibraryId, 1_000_000m),
            ContractJson.Options);
        response.EnsureSuccessStatusCode();
        var projectId = (await response.Content.ReadFromJsonAsync<ProjectDetail>(ContractJson.Options))!.Id;

        await factory.WithDbAsync(async db =>
        {
            var modelId = Guid.CreateVersion7();
            db.Models.Add(new ModelEntity { Id = modelId, ProjectId = projectId, ModelKey = "m", Title = "Office.rvt", LastSeenAt = DateTimeOffset.UtcNow });
            db.Elements.Add(new ElementEntity
            {
                ModelId = modelId, Key = "w1", ProjectId = projectId, ElementId = 1, Category = Categories.Walls,
                FamilyName = "Basic Wall", TypeName = "Generic 8\"", OptionKind = nameof(DesignOptionKind.Main),
            });
            return await db.SaveChangesAsync();
        });
        return projectId;
    }
}
