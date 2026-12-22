using System.Text;
using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Application;
using DeskConcierge.Core.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DeskConcierge.Core.Tests.Application;

public class DocumentIntakeServiceTests
{
    private const string AbcHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    [Fact]
    public async Task IngestAsync_NewContent_StoresSavesAsPendingAndQueues()
    {
        var repository = new FakeRepository();
        var storage = new FakeStorage();
        var queue = new DocumentQueue();
        var service = new DocumentIntakeService(repository, storage, queue, NullLogger<DocumentIntakeService>.Instance);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        var result = await service.IngestAsync(content, "scan.pdf");

        Assert.Equal(IngestOutcome.Created, result.Outcome);
        Assert.Equal(AbcHash, result.Document.ContentHash);
        Assert.Equal(DocumentStatus.Pending, result.Document.Status);
        Assert.Equal("/inbox/scan.pdf", result.Document.OriginalPath);
        Assert.Single(repository.Saved);
        Assert.Equal(1, storage.SaveCount);
        Assert.Equal(result.Document.Id, await FirstQueuedAsync(queue));
    }

    [Fact]
    public async Task IngestAsync_DuplicateContent_SkipsStorageAndReturnsExisting()
    {
        var existing = new Document("/inbox/old.pdf", AbcHash);
        var repository = new FakeRepository(existing);
        var storage = new FakeStorage();
        var service = new DocumentIntakeService(repository, storage, new DocumentQueue(), NullLogger<DocumentIntakeService>.Instance);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        var result = await service.IngestAsync(content, "scan.pdf");

        Assert.Equal(IngestOutcome.Duplicate, result.Outcome);
        Assert.Same(existing, result.Document);
        Assert.Empty(repository.Saved);
        Assert.Equal(0, storage.SaveCount);
    }

    private static async Task<Guid> FirstQueuedAsync(DocumentQueue queue)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await foreach (var id in queue.ReadAllAsync(timeout.Token))
            return id;
        return Guid.Empty;
    }

    private sealed class FakeRepository : IDocumentRepository
    {
        private readonly List<Document> _documents;

        public FakeRepository(params Document[] documents) => _documents = documents.ToList();

        public List<Document> Saved { get; } = new();
        public List<string> Senders { get; } = new();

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
            => Task.FromResult<IReadOnlyList<string>>(Senders);
    }

    private sealed class FakeStorage : IDocumentStorage
    {
        public int SaveCount { get; private set; }

        public Task<string> SaveAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult($"/inbox/{fileName}");
        }

        public void Delete(string path) { }
    }
}
