using System.Net;
using System.Security.Claims;
using Farmsley.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Farmsley.Tests.Web;

public class StrongSignInTests
{
    [Fact]
    public async Task AdminWithAuthenticator_KeepsAdminPages_WhenTheSignInIsRechecked()
    {
        await using var app = FarmsleyAppFactory.WithServices(services =>
            services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero));
        var admin = await app.LogInAsAdminWithAuthenticatorAsync();

        for (var visit = 0; visit < 3; visit++)
        {
            await Task.Delay(20);
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/admin/users")).StatusCode);
        }
    }

    [Fact]
    public async Task AdminWithARecoveryCode_CanOpenAdminPages()
    {
        await using var app = new FarmsleyAppFactory();
        var admin = await app.CreateAdminWithAuthenticatorAsync();
        var client = app.CreateBrowser();

        await app.LogInWithRecoveryCodeAsync(client, admin);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/admin/users")).StatusCode);
    }

    [Fact]
    public async Task RememberedMachine_SkipsTheCode_ButThenAdminPagesStayClosed()
    {
        await using var app = new FarmsleyAppFactory();
        var admin = await app.CreateAdminWithAuthenticatorAsync();
        var cookies = new CookieContainer();
        var client = app.CreateBrowser(cookies);
        await app.LogInWithAuthenticatorAsync(client, admin, rememberMachine: true);
        foreach (var cookie in cookies.GetAllCookies().Where(c => c.Name == ".AspNetCore.Identity.Application"))
        {
            cookie.Expired = true;
        }

        var (_, again) = await app.LogInAsync(admin.Email, FarmsleyAppFactory.Password, client);

        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.DoesNotContain("LoginWith2fa", again.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/animals")).StatusCode);
        var adminPage = await client.GetAsync("/admin/users");
        Assert.StartsWith("/Account/AccessDenied", adminPage.Headers.Location!.PathAndQuery);
    }

    [Theory]
    [InlineData("passkey", true)]
    [InlineData("mfa", true)]
    [InlineData("pwd", false)]
    public void OnlyPasskeysAndTwoStepCodes_CountAsStrong(string method, bool strong)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("amr", method)], "test"));

        Assert.Equal(strong, StrongSignIn.Has(user));
    }

    [Fact]
    public async Task Recheck_CarriesTheSignInMethodOver()
    {
        var context = new SecurityStampRefreshingPrincipalContext
        {
            CurrentPrincipal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("amr", "passkey")], "test")),
            NewPrincipal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, Roles.Admin)], "test")),
        };

        await StrongSignIn.KeepMethodAsync(context);

        Assert.Equal("passkey", context.NewPrincipal.FindFirst("amr")?.Value);
    }
}
