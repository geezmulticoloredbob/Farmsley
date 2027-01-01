using Farmsley.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Farmsley.Tests.Web;

public class PasskeyLoginTests(OfflineBrowserFixture fixture) : IClassFixture<OfflineBrowserFixture>, IAsyncLifetime
{
    private const string SignInCookie = ".AspNetCore.Identity.Application";

    private readonly string email = $"passkey-{Guid.NewGuid():N}@farmsley.test";
    private IBrowserContext browser = null!;
    private IPage page = null!;
    private ICDPSession devtools = null!;
    private string authenticator = "";

    public async Task InitializeAsync()
    {
        using (var scope = fixture.App.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var created = await users.CreateAsync(new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true }, FarmsleyAppFactory.Password);
            Assert.True(created.Succeeded);
        }

        browser = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Url });
        browser.SetDefaultTimeout(15_000);
        page = await browser.NewPageAsync();
        devtools = await browser.NewCDPSessionAsync(page);
        await devtools.SendAsync("WebAuthn.enable");
        var added = await devtools.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new Dictionary<string, object>
            {
                ["protocol"] = "ctap2",
                ["transport"] = "internal",
                ["hasResidentKey"] = true,
                ["hasUserVerification"] = true,
                ["isUserVerified"] = true,
                ["automaticPresenceSimulation"] = true,
            },
        });
        authenticator = added!.Value.GetProperty("authenticatorId").GetString()!;

        await page.GotoAsync("/Account/Login");
        await page.FillAsync("[name='Input.Email']", email);
        await page.FillAsync("[name='Input.Password']", FarmsleyAppFactory.Password);
        await page.ClickAsync("button.btn-primary[type=submit]");
        await page.WaitForURLAsync($"{fixture.Url}/");

        await page.GotoAsync("/Account/Manage/Passkeys");
        await page.ClickAsync("text=Add a new passkey");
        await page.WaitForURLAsync("**/Account/Manage/RenamePasskey/**");

        await browser.ClearCookiesAsync();
        await SetPasskeyAnswersAsync(false);
    }

    public async Task DisposeAsync() => await browser.DisposeAsync();

    [Fact]
    public async Task Passkey_WithRememberMeTicked_StaysSignedInFor14Days()
    {
        await LogInWithPasskeyAsync(rememberMe: true);

        var cookie = await SignInCookieAsync();
        var expires = DateTimeOffset.FromUnixTimeSeconds((long)cookie.Expires);
        Assert.InRange(expires - DateTimeOffset.UtcNow, TimeSpan.FromDays(13.9), TimeSpan.FromDays(14.1));
    }

    [Fact]
    public async Task Passkey_WithRememberMeUnticked_SignsInOnlyUntilTheBrowserCloses()
    {
        await LogInWithPasskeyAsync(rememberMe: false);

        Assert.Equal(-1, (await SignInCookieAsync()).Expires);
    }

    [Fact]
    public async Task Passkey_SignsInAsThePasskeysOwner()
    {
        await LogInWithPasskeyAsync(rememberMe: true);

        await page.GotoAsync("/Account/Manage");
        Assert.Contains(email, await page.ContentAsync());
    }

    [Fact]
    public async Task Passkey_OpensAdminPages_ForAnAdmin()
    {
        await MakeAdminAsync();

        await LogInWithPasskeyAsync(rememberMe: true);

        await page.GotoAsync("/admin/users");
        Assert.Contains("Add user", await page.ContentAsync());
    }

    [Fact]
    public async Task Password_DoesNotOpenAdminPages_ForAnAdminWithAPasskey()
    {
        await MakeAdminAsync();
        await page.GotoAsync("/Account/Login");
        await page.FillAsync("[name='Input.Email']", email);
        await page.FillAsync("[name='Input.Password']", FarmsleyAppFactory.Password);
        await page.ClickAsync("button.btn-primary[type=submit]");
        await page.WaitForURLAsync($"{fixture.Url}/");

        await page.GotoAsync("/admin/users");

        Assert.Contains("/Account/AccessDenied", page.Url);
        Assert.Contains("Admin pages need a passkey or an authenticator app", await page.ContentAsync());
    }

    private async Task MakeAdminAsync()
    {
        using var scope = fixture.App.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await users.AddToRoleAsync((await users.FindByEmailAsync(email))!, Roles.Admin)).Succeeded);
    }

    private async Task LogInWithPasskeyAsync(bool rememberMe)
    {
        await page.GotoAsync("/Account/Login");
        await page.SetCheckedAsync("[name='Input.RememberMe']", rememberMe);
        await SetPasskeyAnswersAsync(true);
        try
        {
            await page.ClickAsync("text=Log in with a passkey", new() { Timeout = 3_000 });
        }
        catch (Exception e) when (e is TimeoutException or PlaywrightException)
        {
        }
        await page.WaitForURLAsync($"{fixture.Url}/");
    }

    private Task SetPasskeyAnswersAsync(bool enabled) =>
        devtools.SendAsync("WebAuthn.setAutomaticPresenceSimulation", new Dictionary<string, object>
        {
            ["authenticatorId"] = authenticator,
            ["enabled"] = enabled,
        });

    private async Task<BrowserContextCookiesResult> SignInCookieAsync() =>
        Assert.Single(await browser.CookiesAsync(), c => c.Name == SignInCookie);
}
