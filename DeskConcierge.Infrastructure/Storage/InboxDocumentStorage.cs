using DeskConcierge.Core.Abstractions;

namespace DeskConcierge.Infrastructure.Storage;

public sealed class InboxDocumentStorage : IDocumentStorage
{
    private readonly string _inboxPath;

    public InboxDocumentStorage(StorageOptions options)
    {
        _inboxPath = options.InboxPath;
    }

    public async Task<string> SaveAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_inboxPath);

        // strip path parts from the client's filename
        var safeName = Path.GetFileName(fileName);
        var storedPath = Path.Combine(_inboxPath, $"{Guid.NewGuid():N}_{safeName}");

        await using var target = File.Create(storedPath);
        await content.CopyToAsync(target, cancellationToken);

        return Path.GetFullPath(storedPath);
    }

    public void Delete(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }
}
