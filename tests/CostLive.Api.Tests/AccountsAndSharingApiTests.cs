using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CostLive.Api.Auth;
using CostLive.Api.Data;
using CostLive.Api.Features;
using CostLive.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using static CostLive.Api.Tests.PlatformTestKit;

namespace CostLive.Api.Tests;

/// <summary>M11: accounts, tenancy, roles, RLS, device tokens and contractor sharing (spec 04 §6, §10).</summary>
[Collection(ApiCollection.Name)]
public sealed class AccountsAndSharingApiTests(ApiFactory factory)
{
    private readonly HttpClient _owner = factory.AuthedClient();

    // --- sign-in -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Requests_without_a_credential_are_401_except_public_endpoints()
    {
        var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"/api/projects/{DbSeeder.DemoProjectId}/estimate")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/location-factors")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/api/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/api/health/live")).StatusCode);

        var config = await anon.GetFromJsonAsync<AuthConfig>("/api/auth/config", ContractJson.Options);
        Assert.Equal("dev", config!.Mode);

        var hub = factory.CreateHubConnection("not-a-token");
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => hub.StartAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
    }

    [Fact]
    public async Task Dev_sign_in_lists_seeded_users_and_issues_a_token()
    {
        var anon = factory.CreateClient();
        var users = await anon.GetFromJsonAsync<List<DevUser>>("/api/dev/users", ContractJson.Options);
        Assert.Contains(users!, u => u is { Email: DbSeeder.DemoUserEmail, Role: "owner", OrganizationName: "Demo Firm" });
        Assert.Contains(users!, u => u is { Email: DbSeeder.DemoArchitectEmail, Role: "architect" });

        var signIn = await anon.PostAsJsonAsync("/api/dev/sign-in", new DevSignIn(DbSeeder.DemoArchitectEmail), ContractJson.Options);
        var result = (await signIn.Content.ReadFromJsonAsync<DevSignInResult>(ContractJson.Options))!;
        Assert.Equal(DbSeeder.DemoArchitectId, result.User.Id);

        var me = await factory.AuthedClient(result.AccessToken).GetFromJsonAsync<Me>("/api/me", ContractJson.Options);
        Assert.Equal(("Demo Firm", "architect"), (me!.Organization!.Name, me.Organization.Role));

        Assert.Equal(HttpStatusCode.NotFound, (await anon.PostAsJsonAsync("/api/dev/sign-in", new DevSignIn("nobody@nowhere.test"))).StatusCode);
    }

    [Fact]
    public void Dev_mode_is_refused_outside_development_and_production_needs_oidc()
    {
        var production = new FakeEnv("Production");
        Assert.Throws<InvalidOperationException>(() => AuthSetup.Validate(new AuthOptions { Mode = "Dev", Dev = new() { SigningKey = new string('k', 40) } }, production));
        Assert.Throws<InvalidOperationException>(() => AuthSetup.Validate(new AuthOptions(), production));
        Assert.Throws<InvalidOperationException>(() => AuthSetup.Validate(new AuthOptions { Mode = "Oidc" }, production));
        AuthSetup.Validate(new AuthOptions { Mode = "Oidc", Authority = "https://auth.example.test" }, production);
        AuthSetup.Validate(new AuthOptions { Mode = "Oidc", JwksUri = "https://api.example.test/jwks", Issuer = "https://api.example.test" }, production);

        using var dev = factory.WithWebHostBuilder(b => b.UseEnvironment("Staging").UseSetting("Auth:Mode", "Dev"));
        Assert.ThrowsAny<Exception>(() => dev.Server);
    }

    // --- tenant isolation ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Another_organization_gets_404_on_every_project_route()
    {
        var projectId = await CreateProjectAsync(_owner);
        await using (var connector = await factory.ConnectorAsync(projectId))
            await connector.InvokeAsync<PushAck>(HubNames.PushSnapshot, Snapshot(projectId));
        var milestone = await (await _owner.PostAsJsonAsync($"/api/projects/{projectId}/milestones", new { name = "SD", stage = "SchematicDesign" }))
            .Content.ReadFromJsonAsync<JsonElement>();

        var (_, otherUser) = await factory.CreateOrganizationAsync();
        var other = factory.ClientAs(otherUser);
        var p = $"/api/projects/{projectId}";

        foreach (var path in new[]
        {
            p, $"{p}/estimate", $"{p}/timeline", $"{p}/markups", $"{p}/mapping-rules", $"{p}/milestones",
            $"{p}/milestones/{milestone.GetProperty("id").GetGuid()}/estimate", $"{p}/milestones/compare?a=current&b=current",
            $"{p}/export?format=xlsx", $"{p}/benchmark", $"{p}/library-versions", $"{p}/share-links", $"{p}/comments",
            $"{p}/rate-proposals", $"{p}/rate-overrides",
        })
            Assert.True((await other.GetAsync(path)).StatusCode == HttpStatusCode.NotFound, $"GET {path} should be 404");

        Assert.Equal(HttpStatusCode.NotFound, (await other.PatchAsJsonAsync(p, new { name = "Hijacked" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"{p}/markups", Array.Empty<MarkupDto>())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync($"{p}/mapping-rules",
            new CreateMappingRule("Walls", "SIP Panel 6in", "B2010.20", "Area"), ContractJson.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync($"{p}/share-links", new CreateShareLink("x", 7, true, true))).StatusCode);

        var list = await other.GetFromJsonAsync<List<ProjectSummary>>("/api/projects", ContractJson.Options);
        Assert.DoesNotContain(list!, x => x.Id == projectId || x.Id == DbSeeder.DemoProjectId);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/projects/{DbSeeder.DemoProjectId}")).StatusCode);
        Assert.Equal("Demo Building", (await _owner.GetFromJsonAsync<ProjectDetail>($"/api/projects/{DbSeeder.DemoProjectId}", ContractJson.Options))!.Name);
    }

    [Fact]
    public async Task Another_organization_cannot_see_libraries_or_imports()
    {
        var (otherOrg, otherUser) = await factory.CreateOrganizationAsync();
        var other = factory.ClientAs(otherUser);

        // Org B's own library: invisible to Demo Firm.
        var libId = Guid.CreateVersion7();
        await factory.WithDbAsync(async db =>
        {
            db.CostLibraries.Add(new CostLibrary { Id = libId, OrganizationId = otherOrg, Name = "Other rates", Source = "firm", CreatedAt = DateTimeOffset.UtcNow });
            db.CostLibraryVersions.Add(new CostLibraryVersion { Id = Guid.CreateVersion7(), CostLibraryId = libId, Version = 1, CostIndexDate = new(2026, 1, 1), SourceNote = "x", CreatedAt = DateTimeOffset.UtcNow });
            return await db.SaveChangesAsync();
        });
        Assert.Contains((await other.GetFromJsonAsync<List<CostLibraryDto>>("/api/cost-libraries", ContractJson.Options))!, l => l.Id == libId);
        Assert.DoesNotContain((await _owner.GetFromJsonAsync<List<CostLibraryDto>>("/api/cost-libraries", ContractJson.Options))!, l => l.Id == libId);
        Assert.Equal(HttpStatusCode.NotFound, (await _owner.GetAsync($"/api/cost-libraries/{libId}/items")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _owner.GetAsync($"/api/cost-libraries/{libId}/versions")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _owner.GetAsync($"/api/cost-libraries/{libId}/import-template")).StatusCode);

        // Org B's import against SAMPLE: Demo Firm can neither read nor commit it.
        var template = await other.GetByteArrayAsync($"/api/cost-libraries/{DbSeeder.SampleLibraryId}/import-template");
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(template);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(file, "file", "rates.xlsx");
        var upload = await other.PostAsync($"/api/cost-libraries/{DbSeeder.SampleLibraryId}/imports", form);
        upload.EnsureSuccessStatusCode();
        var importId = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("importId").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync($"/api/cost-libraries/{DbSeeder.SampleLibraryId}/imports/{importId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _owner.GetAsync($"/api/cost-libraries/{DbSeeder.SampleLibraryId}/imports/{importId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _owner.PostAsync($"/api/cost-libraries/{DbSeeder.SampleLibraryId}/imports/{importId}/commit", null)).StatusCode);
    }

    [Fact]
    public async Task Hub_methods_are_refused_across_organizations()
    {
        var (_, otherUser) = await factory.CreateOrganizationAsync();
        await using var hub = await factory.StartedHubAsync(factory.TokenFor(otherUser));
        var demo = DbSeeder.DemoProjectId;

        Assert.Contains("not found", (await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync<EstimateDto>(HubNames.WatchProject, demo))).Message);
        Assert.Contains("not found", (await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync(HubNames.RequestSelect, demo, new long[] { 1 }))).Message);
        Assert.Contains("not found", (await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync<HeatmapDto>(HubNames.RequestHeatmap, demo, "cost"))).Message);
        Assert.Contains("not found", (await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync(HubNames.ClearHeatmap, demo))).Message);
        var hello = await hub.InvokeAsync<HelloResult>(HubNames.Hello, Hello(demo));
        Assert.False(hello.Accepted);
    }

    [Fact]
    public async Task Roles_limit_writes_select_and_heatmap()
    {
        var projectId = await CreateProjectAsync(_owner);
        var viewerId = await factory.AddMemberAsync(DbSeeder.DemoOrgId, "viewer");
        var viewer = factory.ClientAs(viewerId);
        var architect = factory.ClientAs(DbSeeder.DemoArchitectId);

        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/projects/{projectId}/estimate")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PatchAsJsonAsync($"/api/projects/{projectId}", new { name = "Viewer edit" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/projects",
            new CreateProject("V", null, ApiFactory.CharlotteFactorId, DbSeeder.SampleLibraryId, null), ContractJson.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/org/devices")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await architect.PatchAsJsonAsync($"/api/projects/{projectId}", new { name = "Architect edit" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await architect.PostAsJsonAsync("/api/org/invites", new CreateInvite("x@y.test", "viewer"))).StatusCode);

        await using var viewerHub = await factory.StartedHubAsync(factory.TokenFor(viewerId));
        await viewerHub.InvokeAsync<EstimateDto>(HubNames.WatchProject, projectId);
        Assert.Contains("Not allowed", (await Assert.ThrowsAsync<HubException>(() => viewerHub.InvokeAsync(HubNames.RequestSelect, projectId, new long[] { 1 }))).Message);
        Assert.Contains("Not allowed", (await Assert.ThrowsAsync<HubException>(() => viewerHub.InvokeAsync<HeatmapDto>(HubNames.RequestHeatmap, projectId, "cost"))).Message);
        Assert.False((await viewerHub.InvokeAsync<HelloResult>(HubNames.Hello, Hello(projectId))).Accepted);

        await using var architectHub = await factory.StartedHubAsync(factory.TokenFor(DbSeeder.DemoArchitectId));
        await architectHub.InvokeAsync(HubNames.RequestSelect, projectId, new long[] { 1 });
    }

    [Fact]
    public void Every_project_route_declares_its_access()
    {
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>();
        Assert.Empty(ProjectRouteGuard.Unguarded(new SourceOnly(endpoints)));
        // The guard must actually see the project routes (not pass vacuously).
        var projectRoutes = endpoints.Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/projects/{id", StringComparison.OrdinalIgnoreCase) == true).ToList();
        Assert.True(projectRoutes.Count >= 25, string.Join(", ", projectRoutes.Select(e => e.RoutePattern.RawText)));
        Assert.Contains(projectRoutes, e => e.RoutePattern.RawText!.Contains("rate-proposals") && e.Metadata.GetMetadata<ProjectAccessMetadata>() is not null);
    }

    // --- row-level security --------------------------------------------------------------------------------------

    [Fact]
    public async Task Row_level_security_hides_rows_without_the_tenant_setting()
    {
        var dbFactory = factory.Services.GetRequiredService<IDbContextFactory<CostLiveDbContext>>();
        var (otherOrg, _) = await factory.CreateOrganizationAsync();

        Assert.True(await factory.WithDbAsync(db => db.Projects.AnyAsync(p => p.Id == DbSeeder.DemoProjectId)));   // owner role: everything

        await using (var db = await dbFactory.CreateDbContextAsync())   // app role, no tenant
        {
            Assert.Equal(AccountsAndSharingRole, await db.Database.SqlQueryRaw<string>("SELECT current_user AS \"Value\"").SingleAsync());
            Assert.Equal(0, await db.Projects.CountAsync());
            Assert.Equal(0, await db.MappingRules.CountAsync());
            Assert.Equal(0, await db.Markups.CountAsync());
            Assert.Equal(0, await db.ChangeEvents.CountAsync());
            Assert.Equal(0, await db.OrganizationMembers.CountAsync());
            Assert.Equal(0, await db.Users.CountAsync());
            Assert.True(await db.CostItems.AnyAsync(i => i.CostLibraryId == DbSeeder.SampleLibraryId));   // shared SAMPLE stays readable
        }

        using (TenantContext.Enter(otherOrg))
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            Assert.False(await db.Projects.AnyAsync(p => p.OrganizationId == DbSeeder.DemoOrgId));
            Assert.False(await db.Markups.AnyAsync(m => m.ProjectId == DbSeeder.DemoProjectId));
            // Writing another tenant's row is refused by the policy's WITH CHECK.
            db.AuditLog.Add(new AuditLogEntry { OrganizationId = DbSeeder.DemoOrgId, At = DateTimeOffset.UtcNow, Entity = "x", EntityId = "x", Action = "create" });
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Contains("row-level security", ex.InnerException!.Message);
        }

        using (TenantContext.Enter(DbSeeder.DemoOrgId))
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            Assert.True(await db.Projects.AnyAsync(p => p.Id == DbSeeder.DemoProjectId));
        }
    }

    private const string AccountsAndSharingRole = Data.Migrations.AccountsAndSharing.AppRole;

    // --- device tokens -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Device_tokens_connect_the_connector_and_can_be_revoked()
    {
        var projectId = await CreateProjectAsync(_owner);
        var otherProject = await CreateProjectAsync(_owner);
        var architect = factory.ClientAs(DbSeeder.DemoArchitectId);

        var created = await (await architect.PostAsJsonAsync("/api/org/devices", new CreateDeviceToken("Test workstation", projectId)))
            .Content.ReadFromJsonAsync<DeviceTokenCreated>(ContractJson.Options);
        Assert.StartsWith("cld_", created!.Token);
        Assert.StartsWith(created.Device.Prefix, created.Token);
        var stored = await factory.WithDbAsync(db => db.DeviceTokens.SingleAsync(d => d.Id == created.Device.Id));
        Assert.NotEqual(created.Token, stored.TokenHash);
        Assert.Equal(OpaqueTokens.Hash(created.Token), stored.TokenHash);

        await using (var hub = await factory.StartedHubAsync(created.Token))
        {
            Assert.True((await hub.InvokeAsync<HelloResult>(HubNames.Hello, Hello(projectId))).Accepted);
            Assert.Equal(1, (await hub.InvokeAsync<PushAck>(HubNames.PushSnapshot, Snapshot(projectId))).Revision);
            Assert.False((await hub.InvokeAsync<HelloResult>(HubNames.Hello, Hello(otherProject))).Accepted);      // scoped to one project
            await Assert.ThrowsAsync<HubException>(() => hub.InvokeAsync<EstimateDto>(HubNames.WatchProject, projectId)); // connector only
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.AuthedClient(created.Token).GetAsync($"/api/projects/{projectId}/estimate")).StatusCode);

        var listed = await architect.GetFromJsonAsync<List<DeviceTokenDto>>("/api/org/devices", ContractJson.Options);
        Assert.NotNull(listed!.Single(d => d.Id == created.Device.Id).LastUsedAt);

        await using var open = await factory.StartedHubAsync(created.Token);
        Assert.Equal(HttpStatusCode.NoContent, (await architect.DeleteAsync($"/api/org/devices/{created.Device.Id}")).StatusCode);
        // Long polling re-authenticates every request, so an open connection is cut at once. (WebSockets authenticate
        // once; there the hub filter refuses the next Hello: HubAccessFilter.HelloRefusalAsync.)
        await Assert.ThrowsAnyAsync<Exception>(() => open.InvokeAsync<HelloResult>(HubNames.Hello, Hello(projectId)));
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => factory.HubConnection(created.Token).StartAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Contains(await factory.WithDbAsync(db => db.AuditLog.Where(a => a.Entity == "device_token" && a.EntityId == created.Device.Id.ToString()).Select(a => a.Action).ToListAsync()),
            a => a == "delete");
    }

    // --- sharing (UC8) -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Share_link_gives_a_contractor_read_comment_and_propose_on_one_project()
    {
        var projectId = await CreateProjectAsync(_owner);
        var otherProject = await CreateProjectAsync(_owner);
        await using (var connector = await factory.ConnectorAsync(projectId))
            await connector.InvokeAsync<PushAck>(HubNames.PushSnapshot, Snapshot(projectId));

        var link = await CreateShareLinkAsync(projectId, canComment: true, canPropose: true);
        Assert.StartsWith("http://localhost:5174/share/cls_", link.Url);
        var gc = factory.AuthedClient(link.Token);

        var session = await gc.GetFromJsonAsync<ShareSession>("/api/share/session", ContractJson.Options);
        Assert.Equal((projectId, "Demo Firm", true, true), (session!.ProjectId, session.OrganizationName, session.CanComment, session.CanProposeRates));
        Assert.Equal(HttpStatusCode.OK, (await gc.GetAsync($"/api/projects/{projectId}/estimate")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gc.GetAsync($"/api/projects/{projectId}/markups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gc.PatchAsJsonAsync($"/api/projects/{projectId}", new { name = "GC" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await gc.GetAsync($"/api/projects/{otherProject}/estimate")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gc.GetAsync("/api/projects")).StatusCode);

        // The architect watches; the contractor comments and proposes; both arrive live.
        await using var architectHub = await factory.StartedHubAsync(factory.TokenFor(DbSeeder.DemoArchitectId));
        var commentSeen = new TaskCompletionSource<ProjectCommentDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        var proposalSeen = new TaskCompletionSource<RateProposalDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        architectHub.On<ProjectCommentDto>(HubNames.CommentAdded, c => commentSeen.TrySetResult(c));
        architectHub.On<RateProposalDto>(HubNames.RateProposalUpdated, p => { if (p.Status == ProposalStatuses.Accepted) proposalSeen.TrySetResult(p); });
        await architectHub.InvokeAsync<EstimateDto>(HubNames.WatchProject, projectId);

        await using var gcHub = await factory.StartedHubAsync(link.Token);
        var watched = await gcHub.InvokeAsync<EstimateDto>(HubNames.WatchProject, projectId);
        Assert.Equal(1, watched.Revision);
        Assert.Contains("Not allowed", (await Assert.ThrowsAsync<HubException>(() => gcHub.InvokeAsync(HubNames.RequestSelect, projectId, new long[] { 1 }))).Message);
        await Assert.ThrowsAsync<HubException>(() => gcHub.InvokeAsync<EstimateDto>(HubNames.WatchProject, otherProject));

        var line = watched.Divisions.SelectMany(d => d.Lines).First(l => l.Unit == "SF");
        var comment = await (await gc.PostAsJsonAsync($"/api/projects/{projectId}/comments",
            new CreateComment(CommentTargets.Line, line.CostItemCode, "Our sub quoted lower.", "Sam GC"), ContractJson.Options))
            .Content.ReadFromJsonAsync<ProjectCommentDto>(ContractJson.Options);
        Assert.Equal(("Sam GC", AuthorKinds.Guest), (comment!.AuthorName, comment.AuthorKind));
        Assert.Equal(comment.Id, (await commentSeen.Task.WaitAsync(WaitLimit)).Id);

        // Proposals are in local rates: the unit rate the contractor sees (library rate × location factor).
        var library = line.UnitRate;
        var proposedRate = Math.Round(library / 2, 2);
        var proposal = await (await gc.PostAsJsonAsync($"/api/projects/{projectId}/rate-proposals",
            new CreateRateProposal(line.CostItemCode, proposedRate, "Sub quote attached", "Sam GC"), ContractJson.Options))
            .Content.ReadFromJsonAsync<RateProposalDto>(ContractJson.Options);
        Assert.Equal((ProposalStatuses.Pending, library, proposedRate), (proposal!.Status, proposal.CurrentRate, proposal.ProposedRate));
        Assert.Equal(HttpStatusCode.Forbidden, (await gc.PostAsJsonAsync($"/api/projects/{projectId}/rate-proposals/{proposal.Id}/accept", new DecideProposal(null))).StatusCode);

        // Accept → project rate override, re-price, audit.
        var architect = factory.ClientAs(DbSeeder.DemoArchitectId);
        var before = await EstimateAsync(architect, projectId);
        var accepted = await (await architect.PostAsJsonAsync($"/api/projects/{projectId}/rate-proposals/{proposal.Id}/accept", new DecideProposal("Agreed")))
            .Content.ReadFromJsonAsync<RateProposalDto>(ContractJson.Options);
        Assert.Equal((ProposalStatuses.Accepted, "Avery Architect", "Agreed"), (accepted!.Status, accepted.DecidedBy, accepted.DecisionNote));
        Assert.Equal(proposal.Id, (await proposalSeen.Task.WaitAsync(WaitLimit)).Id);

        var after = await EstimateAsync(architect, projectId);
        Assert.Equal(before.Revision + 1, after.Revision);
        Assert.True(after.TotalCost < before.TotalCost);
        Assert.Contains("accepted from Sam GC", after.LastChange!.Description);
        Assert.Equal(proposedRate, after.Divisions.SelectMany(d => d.Lines).Single(l => l.CostItemCode == line.CostItemCode).UnitRate);
        var overrides = await architect.GetFromJsonAsync<List<RateOverrideDto>>($"/api/projects/{projectId}/rate-overrides", ContractJson.Options);
        Assert.Equal((line.CostItemCode, library, proposedRate, proposal.Id), (overrides![0].CostItemCode, overrides[0].LibraryRate, overrides[0].Rate, overrides[0].ProposalId));
        var audit = await factory.WithDbAsync(db => db.AuditLog.SingleAsync(a => a.Entity == "rate_proposal" && a.EntityId == proposal.Id.ToString()));
        Assert.Equal(("accept", DbSeeder.DemoArchitectId), (audit.Action, audit.UserId));
        Assert.Equal(HttpStatusCode.Conflict, (await architect.PostAsJsonAsync($"/api/projects/{projectId}/rate-proposals/{proposal.Id}/reject", new DecideProposal(null))).StatusCode);

        // Reject a second one; removing the override restores the library rate.
        var second = await (await gc.PostAsJsonAsync($"/api/projects/{projectId}/rate-proposals",
            new CreateRateProposal(line.CostItemCode, 1m, null, null), ContractJson.Options)).Content.ReadFromJsonAsync<RateProposalDto>(ContractJson.Options);
        Assert.Equal((proposedRate, link.Link.Label), (second!.CurrentRate, second.AuthorName));
        var rejected = await (await architect.PostAsJsonAsync($"/api/projects/{projectId}/rate-proposals/{second.Id}/reject", new DecideProposal("Too low")))
            .Content.ReadFromJsonAsync<RateProposalDto>(ContractJson.Options);
        Assert.Equal(ProposalStatuses.Rejected, rejected!.Status);
        Assert.Equal("reject", await factory.WithDbAsync(db => db.AuditLog.Where(a => a.EntityId == second.Id.ToString()).Select(a => a.Action).SingleAsync()));
        Assert.Equal(HttpStatusCode.NoContent, (await architect.DeleteAsync($"/api/projects/{projectId}/rate-overrides/{line.CostItemCode}")).StatusCode);
        Assert.Equal(before.TotalCost, (await EstimateAsync(architect, projectId)).TotalCost);
    }

    [Fact]
    public async Task Share_link_permissions_expiry_and_revocation()
    {
        var projectId = await CreateProjectAsync(_owner);
        var readOnly = await CreateShareLinkAsync(projectId, canComment: false, canPropose: false);
        var gc = factory.AuthedClient(readOnly.Token);

        Assert.Equal(HttpStatusCode.OK, (await gc.GetAsync($"/api/projects/{projectId}/comments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gc.PostAsJsonAsync($"/api/projects/{projectId}/comments",
            new CreateComment("project", null, "hi", null), ContractJson.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gc.PostAsJsonAsync($"/api/projects/{projectId}/rate-proposals",
            new CreateRateProposal("B2010.20", 10m, null, null), ContractJson.Options)).StatusCode);

        // Members can comment; viewers can't propose.
        var viewer = factory.ClientAs(await factory.AddMemberAsync(DbSeeder.DemoOrgId, "viewer"));
        Assert.Equal(HttpStatusCode.Created, (await viewer.PostAsJsonAsync($"/api/projects/{projectId}/comments",
            new CreateComment("division", "B20", "Check the glazing", null), ContractJson.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync($"/api/projects/{projectId}/rate-proposals",
            new CreateRateProposal("B2010.20", 10m, null, null), ContractJson.Options)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await _owner.DeleteAsync($"/api/projects/{projectId}/share-links/{readOnly.Link.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await gc.GetAsync("/api/share/session")).StatusCode);

        var expiring = await CreateShareLinkAsync(projectId, canComment: true, canPropose: false);
        await factory.WithDbAsync(db => db.ShareLinks.Where(l => l.Id == expiring.Link.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1))));
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.AuthedClient(expiring.Token).GetAsync("/api/share/session")).StatusCode);

        var links = await _owner.GetFromJsonAsync<List<ShareLinkDto>>($"/api/projects/{projectId}/share-links", ContractJson.Options);
        Assert.NotNull(links!.Single(l => l.Id == readOnly.Link.Id).RevokedAt);
        Assert.Equal(HttpStatusCode.BadRequest, (await _owner.PostAsJsonAsync($"/api/projects/{projectId}/share-links", new CreateShareLink("x", 999, true, true))).StatusCode);
    }

    // --- team ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Owner_invites_by_link_and_the_invitee_joins_with_that_role()
    {
        var (otherOrg, ownerId) = await factory.CreateOrganizationAsync();
        var owner = factory.ClientAs(ownerId);
        var email = $"new-{Guid.NewGuid():N}@firm.test";

        var created = await (await owner.PostAsJsonAsync("/api/org/invites", new CreateInvite(email, "viewer")))
            .Content.ReadFromJsonAsync<InviteCreated>(ContractJson.Options);
        Assert.StartsWith("http://localhost:5174/invite/cli_", created!.Url);
        var token = created.Url.Split('/').Last();
        var members = await owner.GetFromJsonAsync<List<MemberDto>>("/api/org/members", ContractJson.Options);
        Assert.Contains(members!, m => m.Email == email && m.IsPending);

        var anon = factory.CreateClient();
        var preview = await anon.GetFromJsonAsync<InvitePreview>($"/api/invites/{token}", ContractJson.Options);
        Assert.Equal((email, "viewer", "pending"), (preview!.Email, preview.Role, preview.Status));

        // Wrong account can't take it.
        Assert.Equal(HttpStatusCode.Forbidden, (await _owner.PostAsync($"/api/invites/{token}/accept", null)).StatusCode);

        // Dev sign-in works for a pending invitee; accepting makes them a viewer of that organization only.
        var signIn = await (await anon.PostAsJsonAsync("/api/dev/sign-in", new DevSignIn(email))).Content.ReadFromJsonAsync<DevSignInResult>(ContractJson.Options);
        var invitee = factory.AuthedClient(signIn!.AccessToken);
        Assert.Null((await invitee.GetFromJsonAsync<Me>("/api/me", ContractJson.Options))!.Organization);
        Assert.Equal(HttpStatusCode.Forbidden, (await invitee.GetAsync("/api/projects")).StatusCode);
        var me = await (await invitee.PostAsync($"/api/invites/{token}/accept", null)).Content.ReadFromJsonAsync<Me>(ContractJson.Options);
        Assert.Equal((otherOrg, "viewer"), (me!.Organization!.Id, me.Organization.Role));
        Assert.Equal(HttpStatusCode.Conflict, (await invitee.PostAsync($"/api/invites/{token}/accept", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await invitee.GetAsync("/api/projects")).StatusCode);

        // Roles: the last owner stays; the owner can promote and remove.
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PatchAsJsonAsync($"/api/org/members/{ownerId}", new UpdateMember("viewer"))).StatusCode);
        Assert.Equal("architect", (await (await owner.PatchAsJsonAsync($"/api/org/members/{signIn.User.Id}", new UpdateMember("architect")))
            .Content.ReadFromJsonAsync<MemberDto>(ContractJson.Options))!.Role);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/org/members/{signIn.User.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await invitee.GetAsync("/api/projects")).StatusCode);
        // Demo Firm's owner can't manage another organization's members.
        Assert.Equal(HttpStatusCode.NotFound, (await _owner.DeleteAsync($"/api/org/members/{ownerId}")).StatusCode);
    }

    [Fact]
    public async Task A_new_user_can_create_an_organization()
    {
        var anonUserId = await factory.WithDbAsync(async db =>
        {
            var u = new User { Id = Guid.CreateVersion7(), Email = $"{Guid.NewGuid():N}@solo.test", DisplayName = "Solo", CreatedAt = DateTimeOffset.UtcNow };
            db.Users.Add(u);
            await db.SaveChangesAsync();
            return u.Id;
        });
        var solo = factory.ClientAs(anonUserId);
        var created = await solo.PostAsJsonAsync("/api/organizations", new CreateOrganization("Solo Studio"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var me = await created.Content.ReadFromJsonAsync<Me>(ContractJson.Options);
        Assert.Equal(("Solo Studio", "owner"), (me!.Organization!.Name, me.Organization.Role));
        Assert.Empty((await solo.GetFromJsonAsync<List<ProjectSummary>>("/api/projects", ContractJson.Options))!);
    }

    // --- migration -----------------------------------------------------------------------------------------------

    /// <summary>Spec 03 §4: an M10 database gets memberships, the Demo Firm architect, the app role and RLS.</summary>
    [Fact]
    public async Task Accounts_and_sharing_migration_upgrades_an_m10_database()
    {
        var cs = new NpgsqlConnectionStringBuilder(factory.ConnectionString) { Database = "upgrade_m10" }.ConnectionString;
        var options = new DbContextOptionsBuilder<CostLiveDbContext>().UseNpgsql(cs).UseSnakeCaseNamingConvention().Options;
        await using var db = new CostLiveDbContext(options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261104004323_RatesAndReporting");

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO organizations (id, name, slug, created_at) VALUES ('00000000-0000-0000-0000-00000000d001', 'Demo Firm', 'demo', now());
            INSERT INTO users (id, organization_id, email, display_name, role, created_at) VALUES
                ('00000000-0000-0000-0000-00000000a001', '00000000-0000-0000-0000-00000000d001', 'demo@costlive.local', 'Demo User', 'owner', now()),
                ('00000000-0000-0000-0000-00000000a009', '00000000-0000-0000-0000-00000000d001', 'member@costlive.local', 'Old Member', 'member', now());
            """);

        await migrator.MigrateAsync();

        var members = await db.OrganizationMembers.AsNoTracking().OrderBy(m => m.UserId).Select(m => new { m.UserId, m.Role }).ToListAsync();
        Assert.Equal(
            [(DbSeeder.DemoUserId, "owner"), (DbSeeder.DemoArchitectId, "architect"), (Guid.Parse("00000000-0000-0000-0000-00000000a009"), "architect")],
            members.Select(m => (m.UserId, m.Role)).OrderBy(x => x.UserId).ToList());
        Assert.Equal(DbSeeder.DemoArchitectEmail, (await db.Users.SingleAsync(u => u.Id == DbSeeder.DemoArchitectId)).Email);

        var rls = await db.Database.SqlQueryRaw<string>(
            "SELECT relname AS \"Value\" FROM pg_class WHERE relrowsecurity AND relnamespace = 'public'::regnamespace ORDER BY relname").ToListAsync();
        Assert.Contains("projects", rls);
        Assert.Contains("cost_items", rls);
        Assert.Contains("rate_proposals", rls);
        Assert.DoesNotContain("elements", rls);
        Assert.True(await db.Database.SqlQueryRaw<bool>(
            $"SELECT has_table_privilege('{AccountsAndSharingRole}', 'projects', 'SELECT') AS \"Value\"").SingleAsync());

        await db.Database.EnsureDeletedAsync();
    }

    // --- helpers -------------------------------------------------------------------------------------------------

    private async Task<ShareLinkCreated> CreateShareLinkAsync(Guid projectId, bool canComment, bool canPropose)
    {
        var response = await _owner.PostAsJsonAsync($"/api/projects/{projectId}/share-links", new CreateShareLink("Smith Builders", 30, canComment, canPropose));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ShareLinkCreated>(ContractJson.Options))!;
    }

    private sealed class FakeEnv(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private sealed class SourceOnly(EndpointDataSource source) : IEndpointRouteBuilder
    {
        public IServiceProvider ServiceProvider => throw new NotSupportedException();
        public ICollection<EndpointDataSource> DataSources { get; } = [source];
        public Microsoft.AspNetCore.Builder.IApplicationBuilder CreateApplicationBuilder() => throw new NotSupportedException();
    }
}
