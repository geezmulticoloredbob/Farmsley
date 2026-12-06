using Microsoft.Data.Sqlite;

namespace Farmsley.Web.Data;

public static class SqliteDataFolder
{
    /// <summary>
    /// Creates the folder the SQLite database file lives in, if it's missing. SQLite creates the file itself but not
    /// its folder, so a fresh server (e.g. /home/data on Azure) would otherwise fail on first start.
    /// </summary>
    public static void EnsureExists(string connectionString)
    {
        var dataSource = new SqliteConnectionStringBuilder(connectionString).DataSource;
        if (string.IsNullOrEmpty(dataSource) || dataSource == ":memory:" || dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var folder = Path.GetDirectoryName(Path.GetFullPath(dataSource));
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }
    }
}
