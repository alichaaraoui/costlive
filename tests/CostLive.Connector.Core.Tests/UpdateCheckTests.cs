using System.Net;
using System.Text;

namespace CostLive.Connector.Core.Tests;

public sealed class UpdateCheckTests
{
    [Theory]
    [InlineData("0.1.0", "0.1.0")]
    [InlineData("0.2.0", "0.1.9")]
    [InlineData("1.0.0", "1.0")]
    public void No_notice_when_current_or_newer(string current, string latest) =>
        Assert.Null(UpdateCheck.Evaluate(current, new ConnectorRelease(latest, "https://x.test/c.zip", null)));

    [Fact]
    public void Newer_release_is_an_optional_notice()
    {
        var notice = UpdateCheck.Evaluate("0.1.0", new ConnectorRelease("0.2.0", "https://x.test/c.zip", "0.1.0"));

        Assert.NotNull(notice);
        Assert.Equal(UpdateUrgency.Available, notice.Urgency);
        Assert.Equal("0.2.0", notice.LatestVersion);
        Assert.Equal("https://x.test/c.zip", notice.DownloadUrl);
        Assert.Contains("0.2.0 is available", notice.Message);
    }

    [Fact]
    public void Below_min_supported_is_required()
    {
        var notice = UpdateCheck.Evaluate("0.1.0", new ConnectorRelease("0.3.0", null, "0.2.0"));

        Assert.Equal(UpdateUrgency.Required, notice!.Urgency);
        Assert.Contains("no longer supported", notice.Message);
    }

    [Theory]
    [InlineData("1.2.3-beta.1", 1, 2, 3)]
    [InlineData("v2", 2, 0, -1)]
    [InlineData("0.1.0+abc", 0, 1, 0)]
    public void Parses_loose_versions(string text, int major, int minor, int build)
    {
        Assert.True(UpdateCheck.TryParse(text, out var v));
        Assert.Equal((major, minor, build), (v.Major, v.Minor, v.Build));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    public void Unparseable_versions_give_no_notice(string? latest) =>
        Assert.Null(UpdateCheck.Evaluate("0.1.0", new ConnectorRelease(latest!, null, null)));

    [Fact]
    public async Task CheckAsync_reads_the_endpoint()
    {
        using var http = new HttpClient(new Stub(HttpStatusCode.OK, """{"version":"0.2.0","downloadUrl":"https://x.test/c.zip","minSupported":null}"""));

        var notice = await UpdateCheck.CheckAsync(http, "http://server.test/", "0.1.0", CancellationToken.None);

        Assert.Equal("0.2.0", notice!.LatestVersion);
        Assert.Equal("http://server.test/api/connector/latest", Stub.LastUri);
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, "")]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task CheckAsync_returns_null_instead_of_throwing(HttpStatusCode status, string body)
    {
        using var http = new HttpClient(new Stub(status, body));
        Assert.Null(await UpdateCheck.CheckAsync(http, "http://server.test", "0.1.0", CancellationToken.None));
    }

    [Fact]
    public async Task CheckAsync_returns_null_when_the_server_is_down()
    {
        using var http = new HttpClient(new Throwing());
        Assert.Null(await UpdateCheck.CheckAsync(http, "http://server.test", "0.1.0", CancellationToken.None));
    }

    private sealed class Stub(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public static string? LastUri;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastUri = request.RequestUri!.ToString();
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private sealed class Throwing : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("connection refused");
    }
}
