using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Application;
using DeskConcierge.Core.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DeskConcierge.Core.Tests.Application;

public class DatabaseRebuilderTests
{
    [Fact]
    public async Task RebuildAsync_AddsOnlyDocumentsNotInDb()
    {
        var known = new Document("/store/2026/Amt/a.pdf", "hash-known");
        var missing = new Document("/store/2026/Amt/b.pdf", "hash-missing");
        var repository = new FakeRepository(known);
        var rebuilder = new DatabaseRebuilder(new FakeArchive(known, missing), repository, NullLogger<DatabaseRebuilder>.Instance);

        var added = await rebuilder.RebuildAsync();

        Assert.Equal(1, added);
        Assert.Same(missing, Assert.Single(repository.Saved));
    }

    private sealed class FakeArchive : IDocumentArchive
    {
        private readonly Document[] _sidecars;

        public FakeArchive(params Document[] sidecars) => _sidecars = sidecars;

        public Task<IReadOnlyList<Document>> ReadSidecarsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Document>>(_sidecars);

        public Task<string> FileAsync(Document document, CancellationToken cancellationToken = default)
            => Task.FromResult(document.OriginalPath);

        public Task UpdateSidecarAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class FakeRepository : IDocumentRepository
    {
        private readonly List<Document> _documents;

        public FakeRepository(params Document[] documents) => _documents = documents.ToList();

        public List<Document> Saved { get; } = new();

        public Task AddAsync(Document document, CancellationToken cancellationToken = default)
        {
            Saved.Add(document);
            _documents.Add(document);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<Document?> FindByHashAsync(string contentHash, CancellationToken cancellationToken = default)
            => Task.FromResult(_documents.FirstOrDefault(d => d.ContentHash == contentHash));

        public Task<IReadOnlyList<Document>> GetAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Document>>(_documents);

        public Task<Document?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(_documents.FirstOrDefault(d => d.Id == id));

        public Task<IReadOnlyList<string>> GetSendersAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
    }
}
