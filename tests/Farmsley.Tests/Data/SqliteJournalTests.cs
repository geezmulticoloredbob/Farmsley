using Farmsley.Web.Data;
using Microsoft.Data.Sqlite;

namespace Farmsley.Tests.Data;

public class SqliteJournalTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"farmsley-journal-{Guid.NewGuid():N}");

    public SqliteJournalTests() => Directory.CreateDirectory(folder);

    private string ConnectionString(string file = "app.db") => $"DataSource={Path.Combine(folder, file)};Pooling=False";

    [Fact]
    public void SwitchesAWalDatabaseToDelete_AndItStays()
    {
        Assert.Equal("wal", SqliteJournal.SetMode(ConnectionString(), "wal"));

        Assert.Equal("delete", SqliteJournal.SetMode(ConnectionString(), "delete"));

        Assert.Equal("delete", SqliteJournal.GetMode(ConnectionString())); // a fresh connection still sees it
    }

    [Fact]
    public void CreatesAMissingDatabaseFile_InTheChosenMode()
    {
        var path = Path.Combine(folder, "new.db");

        SqliteJournal.SetMode(ConnectionString("new.db"), "delete");

        Assert.True(File.Exists(path));
        Assert.Equal("delete", SqliteJournal.GetMode(ConnectionString("new.db")));
    }

    [Theory]
    [InlineData("Delete")]
    [InlineData(" delete ")]
    public void AcceptsAnyCaseAndSpacing(string mode)
    {
        Assert.Equal("delete", SqliteJournal.SetMode(ConnectionString(), mode));
    }

    [Fact]
    public void RejectsUnknownModes()
    {
        // "truncate" and "persist" only last for one connection; "off" and "memory" risk corruption on a crash.
        Assert.Throws<ArgumentException>(() => SqliteJournal.SetMode(ConnectionString(), "truncate"));
        Assert.Throws<ArgumentException>(() => SqliteJournal.SetMode(ConnectionString(), "off"));
        Assert.Throws<ArgumentException>(() => SqliteJournal.SetMode(ConnectionString(), "delete; DROP TABLE x"));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(folder, recursive: true);
    }
}
