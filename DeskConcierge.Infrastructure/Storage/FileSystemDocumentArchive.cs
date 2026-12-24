using System.Text.Encodings.Web;
using System.Text.Json;
using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Domain;
using DeskConcierge.Core.Pipeline;
using Microsoft.Extensions.Logging;

namespace DeskConcierge.Infrastructure.Storage;

public sealed class FileSystemDocumentArchive : IDocumentArchive
{
    private readonly string _storePath;
    private readonly ILogger<FileSystemDocumentArchive> _logger;

    // relaxed encoder so umlauts stay readable in the sidecar instead of \u00fc escapes
    private static readonly JsonSerializerOptions SidecarJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public FileSystemDocumentArchive(StorageOptions options, ILogger<FileSystemDocumentArchive> logger)
    {
        _storePath = options.StorePath;
        _logger = logger;
    }

    public async Task<string> FileAsync(Document document, CancellationToken cancellationToken = default)
    {
        var source = Path.GetFullPath(document.OriginalPath);
        var relative = ArchivePathBuilder.BuildRelativePath(
            document.CreatedAt, document.Sender, document.InvoiceNumber, document.ContentHash, Path.GetExtension(source));

        var target = Path.GetFullPath(Path.Combine(_storePath, relative));
        if (target != source)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            // content hash already dedups identical uploads; guard anyway against a name clash
            if (File.Exists(target))
                target = MakeUnique(target, document.ContentHash);

            File.Move(source, target);
            DeleteIfExists(source + ".json");
        }

        await WriteSidecarAsync(document, target, cancellationToken);
        return target;
    }

    public Task UpdateSidecarAsync(Document document, CancellationToken cancellationToken = default)
        => WriteSidecarAsync(document, document.OriginalPath, cancellationToken);

    public Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
    {
        DeleteIfExists(document.OriginalPath);
        DeleteIfExists(document.OriginalPath + ".json");
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<Document>> ReadSidecarsAsync(CancellationToken cancellationToken = default)
    {
        var documents = new List<Document>();
        if (!Directory.Exists(_storePath))
            return documents;

        foreach (var sidecarPath in Directory.EnumerateFiles(_storePath, "*.json", SearchOption.AllDirectories))
        {
            var originalPath = sidecarPath[..^".json".Length];
            if (!File.Exists(originalPath))
                continue;

            try
            {
                await using var stream = File.OpenRead(sidecarPath);
                var sidecar = await JsonSerializer.DeserializeAsync<Sidecar>(stream, SidecarJson, cancellationToken);
                if (sidecar is null || string.IsNullOrWhiteSpace(sidecar.ContentHash))
                    continue;

                documents.Add(ToDocument(sidecar, originalPath));
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "skipping unreadable sidecar {Path}", sidecarPath);
            }
        }

        return documents;
    }

    private static Document ToDocument(Sidecar sidecar, string originalPath)
    {
        var document = Document.Restore(sidecar.Id, originalPath, sidecar.ContentHash, sidecar.UploadedAt);

        if (sidecar.Ocr.Text is not null)
            document.ApplyOcr(sidecar.Ocr.Text, sidecar.Ocr.Confidence ?? 0f);

        var fields = sidecar.Fields;
        document.ApplyExtraction(new ExtractedFields
        {
            Iban = ToField(fields.Iban, fields.IbanConfidence),
            Date = ToField(fields.Date, fields.DateConfidence),
            Amount = ToField(fields.Amount, fields.AmountConfidence),
            InvoiceNumber = ToField(fields.InvoiceNumber, fields.InvoiceNumberConfidence)
        });

        var analysis = sidecar.Analysis;
        if (analysis.Type is not null)
        {
            document.ApplyAnalysis(new DocumentAnalysis(analysis.Sender, analysis.Type, analysis.Summary ?? string.Empty,
                analysis.Appointments, analysis.ActionRequired ?? false));
        }
        if (analysis.ActionRequiredManual)
            document.SetActionRequired(analysis.ActionRequired ?? false);

        document.MarkDone();
        return document;
    }

    private static ExtractedField? ToField(string? value, float? confidence)
        => value is null ? null : new ExtractedField(value, confidence ?? 0f);

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }

    private static string MakeUnique(string target, string contentHash)
    {
        var dir = Path.GetDirectoryName(target)!;
        var name = Path.GetFileNameWithoutExtension(target);
        var ext = Path.GetExtension(target);
        var suffix = contentHash.Length >= 8 ? contentHash[..8] : contentHash;
        return Path.Combine(dir, $"{name}_{suffix}{ext}");
    }

    // sidecar next to the original, so the db can be rebuilt from it
    private static async Task WriteSidecarAsync(Document document, string target, CancellationToken cancellationToken)
    {
        var sidecar = new Sidecar
        {
            Id = document.Id,
            ContentHash = document.ContentHash,
            UploadedAt = document.CreatedAt,
            Ocr = new SidecarOcr { Confidence = document.OcrConfidence, Text = document.OcrText },
            Fields = new SidecarFields
            {
                Iban = document.Iban,
                IbanConfidence = document.IbanConfidence,
                Date = document.Date,
                DateConfidence = document.DateConfidence,
                Amount = document.Amount,
                AmountConfidence = document.AmountConfidence,
                InvoiceNumber = document.InvoiceNumber,
                InvoiceNumberConfidence = document.InvoiceNumberConfidence
            },
            Analysis = new SidecarAnalysis
            {
                Sender = document.Sender,
                Type = document.DocumentType,
                Summary = document.Summary,
                ActionRequired = document.ActionRequired,
                ActionRequiredManual = document.ActionRequiredManual,
                Appointments = document.GetAppointments().ToList()
            }
        };

        var json = JsonSerializer.Serialize(sidecar, SidecarJson);
        await File.WriteAllTextAsync(target + ".json", json, cancellationToken);
    }

    private sealed class Sidecar
    {
        public Guid Id { get; set; }
        public string ContentHash { get; set; } = string.Empty;
        public DateTimeOffset UploadedAt { get; set; }
        public SidecarOcr Ocr { get; set; } = new();
        public SidecarFields Fields { get; set; } = new();
        public SidecarAnalysis Analysis { get; set; } = new();
    }

    private sealed class SidecarOcr
    {
        public float? Confidence { get; set; }
        public string? Text { get; set; }
    }

    private sealed class SidecarFields
    {
        public string? Iban { get; set; }
        public float? IbanConfidence { get; set; }
        public string? Date { get; set; }
        public float? DateConfidence { get; set; }
        public string? Amount { get; set; }
        public float? AmountConfidence { get; set; }
        public string? InvoiceNumber { get; set; }
        public float? InvoiceNumberConfidence { get; set; }
    }

    private sealed class SidecarAnalysis
    {
        public string? Sender { get; set; }
        public string? Type { get; set; }
        public string? Summary { get; set; }
        public bool? ActionRequired { get; set; }
        public bool ActionRequiredManual { get; set; }
        public List<Appointment> Appointments { get; set; } = new();
    }
}
