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
