using System.Text.Encodings.Web;
using System.Text.Json;
using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Domain;
using DeskConcierge.Core.Pipeline;

namespace DeskConcierge.Infrastructure.Storage;

public sealed class FileSystemDocumentArchive : IDocumentArchive
{
    private readonly string _storePath;

    // relaxed encoder so umlauts stay readable in the sidecar instead of \u00fc escapes
    private static readonly JsonSerializerOptions SidecarJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public FileSystemDocumentArchive(StorageOptions options)
    {
        _storePath = options.StorePath;
    }

    public async Task<string> FileAsync(Document document, CancellationToken cancellationToken = default)
    {
        var source = document.OriginalPath;
        var relative = ArchivePathBuilder.BuildRelativePath(
            document.CreatedAt, document.Sender, document.InvoiceNumber, document.ContentHash, Path.GetExtension(source));

        var target = Path.Combine(_storePath, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        // content hash already dedups identical uploads; guard anyway against a name clash
        if (File.Exists(target))
            target = MakeUnique(target, document.ContentHash);

        File.Move(source, target);
        await WriteSidecarAsync(document, target, cancellationToken);

        return Path.GetFullPath(target);
    }

    public Task UpdateSidecarAsync(Document document, CancellationToken cancellationToken = default)
        => WriteSidecarAsync(document, document.OriginalPath, cancellationToken);

    public Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
    {
        DeleteIfExists(document.OriginalPath);
        DeleteIfExists(document.OriginalPath + ".json");
        return Task.CompletedTask;
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }

    private static string MakeUnique(string target, string contentHash)
    {
        var dir = Path.GetDirectoryName(target)!;
        var name = Path.GetFileNameWithoutExtension(target);
        var ext = Path.GetExtension(target);
        var suffix = contentHash.Length >= 8 ? contentHash[..8] : contentHash;
        return Path.Combine(dir, $"{name}_{suffix}{ext}");
    }

    // sidecar next to the original, so the db can be rebuilt from it
    private static async Task WriteSidecarAsync(Document document, string target, CancellationToken cancellationToken)
    {
        var appointments = document.GetAppointments();

        var sidecar = new
        {
            id = document.Id,
            contentHash = document.ContentHash,
            uploadedAt = document.CreatedAt,
            ocr = new { confidence = document.OcrConfidence, text = document.OcrText },
            fields = new
            {
                iban = document.Iban,
                date = document.Date,
                amount = document.Amount,
                invoiceNumber = document.InvoiceNumber
            },
            analysis = new
            {
                sender = document.Sender,
                type = document.DocumentType,
                summary = document.Summary,
                actionRequired = document.ActionRequired,
                appointments
            }
        };

        var json = JsonSerializer.Serialize(sidecar, SidecarJson);
        await File.WriteAllTextAsync(target + ".json", json, cancellationToken);
    }
}
