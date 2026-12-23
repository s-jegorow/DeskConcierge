using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Domain;
using Microsoft.Extensions.Logging;

namespace DeskConcierge.Core.Application;

public sealed class DocumentProcessor
{
    private readonly IDocumentRepository _repository;
    private readonly DocumentPipeline _pipeline;
    private readonly ILogger<DocumentProcessor> _logger;

    public DocumentProcessor(IDocumentRepository repository, DocumentPipeline pipeline, ILogger<DocumentProcessor> logger)
    {
        _repository = repository;
        _pipeline = pipeline;
        _logger = logger;
    }

    public async Task ProcessAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        var document = await _repository.GetByIdAsync(documentId, cancellationToken);
        if (document is null)
        {
            _logger.LogInformation("document {Id} is gone, skipping", documentId);
            return;
        }
        if (document.Status is DocumentStatus.Done or DocumentStatus.Failed)
            return;

        document.MarkProcessing();
        await _repository.UpdateAsync(document, cancellationToken);

        try
        {
            await _pipeline.ProcessAsync(document, cancellationToken);
            document.MarkDone();
            _logger.LogInformation("processed {Id} -> {Path} (ocr {Confidence:P0})", document.Id, document.OriginalPath, document.OcrConfidence / 100f);
        }
        catch (OcrException ex)
        {
            _logger.LogError(ex, "ocr failed for {Id}", document.Id);
            document.MarkFailed(ex.Error == OcrError.Unavailable ? "ocr_unavailable" : "ocr_failed");
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "processing failed for {Id}", document.Id);
            document.MarkFailed("processing_failed");
        }

        await _repository.UpdateAsync(document, cancellationToken);
    }
}
