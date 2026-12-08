using Microsoft.Data.Sqlite;

namespace Farmsley.Web.Data;

/// <summary>
/// Sets SQLite's journal mode. EF Core creates databases in WAL mode, which relies on shared memory that network
/// file shares don't reliably support, and Azure App Service's persistent /home drive is one. There the classic
/// "delete" journal is the safe choice: a little less concurrency, which a family farm's few users won't notice.
/// </summary>
public static class SqliteJournal
{
    // Only these two last beyond one connection: WAL is stored in the file, and anything else falls back to "delete".
    private static readonly string[] Modes = ["delete", "wal"];

    /// <summary>
    /// Sets the journal mode of the database file, creating the (empty) file if needed. Run it before migrations:
    /// EF then sees an existing file and doesn't switch a new database to WAL. Returns the mode now in effect.
    /// </summary>
    public static string SetMode(string connectionString, string mode)
    {
        mode = mode.Trim().ToLowerInvariant();
        if (!Modes.Contains(mode))
        {
            throw new ArgumentException($"Unknown SQLite journal mode '{mode}'. Use one of: {string.Join(", ", Modes)}.", nameof(mode));
        }

        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA journal_mode = {mode};";
        return (string)command.ExecuteScalar()!;
    }

    /// <summary>The journal mode the database file is in.</summary>
    public static string GetMode(string connectionString)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode;";
        return (string)command.ExecuteScalar()!;
    }
}
