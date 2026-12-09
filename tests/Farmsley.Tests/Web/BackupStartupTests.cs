using System.Net;
using Farmsley.Web.Data;
using Farmsley.Web.Domain;
using Farmsley.Web.Services.Backups;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Farmsley.Tests.Web;

/// <summary>Backups as the real app runs them: settings, the backup on startup, and restoring into a fresh server.</summary>
public sealed class BackupStartupTests : IDisposable
{
    private readonly string backupFolder = Path.Combine(Path.GetTempPath(), $"farmsley-backups-{Guid.NewGuid():N}");

    private Dictionary<string, string> Settings(bool onAppService = false)
    {
        var settings = new Dictionary<string, string> { ["Backup:Folder"] = backupFolder };
        if (onAppService)
        {
            settings["WEBSITE_SITE_NAME"] = "farmsley";
        }
        return settings;
    }

    [Fact]
    public async Task OnStartup_TheExistingDatabaseIsBackedUp_BeforeMigrationsTouchIt()
    {
        await using var app = FarmsleyAppFactory.With(Settings());
        // The database the previous version left behind, before any of this version's migrations.
        Directory.CreateDirectory(app.DatabaseFolder);
        using (var old = new SqliteConnection($"DataSource={app.DatabasePath};Pooling=False"))
        {
            old.Open();
            using var command = old.CreateCommand();
            command.CommandText = "CREATE TABLE FromLastVersion (Id INTEGER)";
            command.ExecuteNonQuery();
        }

        app.CreateBrowser(); // starts the app

        var backup = Assert.Single(Directory.GetFiles(backupFolder, "*-startup.zip", SearchOption.AllDirectories));
        var restored = Path.Combine(backupFolder, "restored");
        using (var zip = File.OpenRead(backup))
        {
            BackupArchive.Restore(zip, restored);
        }
        Assert.Equal(["FromLastVersion"], TableNames(Path.Combine(restored, "app.db")));
    }

    [Fact]
    public async Task OnFirstStart_ThereIsNoDatabaseYet_SoNoBackup()
    {
        await using var app = FarmsleyAppFactory.With(Settings());
        app.CreateBrowser();

        Assert.False(Directory.Exists(backupFolder));
    }

    [Fact]
    public async Task WithNoBackupSettings_BackupsAreOff()
    {
        await using var app = new FarmsleyAppFactory();

        Assert.Null(app.Services.GetService<BackupService>());
        Assert.DoesNotContain(app.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>(), s => s is DailyBackup);
    }

    [Fact]
    public async Task WithAContainerUri_BackupsGoToBlobStorage()
    {
        var uri = "https://farmsleytest.blob.core.windows.net/backups";
        await using var app = FarmsleyAppFactory.With(new Dictionary<string, string> { ["Backup:ContainerUri"] = uri });

        var store = Assert.IsType<BlobBackupStore>(app.Services.GetRequiredService<IBackupStore>());
        Assert.Equal(new Uri(uri), store.ContainerUri);
        Assert.Contains(app.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>(), s => s is DailyBackup);
    }

    [Fact]
    public async Task ABackup_RestoredOnAFreshServer_HasTheDataAndKeepsPeopleSignedIn()
    {
        // The old server: some farm data, and someone signed in.
        string backupName;
        string signInCookie;
        await using (var oldServer = FarmsleyAppFactory.With(Settings(onAppService: true)))
        {
            var (_, login) = await oldServer.LogInAsync(FarmsleyAppFactory.MemberEmail, FarmsleyAppFactory.Password);
            signInCookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(".AspNetCore.Identity.Application="));
            await using (var db = await oldServer.Services.GetRequiredService<IDbContextFactory<ApplicationDbContext>>().CreateDbContextAsync())
            {
                db.Breeds.Add(new Breed { Name = "Murray Grey" });
                await db.SaveChangesAsync();
            }
            backupName = (await oldServer.Services.GetRequiredService<BackupService>().RunAsync("manual"))!;
        }

        // The new server: restore the backup into its empty data folder, then start it.
        await using var newServer = FarmsleyAppFactory.With(Settings(onAppService: true));
        using (var zip = File.OpenRead(Path.Combine(backupFolder, backupName)))
        {
            BackupArchive.Restore(zip, newServer.DatabaseFolder);
        }

        await using (var db = await newServer.Services.GetRequiredService<IDbContextFactory<ApplicationDbContext>>().CreateDbContextAsync())
        {
            Assert.Contains(await db.Breeds.Select(b => b.Name).ToListAsync(), n => n == "Murray Grey");
        }
        var browser = newServer.CreateBrowser();
        browser.DefaultRequestHeaders.Add("Cookie", signInCookie.Split(';')[0]);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/animals")).StatusCode);
    }

    private static List<string> TableNames(string path)
    {
        using var connection = new SqliteConnection($"DataSource={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name";
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }
        return names;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(backupFolder))
        {
            Directory.Delete(backupFolder, recursive: true);
        }
    }
}
