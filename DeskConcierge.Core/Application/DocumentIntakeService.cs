using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Domain;
using DeskConcierge.Core.Pipeline;
using Microsoft.Extensions.Logging;

namespace DeskConcierge.Core.Application;

public enum IngestOutcome
{
    Created,
    Duplicate
}

public sealed record IngestResult(IngestOutcome Outcome, Document Document);

public sealed class DocumentIntakeService
{
    private readonly IDocumentRepository _repository;
    private readonly IDocumentStorage _storage;
    private readonly DocumentQueue _queue;
    private readonly ILogger<DocumentIntakeService> _logger;

    public DocumentIntakeService(IDocumentRepository repository, IDocumentStorage storage, DocumentQueue queue, ILogger<DocumentIntakeService> logger)
    {
        _repository = repository;
        _storage = storage;
        _queue = queue;
        _logger = logger;
    }

    public async Task<IngestResult> IngestAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        // hash before writing, so a duplicate never touches the inbox
        var hash = Sha256Hasher.Compute(content);

        var existing = await _repository.FindByHashAsync(hash, cancellationToken);
        if (existing is not null)
        {
            _logger.LogInformation("duplicate upload ignored: {FileName} (hash {Hash})", fileName, hash[..8]);
            return new IngestResult(IngestOutcome.Duplicate, existing);
        }

        content.Position = 0;
        var storedPath = await _storage.SaveAsync(content, fileName, cancellationToken);
        _logger.LogInformation("stored {FileName} -> {Path}", fileName, storedPath);

        var document = new Document(storedPath, hash);
        try
        {
            await _repository.AddAsync(document, cancellationToken);
        }
        catch
        {
            _logger.LogWarning("could not save {FileName}, removing it from the inbox", fileName);
            _storage.Delete(storedPath);
            throw;
        }

        _queue.Enqueue(document.Id);
        _logger.LogInformation("queued {FileName} as {Id}", fileName, document.Id);
        return new IngestResult(IngestOutcome.Created, document);
    }
}
