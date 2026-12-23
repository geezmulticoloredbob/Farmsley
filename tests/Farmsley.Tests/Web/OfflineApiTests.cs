using System.Net;
using System.Text.Json;

namespace Farmsley.Tests.Web;

/// <summary>The herd copy endpoint as the phone will call it, through the real app and sign-in.</summary>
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
}
