using System.Net.Http.Json;
using System.Text.Json;

namespace CostLive.FakeRevit;

/// <summary>
/// The SignalR access token (spec 07 §1, spec 04 §6): <c>--token</c> as given (a device token <c>cld_…</c> or any JWT),
/// otherwise a dev token from <c>POST /api/dev/sign-in</c> for <c>--as</c> (Development API only). Dev tokens are
/// fetched again after 6 hours, so a long <c>--loop</c> survives their 12-hour lifetime across reconnects.
/// </summary>
public sealed class DriverAuth(DriverOptions options, HttpMessageHandler? handler = null)
{
    private static readonly TimeSpan DevRefresh = TimeSpan.FromHours(6);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _fetchedAt;

    public async Task<string?> GetTokenAsync(CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(options.Token)) return options.Token.Trim();

        await _gate.WaitAsync(ct);
        try
        {
            if (_token is not null && DateTimeOffset.UtcNow - _fetchedAt < DevRefresh) return _token;
            using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
            using var response = await http.PostAsJsonAsync($"{options.Server}/api/dev/sign-in", new { email = options.DevEmail }, ct);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException(
                    $"Dev sign-in as {options.DevEmail} failed ({(int)response.StatusCode}). Pass --token with a device token " +
                    "from CostLive → Settings → Devices when the API isn't in Auth:Mode=Dev.");
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            _token = body.GetProperty("accessToken").GetString();
            _fetchedAt = DateTimeOffset.UtcNow;
            return _token;
        }
        finally
        {
            _gate.Release();
        }
    }
}
