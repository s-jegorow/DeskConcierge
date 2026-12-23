using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Application;
using DeskConcierge.Core.Domain;
using DeskConcierge.Core.Pipeline;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DeskConcierge.Core.Tests.Application;

public class DocumentProcessorTests
{
    [Fact]
    public async Task ProcessAsync_Success_AppliesResultsAndMarksDone()
    {
        var document = new Document("/inbox/scan.pdf", "hash-1");
        var repository = new FakeRepository(document);
        var analysis = new DocumentAnalysis("Stadtwerke Musterstadt", "Rechnung", "Stromabrechnung.",
            new[] { new Appointment("30.06.2026", "Zahlungsziel") }, true);
        var processor = CreateProcessor(repository, new FakeOcrEngine("Bitte zahlen auf DE89 3704 0044 0532 0130 00"), new FakeAnalyzer(analysis));

        await processor.ProcessAsync(document.Id);

        Assert.Equal(DocumentStatus.Done, document.Status);
        Assert.NotNull(document.ProcessingStartedAt);
        Assert.Equal("DE89370400440532013000", document.Iban);
        Assert.Equal("Stadtwerke Musterstadt", document.Sender);
        Assert.True(document.ActionRequired);
        Assert.StartsWith("/store/archived/", document.OriginalPath);
    }

    [Fact]
    public async Task ProcessAsync_AnalyzerThrows_StillMarksDone()
    {
        var document = new Document("/inbox/scan.pdf", "hash-1");
        var repository = new FakeRepository(document);
        var processor = CreateProcessor(repository, new FakeOcrEngine(), new FakeAnalyzer(throws: true));

        await processor.ProcessAsync(document.Id);

        Assert.Equal(DocumentStatus.Done, document.Status);
        Assert.Null(document.Sender);
    }

    [Fact]
    public async Task ProcessAsync_AnalyzerTimesOut_StillMarksDone()
    {
        var document = new Document("/inbox/scan.pdf", "hash-1");
        var repository = new FakeRepository(document);
        var processor = CreateProcessor(repository, new FakeOcrEngine(), new TimeoutAnalyzer());

        await processor.ProcessAsync(document.Id);

        Assert.Equal(DocumentStatus.Done, document.Status);
    }

    [Theory]
    [InlineData(OcrError.Unavailable, "ocr_unavailable")]
    [InlineData(OcrError.Failed, "ocr_failed")]
    public async Task ProcessAsync_OcrFails_MarksFailedWithCode(OcrError error, string expectedCode)
    {
        var document = new Document("/inbox/scan.pdf", "hash-1");
        var repository = new FakeRepository(document);
        var processor = CreateProcessor(repository, new FakeOcrEngine(throws: error), new FakeAnalyzer());

        await processor.ProcessAsync(document.Id);

        Assert.Equal(DocumentStatus.Failed, document.Status);
        Assert.Equal(expectedCode, document.ErrorCode);
        Assert.Equal("/inbox/scan.pdf", document.OriginalPath);
    }

    [Fact]
    public async Task ProcessAsync_PassesKnownSendersToAnalyzer()
    {
        var document = new Document("/inbox/scan.pdf", "hash-1");
        var repository = new FakeRepository(document);
        repository.Senders.Add("Stadtwerke Musterstadt");
        var analyzer = new FakeAnalyzer();
        var processor = CreateProcessor(repository, new FakeOcrEngine(), analyzer);

        await processor.ProcessAsync(document.Id);

        Assert.Equal(new[] { "Stadtwerke Musterstadt" }, analyzer.ReceivedSenders);
    }

    [Fact]
    public async Task ProcessAsync_AlreadyDone_IsSkipped()
    {
        var document = new Document("/store/2026/Amt/file.pdf", "hash-1");
        document.MarkDone();
        var repository = new FakeRepository(document);
        var ocr = new FakeOcrEngine();
        var processor = CreateProcessor(repository, ocr, new FakeAnalyzer());

        await processor.ProcessAsync(document.Id);

        Assert.Equal(0, ocr.ReadCount);
    }

    private static DocumentProcessor CreateProcessor(FakeRepository repository, IOcrEngine ocr, IDocumentAnalyzer analyzer)
        => new(repository,
            new DocumentPipeline(repository, ocr, new FieldExtractor(), analyzer, new FakeArchive(), NullLogger<DocumentPipeline>.Instance),
            NullLogger<DocumentProcessor>.Instance);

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

    private sealed class FakeArchive : IDocumentArchive
    {
        public Task<string> FileAsync(Document document, CancellationToken cancellationToken = default)
            => Task.FromResult($"/store/archived/{document.Id}{Path.GetExtension(document.OriginalPath)}");

        public Task UpdateSidecarAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<Document>> ReadSidecarsAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Document>>(Array.Empty<Document>());
    }

    private sealed class FakeOcrEngine : IOcrEngine
    {
        private readonly string _text;
        private readonly OcrError? _throws;

        public FakeOcrEngine(string text = "hello world", OcrError? throws = null)
        {
            _text = text;
            _throws = throws;
        }

        public int ReadCount { get; private set; }

        public Task<OcrResult> ReadAsync(string filePath, CancellationToken cancellationToken = default)
        {
            ReadCount++;
            if (_throws is not null)
                throw new OcrException(_throws.Value, "tesseract problem");
            return Task.FromResult(new OcrResult(_text, 95f));
        }
    }

    private sealed class FakeAnalyzer : IDocumentAnalyzer
    {
        private readonly DocumentAnalysis? _analysis;
        private readonly bool _throws;

        public FakeAnalyzer(DocumentAnalysis? analysis = null, bool throws = false)
        {
            _analysis = analysis;
            _throws = throws;
        }

        public IReadOnlyList<string>? ReceivedSenders { get; private set; }

        public Task<DocumentAnalysis?> AnalyzeAsync(string ocrText, IReadOnlyList<string> knownSenders, CancellationToken cancellationToken = default)
        {
            ReceivedSenders = knownSenders;
            if (_throws)
                throw new InvalidOperationException("model down");
            return Task.FromResult(_analysis);
        }
    }

    private sealed class TimeoutAnalyzer : IDocumentAnalyzer
    {
        public Task<DocumentAnalysis?> AnalyzeAsync(string ocrText, IReadOnlyList<string> knownSenders, CancellationToken cancellationToken = default)
            => throw new TaskCanceledException("timeout");
    }
}
