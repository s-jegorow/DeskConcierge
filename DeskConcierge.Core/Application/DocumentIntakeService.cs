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
    private readonly DocumentPipeline _pipeline;
    private readonly ILogger<DocumentIntakeService> _logger;

    public DocumentIntakeService(IDocumentRepository repository, IDocumentStorage storage, DocumentPipeline pipeline, ILogger<DocumentIntakeService> logger)
    {
        _repository = repository;
        _storage = storage;
        _pipeline = pipeline;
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

        try
        {
            var document = new Document(storedPath, hash);
            await _pipeline.ProcessAsync(document, cancellationToken);

            await _repository.AddAsync(document, cancellationToken);
            _logger.LogInformation("ingested {FileName} -> {ArchivedPath} (ocr {Confidence:P0})", fileName, document.OriginalPath, document.OcrConfidence / 100f);
            return new IngestResult(IngestOutcome.Created, document);
        }
        catch
        {
            _logger.LogWarning("processing failed for {FileName}, removing it from the inbox", fileName);
            _storage.Delete(storedPath);
            throw;
        }
    }
}
