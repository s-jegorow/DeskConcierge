using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Application;
using DeskConcierge.Core.Domain;

namespace DeskConcierge.Api.Workers;

public sealed class DocumentProcessingWorker : BackgroundService
{
    private readonly DocumentQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DocumentProcessingWorker> _logger;

    public DocumentProcessingWorker(DocumentQueue queue, IServiceScopeFactory scopeFactory, ILogger<DocumentProcessingWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // pick up docs that were still pending or processing when the app stopped
            using (var scope = _scopeFactory.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<IDocumentRepository>();
                var documents = await repository.GetAllAsync(stoppingToken);
                foreach (var document in documents.Where(d => d.Status is DocumentStatus.Pending or DocumentStatus.Processing))
                    _queue.Enqueue(document.Id);
            }

            // one doc at a tiem on purpose, ollama only handles one request anyway
            await foreach (var documentId in _queue.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var processor = scope.ServiceProvider.GetRequiredService<DocumentProcessor>();
                    await processor.ProcessAsync(documentId, stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "worker failed on document {Id}", documentId);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation("worker stopped");
        }
    }
}
