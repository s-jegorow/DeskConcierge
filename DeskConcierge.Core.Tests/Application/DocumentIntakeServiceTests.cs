using System.Text;
using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Application;
using DeskConcierge.Core.Domain;
using DeskConcierge.Core.Pipeline;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DeskConcierge.Core.Tests.Application;

public class DocumentIntakeServiceTests
{
    private const string AbcHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    [Fact]
    public async Task IngestAsync_NewContent_StoresPersistsAndAppliesOcr()
    {
        var repository = new FakeRepository();
        var storage = new FakeStorage();
        var ocr = new FakeOcrEngine();
        var service = new DocumentIntakeService(repository, storage,
            new DocumentPipeline(repository, ocr, new FieldExtractor(), new FakeDocumentAnalyzer(), new FakeArchive(), NullLogger<DocumentPipeline>.Instance),
            NullLogger<DocumentIntakeService>.Instance);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        var result = await service.IngestAsync(content, "scan.pdf");

        Assert.Equal(IngestOutcome.Created, result.Outcome);
        Assert.Equal(AbcHash, result.Document.ContentHash);
        Assert.Single(repository.Saved);
        Assert.Equal(1, storage.SaveCount);
        Assert.Equal(1, ocr.ReadCount);
        Assert.Equal("hello world", result.Document.OcrText);
        Assert.Equal(95f, result.Document.OcrConfidence);
        Assert.StartsWith("/store/archived/", result.Document.OriginalPath);
    }

    [Fact]
    public async Task IngestAsync_DuplicateContent_SkipsStorageOcrAndReturnsExisting()
    {
        var existing = new Document("/inbox/old.pdf", AbcHash);
        var repository = new FakeRepository(existing);
        var storage = new FakeStorage();
        var ocr = new FakeOcrEngine();
        var service = new DocumentIntakeService(repository, storage,
            new DocumentPipeline(repository, ocr, new FieldExtractor(), new FakeDocumentAnalyzer(), new FakeArchive(), NullLogger<DocumentPipeline>.Instance),
            NullLogger<DocumentIntakeService>.Instance);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        var result = await service.IngestAsync(content, "scan.pdf");

        Assert.Equal(IngestOutcome.Duplicate, result.Outcome);
        Assert.Same(existing, result.Document);
        Assert.Empty(repository.Saved);
        Assert.Equal(0, storage.SaveCount);
        Assert.Equal(0, ocr.ReadCount);
    }

    [Fact]
    public async Task IngestAsync_RunsFieldExtractionOnOcrText()
    {
        var repository = new FakeRepository();
        var storage = new FakeStorage();
        var ocr = new FakeOcrEngine("Bitte zahlen auf DE89 3704 0044 0532 0130 00");
        var service = new DocumentIntakeService(repository, storage,
            new DocumentPipeline(repository, ocr, new FieldExtractor(), new FakeDocumentAnalyzer(), new FakeArchive(), NullLogger<DocumentPipeline>.Instance),
            NullLogger<DocumentIntakeService>.Instance);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        var result = await service.IngestAsync(content, "scan.pdf");

        Assert.Equal("DE89370400440532013000", result.Document.Iban);
    }

    [Fact]
    public async Task IngestAsync_AppliesAnalysisToDocument()
    {
        var repository = new FakeRepository();
        var analysis = new DocumentAnalysis("Stadtwerke Musterstadt", "Rechnung", "Stromabrechnung.",
            new[] { new Appointment("30.06.2026", "Zahlungsziel") }, true);
        var service = new DocumentIntakeService(repository, new FakeStorage(),
            new DocumentPipeline(repository, new FakeOcrEngine(), new FieldExtractor(), new FakeDocumentAnalyzer(analysis), new FakeArchive(), NullLogger<DocumentPipeline>.Instance),
            NullLogger<DocumentIntakeService>.Instance);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        var result = await service.IngestAsync(content, "scan.pdf");

        Assert.Equal("Stadtwerke Musterstadt", result.Document.Sender);
        Assert.Equal("Rechnung", result.Document.DocumentType);
        Assert.True(result.Document.ActionRequired);
    }

