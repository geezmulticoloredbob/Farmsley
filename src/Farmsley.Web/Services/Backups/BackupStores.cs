using Azure.Identity;
using Azure.Storage.Blobs;

namespace Farmsley.Web.Services.Backups;

/// <summary>Somewhere to keep backup files.</summary>
public interface IBackupStore
{
    Task SaveAsync(string name, Stream content, CancellationToken cancellationToken);
}

/// <summary>
/// An Azure Blob Storage container. On App Service the web app signs in with its managed identity, so no storage
/// key or connection string is stored anywhere; locally, DefaultAzureCredential falls back to your az login.
/// </summary>
public sealed class BlobBackupStore(Uri containerUri) : IBackupStore
{
    private readonly BlobContainerClient container = new(containerUri, new DefaultAzureCredential());

    public Uri ContainerUri => containerUri;

    public async Task SaveAsync(string name, Stream content, CancellationToken cancellationToken) =>
        await container.GetBlobClient(name).UploadAsync(content, overwrite: false, cancellationToken);
}

/// <summary>A folder on disk: for trying backups locally, and for tests.</summary>
public sealed class FolderBackupStore(string folder) : IBackupStore
{
    public string Folder => folder;

    public async Task SaveAsync(string name, Stream content, CancellationToken cancellationToken)
    {
        var path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.CreateNew);
        await content.CopyToAsync(file, cancellationToken);
    }
}

public static class BackupStores
{
    /// <summary>
    /// Backup:ContainerUri (a blob container) or Backup:Folder, whichever is set; null means backups are off.
    /// </summary>
    public static IBackupStore? FromConfiguration(IConfiguration configuration)
    {
        if (configuration["Backup:ContainerUri"] is { Length: > 0 } containerUri)
        {
            return new BlobBackupStore(new Uri(containerUri));
        }
        if (configuration["Backup:Folder"] is { Length: > 0 } folder)
        {
            return new FolderBackupStore(Path.GetFullPath(folder));
        }
        return null;
    }
}
