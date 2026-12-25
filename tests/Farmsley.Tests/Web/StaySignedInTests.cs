using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Net.Http.Headers;

namespace Farmsley.Tests.Web;

public partial class StaySignedInTests(FarmsleyAppFactory app) : IClassFixture<FarmsleyAppFactory>
{
    [Fact]
    public async Task RememberMe_StartsTicked()
    {
        var page = await app.CreateBrowser().GetStringAsync("/Account/Login");

        Assert.True(IsTicked(page));
    }

    [Fact]
    public async Task Ticked_StaysSignedInFor14Days()
    {
        var response = await PostLoginAsync(FarmsleyAppFactory.Password, rememberMe: true);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var expires = SignInCookie(response).Expires;
        Assert.NotNull(expires);
        Assert.InRange(expires.Value - DateTimeOffset.UtcNow, TimeSpan.FromDays(13.9), TimeSpan.FromDays(14.1));
    }

    [Fact]
    public async Task Unticked_SignsInOnlyUntilTheBrowserCloses()
    {
        var response = await PostLoginAsync(FarmsleyAppFactory.Password, rememberMe: false);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Null(SignInCookie(response).Expires);
    }

    [Fact]
    public async Task Unticked_StaysUnticked_AfterAWrongPassword()
    {
        var response = await PostLoginAsync("Wrong-Passw0rd!", rememberMe: false);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(IsTicked(await response.Content.ReadAsStringAsync()));
    }

    private async Task<HttpResponseMessage> PostLoginAsync(string password, bool rememberMe)
    {
        var browser = app.CreateBrowser();
        var token = Token().Match(await browser.GetStringAsync("/Account/Login")).Groups[1].Value;
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["_handler"] = "login",
            ["Input.Email"] = FarmsleyAppFactory.MemberEmail,
            ["Input.Password"] = password,
        };
        if (rememberMe)
        {
            form["Input.RememberMe"] = "True";
        }
        return await browser.PostAsync("/Account/Login", new FormUrlEncodedContent(form));
    }

    private static SetCookieHeaderValue SignInCookie(HttpResponseMessage response) =>
        SetCookieHeaderValue.ParseList(response.Headers.GetValues("Set-Cookie").ToList())
            .Single(c => c.Name == ".AspNetCore.Identity.Application");

    private static bool IsTicked(string page)
    {
        var box = RememberMe().Match(page);
        Assert.True(box.Success);
        return box.Value.Contains(" checked");
    }

    [GeneratedRegex("<input[^>]*name=\"Input\\.RememberMe\"[^>]*>")]
    private static partial Regex RememberMe();

    [GeneratedRegex("name=\"__RequestVerificationToken\" value=\"([^\"]+)\"")]
    private static partial Regex Token();
}
