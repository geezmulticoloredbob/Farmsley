using Farmsley.Web.Services.Backups;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Farmsley.Tests.Services;

public sealed class BackupServiceTests : IDisposable
{
    private static readonly TimeZoneInfo Perth = TimeZoneInfo.FindSystemTimeZoneById("Australia/Perth");

    private readonly string folder = Directory.CreateTempSubdirectory("farmsley-backup-test-").FullName;
    private string DatabasePath => Path.Combine(folder, "app.db");
    private string BackupFolder => Path.Combine(folder, "backups");

    [Fact]
    public async Task Backups_AreNamedByFarmTimeAndReason_AndFiledByMonth()
    {
        CreateDatabase();
        // 18:00 UTC on 8 Dec is 2am on 9 Dec in Perth.
        var service = Service(new FarmClock(new DateTimeOffset(2026, 12, 8, 18, 0, 0, TimeSpan.Zero)));

        var name = await service.RunAsync("daily");

        Assert.Equal("2026/12/farmsley-2026-12-09-020000-daily.zip", name);
        Assert.True(File.Exists(Path.Combine(BackupFolder, "2026", "12", "farmsley-2026-12-09-020000-daily.zip")));
    }

    [Fact]
    public async Task WithNoDatabaseYet_ThereIsNothingToBackUp()
    {
        var name = await Service().RunAsync("startup");

        Assert.Null(name);
        Assert.False(Directory.Exists(BackupFolder));
    }

    [Fact]
    public async Task AFailedBackup_IsLogged_NotThrown()
    {
        CreateDatabase();
        var service = new BackupService(new BrokenStore(), DatabasePath, null, new FarmClock(DateTimeOffset.UtcNow), NullLogger<BackupService>.Instance);

        Assert.Null(await service.TryRunAsync("daily"));
        await Assert.ThrowsAsync<IOException>(() => service.RunAsync("daily"));
    }

    [Theory]
    [InlineData("01:00", "01:00:00")]       // later today
    [InlineData("01:59:30", "00:00:30")]
    [InlineData("02:00", "1.00:00:00")]     // just done: tomorrow's
    [InlineData("23:00", "03:00:00")]       // tomorrow's
    public void TheDailyBackup_WaitsUntilTheNext2am(string now, string expected)
    {
        var today = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.FromHours(8)) + TimeSpan.Parse(now);

        Assert.Equal(TimeSpan.Parse(expected), DailyBackup.DelayUntilNext(today, new TimeOnly(2, 0)));
    }

    private BackupService Service(TimeProvider? time = null) =>
        new(new FolderBackupStore(BackupFolder), DatabasePath, null, time ?? new FarmClock(DateTimeOffset.UtcNow), NullLogger<BackupService>.Instance);

    private void CreateDatabase()
    {
        using var connection = new SqliteConnection($"DataSource={DatabasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE Farm (Name TEXT)";
        command.ExecuteNonQuery();
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>A clock stopped at one moment, in the farm's time zone.</summary>
    private sealed class FarmClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
        public override TimeZoneInfo LocalTimeZone => Perth;
    }

    private sealed class BrokenStore : IBackupStore
    {
        public Task SaveAsync(string name, Stream content, CancellationToken cancellationToken) => throw new IOException("Storage is down");
    }
}
