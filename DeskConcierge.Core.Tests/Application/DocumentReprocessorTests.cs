using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Application;
using DeskConcierge.Core.Domain;
using DeskConcierge.Core.Pipeline;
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
    public async Task ReprocessInboxAsync_InboxLeftover_ArchivesAndUpdates()
    {
        var inboxFile = CreateTempFile("inbox", "letter.png");
        var document = new Document(inboxFile, "hash-1");
        document.MarkFailed("ocr_failed");
        var repository = new FakeRepository(document);
        var archive = new FakeArchive();
        var reprocessor = new DocumentReprocessor(repository,
            new DocumentPipeline(repository, new FakeOcrEngine(), new FieldExtractor(), new FakeAnalyzer(), archive, NullLogger<DocumentPipeline>.Instance),
            NullLogger<DocumentReprocessor>.Instance);

        var count = await reprocessor.ReprocessInboxAsync();

        Assert.Equal(1, count);
        Assert.Equal(1, archive.FileCount);
        Assert.StartsWith("/store/archived/", document.OriginalPath);
        Assert.Contains(document, repository.Updated);
        Assert.Equal(DocumentStatus.Done, document.Status);
    }

    [Fact]
    public async Task ReprocessInboxAsync_AlreadyArchived_IsSkipped()
    {
        var document = new Document("/store/2026/Acme/file.png", "hash-2");
        var repository = new FakeRepository(document);
        var archive = new FakeArchive();
        var reprocessor = new DocumentReprocessor(repository,
            new DocumentPipeline(repository, new FakeOcrEngine(), new FieldExtractor(), new FakeAnalyzer(), archive, NullLogger<DocumentPipeline>.Instance),
            NullLogger<DocumentReprocessor>.Instance);

        var count = await reprocessor.ReprocessInboxAsync();

        Assert.Equal(0, count);
        Assert.Equal(0, archive.FileCount);
        Assert.Empty(repository.Updated);
    }

    [Fact]
    public async Task ReprocessInboxAsync_InboxRecordButFileGone_IsSkipped()
    {
        var document = new Document("/inbox/missing.png", "hash-3");
        var repository = new FakeRepository(document);
        var archive = new FakeArchive();
        var reprocessor = new DocumentReprocessor(repository,
            new DocumentPipeline(repository, new FakeOcrEngine(), new FieldExtractor(), new FakeAnalyzer(), archive, NullLogger<DocumentPipeline>.Instance),
            NullLogger<DocumentReprocessor>.Instance);

        var count = await reprocessor.ReprocessInboxAsync();

        Assert.Equal(0, count);
        Assert.Equal(0, archive.FileCount);
    }

    private string CreateTempFile(string subfolder, string fileName)
    {
        var dir = Path.Combine(_tempRoot, subfolder);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, fileName);
        File.WriteAllText(path, "x");
        return path;
    }

    private sealed class FakeArchive : IDocumentArchive
    {
        public Task UpdateSidecarAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public int FileCount { get; private set; }

        public Task<string> FileAsync(Document document, CancellationToken cancellationToken = default)
        {
            FileCount++;
            return Task.FromResult($"/store/archived/{document.Id}{Path.GetExtension(document.OriginalPath)}");
        }

        public Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class FakeRepository : IDocumentRepository
    {
        private readonly List<Document> _documents;

        public FakeRepository(params Document[] documents) => _documents = documents.ToList();

        public List<Document> Updated { get; } = new();

        public Task AddAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task UpdateAsync(Document document, CancellationToken cancellationToken = default)
        {
            Updated.Add(document);
            return Task.CompletedTask;
        }

        public Task<Document?> FindByHashAsync(string contentHash, CancellationToken cancellationToken = default)
            => Task.FromResult<Document?>(null);

        public Task<IReadOnlyList<Document>> GetAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Document>>(_documents);

        public Task<Document?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(_documents.FirstOrDefault(d => d.Id == id));

        public Task<IReadOnlyList<string>> GetSendersAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
    }

    private sealed class FakeOcrEngine : IOcrEngine
    {
        public Task<OcrResult> ReadAsync(string filePath, CancellationToken cancellationToken = default)
            => Task.FromResult(new OcrResult("hello world", 90f));
    }

    private sealed class FakeAnalyzer : IDocumentAnalyzer
    {
        public Task<DocumentAnalysis?> AnalyzeAsync(string ocrText, IReadOnlyList<string> knownSenders, CancellationToken cancellationToken = default)
            => Task.FromResult<DocumentAnalysis?>(null);
    }
}