    [Fact]
    public async Task IngestAsync_AnalyzerThrows_StillCreatesDocument()
    {
        var repository = new FakeRepository();
        var service = new DocumentIntakeService(repository, new FakeStorage(),
            new DocumentPipeline(repository, new FakeOcrEngine(), new FieldExtractor(), new FakeDocumentAnalyzer(throws: true), new FakeArchive(), NullLogger<DocumentPipeline>.Instance),
            NullLogger<DocumentIntakeService>.Instance);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        var result = await service.IngestAsync(content, "scan.pdf");

        Assert.Equal(IngestOutcome.Created, result.Outcome);
        Assert.Single(repository.Saved);
        Assert.Null(result.Document.Sender);
    }

    [Fact]
    public async Task IngestAsync_OcrFails_RemovesInboxFile()
    {
        var repository = new FakeRepository();
        var storage = new FakeStorage();
        var service = new DocumentIntakeService(repository, storage,
            new DocumentPipeline(repository, new FakeOcrEngine(throws: true), new FieldExtractor(), new FakeDocumentAnalyzer(), new FakeArchive(), NullLogger<DocumentPipeline>.Instance),
            NullLogger<DocumentIntakeService>.Instance);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.IngestAsync(content, "scan.pdf"));

        Assert.Equal(new[] { "/inbox/scan.pdf" }, storage.Deleted);
        Assert.Empty(repository.Saved);
    }

    [Fact]
    public async Task IngestAsync_PassesKnownSendersToAnalyzer()
    {
        var repository = new FakeRepository();
        repository.Senders.Add("Stadtwerke Musterstadt");
        var analyzer = new FakeDocumentAnalyzer();
        var service = new DocumentIntakeService(repository, new FakeStorage(),
            new DocumentPipeline(repository, new FakeOcrEngine(), new FieldExtractor(), analyzer, new FakeArchive(), NullLogger<DocumentPipeline>.Instance),
            NullLogger<DocumentIntakeService>.Instance);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        await service.IngestAsync(content, "scan.pdf");

        Assert.Equal(new[] { "Stadtwerke Musterstadt" }, analyzer.ReceivedSenders);
    }

    private sealed class FakeDocumentAnalyzer : IDocumentAnalyzer
    {
        private readonly DocumentAnalysis? _analysis;
        private readonly bool _throws;

        public FakeDocumentAnalyzer(DocumentAnalysis? analysis = null, bool throws = false)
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

    private sealed class FakeArchive : IDocumentArchive
    {
        public Task UpdateSidecarAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<string> FileAsync(Document document, CancellationToken cancellationToken = default)
            => Task.FromResult($"/store/archived/{document.Id}{Path.GetExtension(document.OriginalPath)}");

        public Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class FakeRepository : IDocumentRepository
    {
        private readonly Document? _existing;

        public FakeRepository(Document? existing = null) => _existing = existing;

        public List<Document> Saved { get; } = new();
        public List<string> Senders { get; } = new();

        public Task AddAsync(Document document, CancellationToken cancellationToken = default)
        {
            Saved.Add(document);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<Document?> FindByHashAsync(string contentHash, CancellationToken cancellationToken = default)
            => Task.FromResult(_existing is not null && _existing.ContentHash == contentHash ? _existing : null);

        public Task<IReadOnlyList<Document>> GetAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Document>>(Saved);

        public Task<Document?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Saved.FirstOrDefault(d => d.Id == id));

        public Task<IReadOnlyList<string>> GetSendersAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(Senders);
    }

    private sealed class FakeStorage : IDocumentStorage
    {
        public int SaveCount { get; private set; }
        public List<string> Deleted { get; } = new();

        public Task<string> SaveAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.FromResult($"/inbox/{fileName}");
        }

        public void Delete(string path) => Deleted.Add(path);
    }

    private sealed class FakeOcrEngine : IOcrEngine
    {
        private readonly string _text;
        private readonly bool _throws;

        public FakeOcrEngine(string text = "hello world", bool throws = false)
        {
            _text = text;
            _throws = throws;
        }

        public int ReadCount { get; private set; }

        public Task<OcrResult> ReadAsync(string filePath, CancellationToken cancellationToken = default)
        {
            ReadCount++;
            if (_throws)
                throw new InvalidOperationException("tesseract missing");
            return Task.FromResult(new OcrResult(_text, 95f));
        }
    }
}
