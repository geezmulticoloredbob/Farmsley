using Farmsley.Web.Data;

namespace Farmsley.Tests.Web;

/// <summary>How the app sets up its storage when started as if on Azure App Service, compared with locally.</summary>
public class AppServiceStartupTests
{
    private static readonly Dictionary<string, string> OnAppService = new() { ["WEBSITE_SITE_NAME"] = "farmsley" };

    [Fact]
    public async Task OnAppService_TheDatabaseUsesTheClassicJournal_NotWal()
    {
        await using var app = FarmsleyAppFactory.With(OnAppService);
        app.CreateBrowser(); // starts the app, which creates and migrates the database

        Assert.Equal("delete", SqliteJournal.GetMode($"DataSource={app.DatabasePath};Pooling=False"));
    }

    [Fact]
    public async Task OnAppService_SignInKeysAreKeptNextToTheDatabase()
    {
        await using var app = FarmsleyAppFactory.With(OnAppService);

        await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail); // signing in needs a key, so one gets written

        var keys = Path.Combine(app.DatabaseFolder, "keys");
        Assert.NotEmpty(Directory.GetFiles(keys, "key-*.xml"));
    }

    [Fact]
    public async Task Locally_NothingChanges()
    {
        await using var app = new FarmsleyAppFactory();
        await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail);

        Assert.Equal("wal", SqliteJournal.GetMode($"DataSource={app.DatabasePath};Pooling=False")); // EF Core's default
        Assert.False(Directory.Exists(Path.Combine(app.DatabaseFolder, "keys")));
    }

    [Fact]
    public async Task JournalMode_CanBeOverriddenInConfiguration()
    {
        await using var app = FarmsleyAppFactory.With(new Dictionary<string, string>(OnAppService) { ["Database:JournalMode"] = "wal" });
        app.CreateBrowser();

        Assert.Equal("wal", SqliteJournal.GetMode($"DataSource={app.DatabasePath};Pooling=False"));
    }
}
