using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Farmsley.Tests.Web;

public class LoggingTests
{
    [Fact]
    public async Task DatabaseQueries_AreNotLogged_ButDatabaseProblemsAre()
    {
        // Every query at Information floods the server's small log space (1 GB on the Free plan) and buries
        // the lines that matter, like backups and startup.
        await using var app = new FarmsleyAppFactory();
        var queries = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Microsoft.EntityFrameworkCore.Database.Command");

        Assert.False(queries.IsEnabled(LogLevel.Information));
        Assert.True(queries.IsEnabled(LogLevel.Warning));
    }

    [Fact]
    public async Task TheAppsOwnMessages_AreStillLogged()
    {
        await using var app = new FarmsleyAppFactory();
        var backups = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Farmsley.Web.Services.Backups.BackupService");

        Assert.True(backups.IsEnabled(LogLevel.Information)); // "Backup saved: ..."
    }
}
