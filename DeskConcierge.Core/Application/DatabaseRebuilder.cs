using DeskConcierge.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace DeskConcierge.Core.Application;

public sealed class DatabaseRebuilder
{
    private readonly IDocumentArchive _archive;
    private readonly IDocumentRepository _repository;
    private readonly ILogger<DatabaseRebuilder> _logger;

    public DatabaseRebuilder(IDocumentArchive archive, IDocumentRepository repository, ILogger<DatabaseRebuilder> logger)
    {
        _archive = archive;
        _repository = repository;
        _logger = logger;
    }

    public async Task<int> RebuildAsync(CancellationToken cancellationToken = default)
    {
        var documents = await _archive.ReadSidecarsAsync(cancellationToken);
        var added = 0;
        foreach (var document in documents)
        {
            if (await _repository.FindByHashAsync(document.ContentHash, cancellationToken) is not null)
                continue;

            await _repository.AddAsync(document, cancellationToken);
            added++;
        }

        _logger.LogInformation("rebuilt {Added} of {Total} document(s) from sidecars", added, documents.Count);
        return added;
    }
}
