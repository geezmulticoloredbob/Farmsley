using System.Net;

namespace Farmsley.Tests.Web;

/// <summary>Who can reach which pages. One app instance is shared by every test in this class.</summary>
public class AccessTests(FarmsleyAppFactory app) : IClassFixture<FarmsleyAppFactory>
{
    public static TheoryData<string> FarmPages => ["/", "/animals", "/animals/new", "/paddocks", "/health", "/health/new"];
    public static TheoryData<string> AdminPages => ["/admin/users", "/admin/settings"];

    [Theory]
    [MemberData(nameof(FarmPages))]
    [MemberData(nameof(AdminPages))]
    public async Task SignedOut_IsSentToLogin(string path)
    {
        var response = await app.CreateBrowser().GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task PublicRegistration_IsGone()
    {
        var browser = app.CreateBrowser();

        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("/Account/Register")).StatusCode);
        Assert.DoesNotContain("Account/Register", await browser.GetStringAsync("/Account/Login"));
    }

    [Fact]
    public async Task WrongPassword_DoesNotLogIn()
    {
        var (client, response) = await app.LogInAsync(FarmsleyAppFactory.MemberEmail, "Wrong-Passw0rd!");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/animals")).StatusCode);
    }

    [Theory]
    [MemberData(nameof(FarmPages))]
    public async Task Member_CanUseFarmPages(string path)
    {
        var member = await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail);

        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync(path)).StatusCode);
    }

    [Theory]
    [MemberData(nameof(AdminPages))]
    public async Task Member_IsDeniedAdminPages(string path)
    {
        var member = await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail);

        var response = await member.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", response.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Member_DoesNotSeeAdminLinks()
    {
        var member = await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail);

        var home = await member.GetStringAsync("/");

        Assert.DoesNotContain("href=\"admin/users\"", home);
        Assert.DoesNotContain("href=\"admin/settings\"", home);
    }

    [Theory]
    [MemberData(nameof(AdminPages))]
    public async Task Admin_CanOpenAdminPages(string path)
    {
        var admin = await app.LogInAsAsync(FarmsleyAppFactory.AdminEmail);

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Admin_SeesAdminLinks()
    {
        var admin = await app.LogInAsAsync(FarmsleyAppFactory.AdminEmail);

        var home = await admin.GetStringAsync("/");

        Assert.Contains("href=\"admin/users\"", home);
        Assert.Contains("href=\"admin/settings\"", home);
    }
}
