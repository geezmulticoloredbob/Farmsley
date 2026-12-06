using Farmsley.Web.Data;

namespace Farmsley.Tests.Data;

public class SqliteDataFolderTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"farmsley-folder-{Guid.NewGuid():N}");

    [Fact]
    public void CreatesTheMissingFolder()
    {
        var folder = Path.Combine(root, "home", "data");

        SqliteDataFolder.EnsureExists($"DataSource={Path.Combine(folder, "app.db")};Cache=Shared");

        Assert.True(Directory.Exists(folder));
        Assert.False(File.Exists(Path.Combine(folder, "app.db"))); // the file is SQLite's job
    }

    [Fact]
    public void LeavesAnExistingFolderAlone()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "keep.txt"), "x");

        SqliteDataFolder.EnsureExists($"DataSource={Path.Combine(root, "app.db")}");

        Assert.True(File.Exists(Path.Combine(root, "keep.txt")));
    }

    [Theory]
    [InlineData("DataSource=:memory:")]
    [InlineData("DataSource=file::memory:?cache=shared")]
    [InlineData("DataSource=")]
    public void IgnoresInMemoryDatabases(string connectionString)
    {
        SqliteDataFolder.EnsureExists(connectionString); // no exception, nothing to create
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
