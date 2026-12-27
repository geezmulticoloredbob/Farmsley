using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Farmsley.Tests.Web;

/// <summary>The offline endpoints as the phone will call them, through the real app and sign-in.</summary>
public class OfflineApiTests(FarmsleyAppFactory app) : IClassFixture<FarmsleyAppFactory>
{
    [Fact]
    public async Task HerdCopy_SignedOut_Is401_NotTheLoginPage()
    {
        // The phone has to tell "sign in again" apart from "no signal", so a redirect to a login page won't do.
        var response = await app.CreateBrowser().GetAsync("/api/offline/herd");

        // (.NET still adds a Location header pointing at the login page, but nothing follows it on a 401.)
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(FarmsleyAppFactory.MemberEmail)]
    [InlineData(FarmsleyAppFactory.AdminEmail)]
    public async Task HerdCopy_SignedIn_IsJson(string email)
    {
        var user = await app.LogInAsAsync(email);

        var response = await user.GetAsync("/api/offline/herd");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        foreach (var name in new[] { "copiedAt", "today", "animals", "paddocks", "breeds", "statuses" })
        {
            Assert.True(root.TryGetProperty(name, out _), $"missing {name}");
        }
        Assert.Contains(root.GetProperty("statuses").EnumerateArray(), s => s.GetProperty("name").GetString() == "Active");
    }

    [Fact]
    public async Task HerdCopy_IsNotKeptInHttpCaches()
    {
        var user = await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail);

        var response = await user.GetAsync("/api/offline/herd");

        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    [Fact]
    public async Task Sync_SignedOut_Is401()
    {
        var response = await app.CreateBrowser().PostAsync("/api/offline/sync", Json("{}"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Sync_WithoutAToken_IsRefused()
    {
        // What a page on another site could send using the user's sign-in cookie.
        var user = await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail);

        var response = await user.PostAsync("/api/offline/sync", Json(TreatmentBatch(Guid.NewGuid())));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Sync_WithAnotherUsersToken_IsRefused()
    {
        var member = await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail);
        var admin = await app.LogInAsAsync(FarmsleyAppFactory.AdminEmail);
        var token = await TokenAsync(member);

        var response = await admin.SendAsync(SyncRequest(TreatmentBatch(Guid.NewGuid()), token));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Sync_WithAToken_SavesTheBatch_AndSendingItAgainAddsNothing()
    {
        var user = await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail);
        var offlineId = Guid.NewGuid();
        var body = TreatmentBatch(offlineId, await ActiveStatusIdAsync(user));

        var first = await user.SendAsync(SyncRequest(body, await TokenAsync(user)));
        var second = await user.SendAsync(SyncRequest(body, await TokenAsync(user)));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstResults = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("results");
        Assert.Equal(["accepted", "accepted"], firstResults.EnumerateArray().Select(r => r.GetProperty("outcome").GetString()));
        var secondResults = (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("results");
        Assert.Equal(["duplicate", "duplicate"], secondResults.EnumerateArray().Select(r => r.GetProperty("outcome").GetString()));

        // The new animal shows up in the herd copy, so the phone's next copy has it.
        var herd = await user.GetFromJsonAsync<JsonElement>("/api/offline/herd");
        Assert.Contains(herd.GetProperty("animals").EnumerateArray(), a => a.GetProperty("tag").GetString() == $"T-{offlineId:N}"[..20]);
    }

    [Fact]
    public async Task Sync_OfTooManyEntries_IsRefused()
    {
        var user = await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail);
        var moves = string.Join(",", Enumerable.Range(0, 501).Select(_ =>
            $$"""{"offlineId":"{{Guid.NewGuid()}}","animalId":1,"date":"2026-12-24","recordedAt":"2026-12-24T00:00:00Z"}"""));

        var response = await user.SendAsync(SyncRequest($$"""{"moves":[{{moves}}]}""", await TokenAsync(user)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<int> ActiveStatusIdAsync(HttpClient user)
    {
        var herd = await user.GetFromJsonAsync<JsonElement>("/api/offline/herd");
        return herd.GetProperty("statuses").EnumerateArray().Single(s => s.GetProperty("name").GetString() == "Active").GetProperty("id").GetInt32();
    }

    private static async Task<string> TokenAsync(HttpClient user)
    {
        var response = await user.GetAsync("/api/offline/token");
        Assert.True(response.Headers.CacheControl!.NoStore);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
    }

    private static HttpRequestMessage SyncRequest(string body, string token) => new(HttpMethod.Post, "/api/offline/sync")
    {
        Content = Json(body),
        Headers = { { "RequestVerificationToken", token } },
    };

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    /// <summary>A new animal and a treatment for it, written the way the phone will send them.</summary>
    private static string TreatmentBatch(Guid animalOfflineId, int statusId = 0)
    {
        return $$"""
            {
              "animals": [{
                "offlineId": "{{animalOfflineId}}", "tag": "{{$"T-{animalOfflineId:N}"[..20]}}", "class": "Cow", "origin": "OwnerBred", "isPregnant": false,
                "statusId": {{statusId}}, "date": "2026-12-01", "recordedAt": "2026-12-01T08:15:00+08:00"
              }],
              "treatments": [{
                "offlineId": "{{Guid.NewGuid()}}", "animalOfflineId": "{{animalOfflineId}}", "date": "2026-12-01",
                "type": "Vaccination", "product": "7-in-1", "withholdingDays": 0
              }]
            }
            """;
    }
}
