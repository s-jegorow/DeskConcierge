using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Domain;
using DeskConcierge.Core.Pipeline;
using Microsoft.Extensions.Logging;

namespace DeskConcierge.Core.Application;

public sealed class DocumentPipeline
{
    private readonly IDocumentRepository _repository;
    private readonly IOcrEngine _ocr;
    private readonly FieldExtractor _extractor;
    private readonly IDocumentAnalyzer _analyzer;
    private readonly IDocumentArchive _archive;
    private readonly ILogger<DocumentPipeline> _logger;

    public DocumentPipeline(IDocumentRepository repository, IOcrEngine ocr, FieldExtractor extractor, IDocumentAnalyzer analyzer, IDocumentArchive archive, ILogger<DocumentPipeline> logger)
    {
        _repository = repository;
        _ocr = ocr;
        _extractor = extractor;
        _analyzer = analyzer;
        _archive = archive;
        _logger = logger;
    }

    public async Task ProcessAsync(Document document, CancellationToken cancellationToken = default)
    {
        var ocr = await _ocr.ReadAsync(document.OriginalPath, cancellationToken);
        document.ApplyOcr(ocr.Text, ocr.MeanConfidence);
        document.ApplyExtraction(_extractor.Extract(ocr.Text));

        // llm understanding is a fallback, so a model that's down must not sink the upload
        try
        {
            var knownSenders = await _repository.GetSendersAsync(cancellationToken);
            var analysis = await _analyzer.AnalyzeAsync(ocr.Text, knownSenders, cancellationToken);
            if (analysis is not null)
                document.ApplyAnalysis(analysis);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "llm analysis failed for {Path}, continuing without analysis", document.OriginalPath);
        }

        // move the original out of the inbox into the readable archive + drop a sidecar
        var archivedPath = await _archive.FileAsync(document, cancellationToken);
        document.Relocate(archivedPath);
    }
}
