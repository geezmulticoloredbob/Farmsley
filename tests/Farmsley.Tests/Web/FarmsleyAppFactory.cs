using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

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

    public FarmsleyAppFactory() : this(new Dictionary<string, string>()) { }

    private FarmsleyAppFactory(IReadOnlyDictionary<string, string> extraSettings) => this.extraSettings = extraSettings;

    /// <summary>An app with more configuration, e.g. WEBSITE_SITE_NAME to start it as if on Azure App Service.</summary>
    public static FarmsleyAppFactory With(IReadOnlyDictionary<string, string> extraSettings) => new(extraSettings);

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

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(Path.GetDirectoryName(databaseFolder)!, recursive: true);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();
}
