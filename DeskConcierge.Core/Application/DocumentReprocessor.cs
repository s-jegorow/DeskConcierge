using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Domain;
using Microsoft.Extensions.Logging;

namespace DeskConcierge.Core.Application;

// sends done or failed docs through the pipeline again
public sealed class DocumentReprocessor
{
    private readonly IDocumentRepository _repository;
    private readonly DocumentQueue _queue;
    private readonly ILogger<DocumentReprocessor> _logger;

    public DocumentReprocessor(IDocumentRepository repository, DocumentQueue queue, ILogger<DocumentReprocessor> logger)
    {
        _repository = repository;
        _queue = queue;
        _logger = logger;
    }

    public async Task<bool> ReprocessAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        var document = await _repository.GetByIdAsync(documentId, cancellationToken);
        if (document is null || !CanReprocess(document))
            return false;

        await QueueAsync(document, cancellationToken);
        return true;
    }

    public async Task<int> ReprocessAllAsync(CancellationToken cancellationToken = default)
    {
        var documents = await _repository.GetAllAsync(cancellationToken);
        var queued = 0;
        foreach (var document in documents.Where(CanReprocess))
        {
            await QueueAsync(document, cancellationToken);
            queued++;
        }

        _logger.LogInformation("queued {Count} document(s) for reprocessing", queued);
        return queued;
    }

    private static bool CanReprocess(Document document)
        => (document.Status is DocumentStatus.Done or DocumentStatus.Failed) && File.Exists(document.OriginalPath);

    private async Task QueueAsync(Document document, CancellationToken cancellationToken)
    {
        document.MarkPending();
        await _repository.UpdateAsync(document, cancellationToken);
        _queue.Enqueue(document.Id);
    }
}
