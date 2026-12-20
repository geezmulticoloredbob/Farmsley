using System.Net;
using System.Text.Json;

namespace Farmsley.Tests.Web;

/// <summary>What a phone needs to install Farmsley to its home screen.</summary>
public class InstallableAppTests(FarmsleyAppFactory app) : IClassFixture<FarmsleyAppFactory>
{
    [Fact]
    public async Task TheManifest_DescribesAStandaloneApp_WithoutSigningIn()
    {
        var response = await app.CreateBrowser().GetAsync("/manifest.webmanifest");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/manifest+json", response.Content.Headers.ContentType?.MediaType);
        using var manifest = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = manifest.RootElement;
        Assert.Equal("Farmsley", root.GetProperty("name").GetString());
        Assert.Equal("/", root.GetProperty("start_url").GetString());
        Assert.Equal("standalone", root.GetProperty("display").GetString());
    }

    [Fact]
    public async Task TheManifest_HasTheIconSizesPhonesNeed_AndEveryIconExists()
    {
        var browser = app.CreateBrowser();
        using var manifest = JsonDocument.Parse(await browser.GetStringAsync("/manifest.webmanifest"));
        var icons = manifest.RootElement.GetProperty("icons").EnumerateArray().ToList();

        // Android needs 192 and 512, and a maskable one it can crop to its own shape.
        Assert.Contains(icons, i => i.GetProperty("sizes").GetString() == "192x192");
        Assert.Contains(icons, i => i.GetProperty("sizes").GetString() == "512x512");
        Assert.Contains(icons, i => i.GetProperty("purpose").GetString() == "maskable");
        foreach (var src in icons.Select(i => i.GetProperty("src").GetString()!).Append("/icons/apple-touch-icon.png"))
        {
            var icon = await browser.GetAsync(src);
            Assert.True(icon.StatusCode == HttpStatusCode.OK, $"{src} returned {icon.StatusCode}");
            Assert.Equal("image/png", icon.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task TheServiceWorker_IsServedFromTheSiteRoot()
    {
        // A service worker only controls pages at or below its own path, so it has to live at /sw.js.
        var response = await app.CreateBrowser().GetAsync("/sw.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task EveryPage_LinksTheManifest_AndRegistersTheServiceWorker()
    {
        var page = await app.CreateBrowser().GetStringAsync("/Account/Login");

        Assert.Contains("<link rel=\"manifest\" href=\"manifest.webmanifest\"", page);
        Assert.Contains("<link rel=\"apple-touch-icon\" href=\"icons/apple-touch-icon.png\"", page);
        Assert.Contains("<meta name=\"theme-color\"", page);
        Assert.Contains("navigator.serviceWorker.register('/sw.js')", page);
    }
}
