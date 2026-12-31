namespace Farmsley.Tests.Web;

public class SecurityHeadersTests(FarmsleyAppFactory app) : IClassFixture<FarmsleyAppFactory>
{
    [Theory]
    [InlineData("/Account/Login")]
    [InlineData("/animals")]
    [InlineData("/healthz")]
    [InlineData("/offline/index.html")]
    [InlineData("/offline/herd-copy.js")]
    [InlineData("/no-such-page")]
    [InlineData("/api/offline/herd")]
    public async Task EveryResponse_CarriesTheBrowserSafetyHeaders(string path)
    {
        var response = await app.CreateBrowser().GetAsync(path);

        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("same-origin", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("SAMEORIGIN", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
    }
}
