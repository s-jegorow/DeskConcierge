using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Application;
using DeskConcierge.Core.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DeskConcierge.Core.Tests.Application;

public class DocumentReprocessorTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "deskconcierge-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    [Fact]
    public async Task ReprocessAllAsync_DoneAndFailed_AreQueuedAsPending()
    {
        var done = new Document(CreateTempFile("store", "a.pdf"), "hash-1");
        done.MarkDone();
        var failed = new Document(CreateTempFile("inbox", "b.pdf"), "hash-2");
        failed.MarkFailed("ocr_failed");
        var repository = new FakeRepository(done, failed);
        var queue = new DocumentQueue();
        var reprocessor = new DocumentReprocessor(repository, queue, NullLogger<DocumentReprocessor>.Instance);

        var count = await reprocessor.ReprocessAllAsync();

        Assert.Equal(2, count);
        Assert.Equal(DocumentStatus.Pending, done.Status);
        Assert.Equal(DocumentStatus.Pending, failed.Status);
        Assert.Null(failed.ErrorCode);
        Assert.Equal(new[] { done.Id, failed.Id }, await ReadQueuedAsync(queue, 2));
    }

    [Fact]
    public async Task ReprocessAllAsync_SkipsPendingAndMissingFiles()
    {
        var pending = new Document(CreateTempFile("inbox", "a.pdf"), "hash-1");
        var gone = new Document("/store/2026/Amt/missing.pdf", "hash-2");
        gone.MarkDone();
        var repository = new FakeRepository(pending, gone);
        var reprocessor = new DocumentReprocessor(repository, new DocumentQueue(), NullLogger<DocumentReprocessor>.Instance);

        var count = await reprocessor.ReprocessAllAsync();

        Assert.Equal(0, count);
        Assert.Empty(repository.Updated);
    }

    [Fact]
    public async Task ReprocessAsync_UnknownId_ReturnsFalse()
    {
        var reprocessor = new DocumentReprocessor(new FakeRepository(), new DocumentQueue(), NullLogger<DocumentReprocessor>.Instance);

        Assert.False(await reprocessor.ReprocessAsync(Guid.NewGuid()));
    }

    private string CreateTempFile(string subfolder, string fileName)
    {
        var dir = Path.Combine(_tempRoot, subfolder);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, fileName);
        File.WriteAllText(path, "x");
        return path;
    }

    private static async Task<List<Guid>> ReadQueuedAsync(DocumentQueue queue, int count)
    {
        var ids = new List<Guid>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await foreach (var id in queue.ReadAllAsync(timeout.Token))
        {
            ids.Add(id);
            if (ids.Count == count)
                break;
        }
        return ids;
    }

    private sealed class FakeRepository : IDocumentRepository
    {
        private readonly List<Document> _documents;

        public FakeRepository(params Document[] documents) => _documents = documents.ToList();

        public List<Document> Updated { get; } = new();

        public Task AddAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task UpdateAsync(Document document, CancellationToken cancellationToken = default)
        {
            Updated.Add(document);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<Document?> FindByHashAsync(string contentHash, CancellationToken cancellationToken = default)
            => Task.FromResult<Document?>(null);

        public Task<IReadOnlyList<Document>> GetAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Document>>(_documents);

        public Task<Document?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(_documents.FirstOrDefault(d => d.Id == id));

        public Task<IReadOnlyList<string>> GetSendersAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
    }
}
