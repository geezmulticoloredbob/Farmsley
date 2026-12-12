using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace Farmsley.Web.Services.Backups;

/// <summary>
/// Packs everything needed to bring the farm back into one zip: a copy of the database and the sign-in keys.
/// </summary>
public static class BackupArchive
{
    public const string DatabaseEntry = "app.db";
    public const string KeysFolderEntry = "keys/";

    /// <summary>
    /// Writes the zip to <paramref name="output"/>. The database is copied with SQLite's backup API, so the copy is
    /// consistent even while the app is reading and writing it (copying the file itself could catch a half-done write).
    /// </summary>
    public static void Write(string databasePath, string? keysFolder, Stream output)
    {
        var copyFolder = Directory.CreateTempSubdirectory("farmsley-backup-");
        try
        {
            var copyPath = Path.Combine(copyFolder.FullName, DatabaseEntry);
            CopyDatabase(databasePath, copyPath);

            using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
            zip.CreateEntryFromFile(copyPath, DatabaseEntry, CompressionLevel.Optimal);
            if (keysFolder is not null && Directory.Exists(keysFolder))
            {
                foreach (var key in Directory.GetFiles(keysFolder, "*.xml"))
                {
                    zip.CreateEntryFromFile(key, KeysFolderEntry + Path.GetFileName(key), CompressionLevel.Optimal);
                }
            }
        }
        finally
        {
            copyFolder.Delete(recursive: true);
        }
    }

    /// <summary>
    /// Unpacks a backup into a data folder: app.db, plus a keys folder if the backup has keys. Existing files are
    /// replaced, so stop the app first.
    /// </summary>
    public static void Restore(Stream archive, string dataFolder)
    {
        using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.GetEntry(DatabaseEntry) is null)
        {
            throw new InvalidDataException($"This isn't a Farmsley backup: it has no {DatabaseEntry}.");
        }

        Directory.CreateDirectory(dataFolder);
        foreach (var entry in zip.Entries.Where(e => e.FullName == DatabaseEntry || IsKey(e)))
        {
            var target = Path.Combine(dataFolder, entry.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }

        // Journal files from the old database would be applied to the restored one, so remove any left behind.
        foreach (var suffix in new[] { "-wal", "-shm", "-journal" })
        {
            File.Delete(Path.Combine(dataFolder, DatabaseEntry + suffix));
        }
    }

    // Only plain key files directly under keys/: a crafted entry name like "keys/../../x" can't write outside the folder.
    private static bool IsKey(ZipArchiveEntry entry) =>
        entry.FullName.StartsWith(KeysFolderEntry, StringComparison.Ordinal)
        && entry.FullName.Length > KeysFolderEntry.Length
        && Path.GetFileName(entry.FullName) == entry.FullName[KeysFolderEntry.Length..]
        && entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);

    private static void CopyDatabase(string databasePath, string copyPath)
    {
        // ReadWrite (not ReadWriteCreate): a missing database is an error, not an empty backup.
        using var source = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
        }.ToString());
        using var copy = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = copyPath, Pooling = false }.ToString());
        source.Open();
        source.BackupDatabase(copy);
    }
}
