using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Domain;
using Microsoft.Extensions.Logging;

namespace DeskConcierge.Core.Application;

// runs documents that still sit in the inbox back through the pipeline and files them into the archive
public sealed class DocumentReprocessor
{
    private readonly IDocumentRepository _repository;
    private readonly DocumentPipeline _pipeline;
    private readonly ILogger<DocumentReprocessor> _logger;

    public DocumentReprocessor(IDocumentRepository repository, DocumentPipeline pipeline, ILogger<DocumentReprocessor> logger)
    {
        _repository = repository;
        _pipeline = pipeline;
        _logger = logger;
    }

    public async Task<int> ReprocessInboxAsync(CancellationToken cancellationToken = default)
    {
        var documents = await _repository.GetAllAsync(cancellationToken);
        var leftovers = documents
            .Where(d => d.Status is not (DocumentStatus.Pending or DocumentStatus.Processing))
            .Where(d => IsInInbox(d.OriginalPath) && File.Exists(d.OriginalPath))
            .ToList();

        _logger.LogInformation("reprocessing {Count} inbox leftover(s)", leftovers.Count);

        var reprocessed = 0;
        foreach (var document in leftovers)
        {
            await _pipeline.ProcessAsync(document, cancellationToken);
            document.MarkDone();

            await _repository.UpdateAsync(document, cancellationToken);
            _logger.LogInformation("reprocessed {Id} -> {ArchivedPath}", document.Id, document.OriginalPath);
            reprocessed++;
        }

        return reprocessed;
    }

    // a leftover lives in the inbox folder; archived files sit under the store
    private static bool IsInInbox(string path)
        => path.Split('/', '\\').Any(segment => segment.Equals("inbox", StringComparison.OrdinalIgnoreCase));
}
