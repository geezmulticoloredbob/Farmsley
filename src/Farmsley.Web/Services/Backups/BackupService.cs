namespace Farmsley.Web.Services.Backups;

/// <summary>Makes a backup (see <see cref="BackupArchive"/>) and saves it to the configured store.</summary>
public sealed class BackupService(
    IBackupStore store,
    string databasePath,
    string? keysFolder,
    TimeProvider time,
    ILogger<BackupService> logger)
{
    /// <summary>
    /// Backs up now and returns the backup's name, e.g. "2026/12/farmsley-2026-12-09-020000-daily.zip" (farm time), or
    /// null if there's no database yet. <paramref name="reason"/> ("startup", "daily") goes in the name.
    /// </summary>
    public async Task<string?> RunAsync(string reason, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(databasePath))
        {
            return null;
        }

        var now = time.GetLocalNow();
        var name = $"{now:yyyy}/{now:MM}/farmsley-{now:yyyy-MM-dd-HHmmss}-{reason}.zip";

        // Build the zip in a temp file rather than memory: the farm's data only grows.
        var tempPath = Path.GetTempFileName();
        try
        {
            await using (var zip = new FileStream(tempPath, FileMode.Create))
            {
                BackupArchive.Write(databasePath, keysFolder, zip);
            }
            await using (var zip = File.OpenRead(tempPath))
            {
                await store.SaveAsync(name, zip, cancellationToken);
            }
        }
        finally
        {
            File.Delete(tempPath);
        }

        logger.LogInformation("Backup saved: {Name}", name);
        return name;
    }

    /// <summary>
    /// Like <see cref="RunAsync"/>, but a failure is logged rather than thrown: a backup problem shouldn't take the
    /// farm's app down with it.
    /// </summary>
    public async Task<string?> TryRunAsync(string reason, CancellationToken cancellationToken = default)
    {
        try
        {
            return await RunAsync(reason, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "The {Reason} backup failed", reason);
            return null;
        }
    }
}

/// <summary>Backs up once a day at Backup:DailyAt in farm time (default 02:00), while the app is running.</summary>
public sealed class DailyBackup(BackupService backups, IConfiguration configuration, TimeProvider time) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var at = TimeOnly.Parse(configuration["Backup:DailyAt"] ?? "02:00", System.Globalization.CultureInfo.InvariantCulture);
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(DelayUntilNext(time.GetLocalNow(), at), time, stoppingToken);
            await backups.TryRunAsync("daily", stoppingToken);
        }
    }

    /// <summary>How long from <paramref name="now"/> until the next <paramref name="at"/> o'clock (tomorrow's if it's passed).</summary>
    public static TimeSpan DelayUntilNext(DateTimeOffset now, TimeOnly at)
    {
        var today = new DateTimeOffset(DateOnly.FromDateTime(now.DateTime).ToDateTime(at), now.Offset);
        var next = today > now ? today : today.AddDays(1);
        return next - now;
    }
}
