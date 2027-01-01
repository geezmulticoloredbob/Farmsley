using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using System.Security.Cryptography;
using Farmsley.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Farmsley.Tests.Web;

/// <summary>
/// Runs the real app in memory against a throwaway SQLite file, with an admin and a member seeded through configuration.
/// </summary>
public sealed partial class FarmsleyAppFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@farmsley.test";
    public const string MemberEmail = "member@farmsley.test";
    public const string Password = "Test-Passw0rd!";

    // The database's folder doesn't exist yet, like /home/data on a fresh Azure server: the app has to create it.
    private readonly string databaseFolder = Path.Combine(Path.GetTempPath(), $"farmsley-test-{Guid.NewGuid():N}", "data");
    private readonly IReadOnlyDictionary<string, string> extraSettings;
    private readonly Action<IServiceCollection> extraServices;

    public FarmsleyAppFactory() : this(new Dictionary<string, string>(), _ => { }) { }

    private FarmsleyAppFactory(IReadOnlyDictionary<string, string> extraSettings, Action<IServiceCollection> extraServices)
    {
        this.extraSettings = extraSettings;
        this.extraServices = extraServices;
    }

    /// <summary>An app with more configuration, e.g. WEBSITE_SITE_NAME to start it as if on Azure App Service.</summary>
    public static FarmsleyAppFactory With(IReadOnlyDictionary<string, string> extraSettings) => new(extraSettings, _ => { });

    public static FarmsleyAppFactory WithServices(Action<IServiceCollection> extraServices) => new(new Dictionary<string, string>(), extraServices);

    public string DatabaseFolder => databaseFolder;
    public string DatabasePath => Path.Combine(databaseFolder, "app.db");
    private string databasePath => DatabasePath;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing" rather than Development keeps the developer's user secrets (and their seed accounts) out of the tests.
        builder.UseEnvironment("Testing");
        builder.UseStaticWebAssets();
        builder.UseSetting("ConnectionStrings:DefaultConnection", $"DataSource={databasePath}");
        builder.UseSetting("Seed:Users:0:Email", AdminEmail);
        builder.UseSetting("Seed:Users:0:Password", Password);
        builder.UseSetting("Seed:Users:0:Admin", "true");
        builder.UseSetting("Seed:Users:1:Email", MemberEmail);
        builder.UseSetting("Seed:Users:1:Password", Password);
        builder.UseSetting("Seed:Users:1:Admin", "false");
        foreach (var (key, value) in extraSettings)
        {
            builder.UseSetting(key, value);
        }
        builder.ConfigureTestServices(extraServices);
    }

    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    /// <summary>Logs in through the real login form and returns a client carrying the auth cookie, or the failed response.</summary>
    public async Task<(HttpClient Client, HttpResponseMessage Response)> LogInAsync(string email, string password)
    {
        var client = CreateBrowser();
        var page = await client.GetStringAsync("/Account/Login");
        var token = AntiforgeryToken().Match(page).Groups[1].Value;

        var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["_handler"] = "login",
            ["Input.Email"] = email,
            ["Input.Password"] = password,
        }));
        return (client, response);
    }

    public async Task<HttpClient> LogInAsAsync(string email)
    {
        var (client, response) = await LogInAsync(email, Password);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return client;
    }

    public async Task<HttpClient> LogInAsAdminWithAuthenticatorAsync()
    {
        var email = $"admin-{Guid.NewGuid():N}@farmsley.test";
        string key;
        using (var scope = Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, Roles.Admin)).Succeeded);
            await users.ResetAuthenticatorKeyAsync(user);
            await users.SetTwoFactorEnabledAsync(user, true);
            key = (await users.GetAuthenticatorKeyAsync(user))!;
        }

        var (client, response) = await LogInAsync(email, Password);
        Assert.StartsWith("/Account/LoginWith2fa", response.Headers.Location!.PathAndQuery);
        var page = await client.GetStringAsync(response.Headers.Location);
        var done = await client.PostAsync(response.Headers.Location, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = AntiforgeryToken().Match(page).Groups[1].Value,
            ["_handler"] = "login-with-2fa",
            ["Input.TwoFactorCode"] = AuthenticatorCode(key),
        }));
        Assert.Equal(HttpStatusCode.Redirect, done.StatusCode);
        Assert.DoesNotContain("LoginWith2fa", done.Headers.Location!.OriginalString);
        return client;
    }

    private static string AuthenticatorCode(string base32Key)
    {
        var bits = string.Concat(base32Key.TrimEnd('=').ToUpperInvariant()
            .Select(c => Convert.ToString("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(c), 2).PadLeft(5, '0')));
        var secret = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
        var counter = BitConverter.GetBytes(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        if (BitConverter.IsLittleEndian) Array.Reverse(counter);
        var hash = HMACSHA1.HashData(secret, counter);
        var offset = hash[^1] & 0x0F;
        var number = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (number % 1_000_000).ToString("D6");
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(Path.GetDirectoryName(databaseFolder)!, recursive: true);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();
}
