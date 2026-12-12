using System.IO.Compression;
using Farmsley.Web.Services.Backups;
using Microsoft.Data.Sqlite;

namespace Farmsley.Tests.Services;

public sealed class BackupArchiveTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("farmsley-archive-test-").FullName;

    private string Data => Path.Combine(folder, "data");
    private string DatabasePath => Path.Combine(Data, "app.db");
    private string KeysFolder => Path.Combine(Data, "keys");
    private string RestoreFolder => Path.Combine(folder, "restored");

    public BackupArchiveTests()
    {
        Directory.CreateDirectory(KeysFolder);
        Execute(DatabasePath, "CREATE TABLE Farm (Name TEXT); INSERT INTO Farm VALUES ('Yass');");
        File.WriteAllText(Path.Combine(KeysFolder, "key-1.xml"), "<key id=\"1\" />");
    }

    [Fact]
    public void Backup_ThenRestore_GivesBackTheDatabaseAndKeys()
    {
        RoundTrip(KeysFolder);

        Assert.Equal(["Yass"], FarmNames(Path.Combine(RestoreFolder, "app.db")));
        Assert.Equal("<key id=\"1\" />", File.ReadAllText(Path.Combine(RestoreFolder, "keys", "key-1.xml")));
    }

    [Fact]
    public void WithoutAKeysFolder_TheBackupHasJustTheDatabase()
    {
        using var zip = new MemoryStream();
        BackupArchive.Write(DatabasePath, keysFolder: null, zip);

        zip.Position = 0;
        using var archive = new ZipArchive(zip);
        Assert.Equal(["app.db"], archive.Entries.Select(e => e.FullName));
    }

    [Fact]
    public void AWriteStillInProgress_IsLeftOut()
    {
        Execute(DatabasePath, "PRAGMA journal_mode = wal;");
        using var writer = Open(DatabasePath);
        using var transaction = writer.BeginTransaction();
        using var insert = writer.CreateCommand();
        insert.CommandText = "INSERT INTO Farm VALUES ('half done')";
        insert.ExecuteNonQuery();

        RoundTrip(KeysFolder);

        Assert.Equal(["Yass"], FarmNames(Path.Combine(RestoreFolder, "app.db")));
    }

    [Fact]
    public void AMissingDatabase_IsAnError_NotAnEmptyBackup()
    {
        using var zip = new MemoryStream();

        Assert.Throws<SqliteException>(() => BackupArchive.Write(Path.Combine(folder, "nope.db"), null, zip));
        Assert.False(File.Exists(Path.Combine(folder, "nope.db")));
    }

    [Fact]
    public void Restore_RemovesTheOldDatabasesLeftoverJournalFiles()
    {
        Directory.CreateDirectory(RestoreFolder);
        File.WriteAllText(Path.Combine(RestoreFolder, "app.db-wal"), "old");
        File.WriteAllText(Path.Combine(RestoreFolder, "app.db-journal"), "old");

        RoundTrip(KeysFolder);

        Assert.Equal(["app.db"], Directory.GetFiles(RestoreFolder).Select(Path.GetFileName));
    }

    [Fact]
    public void Restore_RefusesAZipThatIsntABackup()
    {
        using var zip = ZipWith("photo.jpg");

        Assert.Throws<InvalidDataException>(() => BackupArchive.Restore(zip, RestoreFolder));
    }

    [Fact]
    public void Restore_OnlyWritesTheDatabaseAndKeyFiles()
    {
        using var zip = ZipWith("app.db", "keys/key-2.xml", "keys/../escape.xml", "keys/sub/key-3.xml", "Program.cs");

        BackupArchive.Restore(zip, RestoreFolder);

        var written = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(RestoreFolder, f).Replace('\\', '/'))
            .Where(f => !f.StartsWith("../data/"));
        Assert.Equal(["app.db", "keys/key-2.xml"], written.Order());
    }

    private void RoundTrip(string? keysFolder)
    {
        using var zip = new MemoryStream();
        BackupArchive.Write(DatabasePath, keysFolder, zip);
        zip.Position = 0;
        BackupArchive.Restore(zip, RestoreFolder);
    }

    private static MemoryStream ZipWith(params string[] names)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in names)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write("x");
            }
        }
        stream.Position = 0;
        return stream;
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection($"DataSource={path};Pooling=False");
        connection.Open();
        return connection;
    }

    private static void Execute(string path, string sql)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static List<string> FarmNames(string path)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Name FROM Farm";
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }
        return names;
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);
}
