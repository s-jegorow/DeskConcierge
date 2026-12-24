using System.Text.Json;

namespace DeskConcierge.Core.Domain;

public sealed class Document
{
    public Guid Id { get; }
    public string OriginalPath { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public string ContentHash { get; }
    public DocumentStatus Status { get; private set; }
    public string? ErrorCode { get; private set; }
    public DateTimeOffset? ProcessingStartedAt { get; private set; }
    public string? OcrText { get; private set; }
    public float? OcrConfidence { get; private set; }

    public string? Iban { get; private set; }
    public float? IbanConfidence { get; private set; }
    public string? Date { get; private set; }
    public float? DateConfidence { get; private set; }
    public string? Amount { get; private set; }
    public float? AmountConfidence { get; private set; }
    public string? InvoiceNumber { get; private set; }
    public float? InvoiceNumberConfidence { get; private set; }

    // llm fields, appointments stored as json
    public string? Sender { get; private set; }
    public string? DocumentType { get; private set; }
    public string? Summary { get; private set; }
    public bool? ActionRequired { get; private set; }
    public bool ActionRequiredManual { get; private set; }
    public string? AppointmentsJson { get; private set; }

    public Document(string originalPath, string contentHash)
        : this(Guid.NewGuid(), originalPath, contentHash, DateTimeOffset.UtcNow)
    {
    }

    private Document(Guid id, string originalPath, string contentHash, DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(originalPath))
            throw new ArgumentException("Original path must not be empty.", nameof(originalPath));
        if (string.IsNullOrWhiteSpace(contentHash))
            throw new ArgumentException("Content hash must not be empty.", nameof(contentHash));

        Id = id;
        OriginalPath = originalPath;
        ContentHash = contentHash;
        CreatedAt = createdAt;
        Status = DocumentStatus.Pending;
    }

    public static Document Restore(Guid id, string originalPath, string contentHash, DateTimeOffset createdAt)
        => new(id, originalPath, contentHash, createdAt);

    public void MarkPending()
    {
        Status = DocumentStatus.Pending;
        ErrorCode = null;
    }

    public void MarkProcessing()
    {
        Status = DocumentStatus.Processing;
        ErrorCode = null;
        ProcessingStartedAt = DateTimeOffset.UtcNow;
    }

    public void MarkDone()
    {
        Status = DocumentStatus.Done;
        ErrorCode = null;
    }

    public void MarkFailed(string errorCode)
    {
        Status = DocumentStatus.Failed;
        ErrorCode = errorCode;
    }

    public void ApplyOcr(string text, float confidence)
    {
        OcrText = text;
        OcrConfidence = confidence;
    }

    public void ApplyExtraction(ExtractedFields fields)
    {
        Iban = fields.Iban?.Value;
        IbanConfidence = fields.Iban?.Confidence;
        Date = fields.Date?.Value;
        DateConfidence = fields.Date?.Confidence;
        Amount = fields.Amount?.Value;
        AmountConfidence = fields.Amount?.Confidence;
        InvoiceNumber = fields.InvoiceNumber?.Value;
        InvoiceNumberConfidence = fields.InvoiceNumber?.Confidence;
    }

    // file moved from the inbox into the archive
    public void Relocate(string newPath)
    {
        if (string.IsNullOrWhiteSpace(newPath))
            throw new ArgumentException("New path must not be empty.", nameof(newPath));
        OriginalPath = newPath;
    }

    public void SetActionRequired(bool actionRequired)
    {
        ActionRequired = actionRequired;
        ActionRequiredManual = true;
    }

    public void ApplyAnalysis(DocumentAnalysis analysis)
    {
        Sender = analysis.Sender;
        DocumentType = analysis.DocumentType;
        Summary = analysis.Summary;
        if (!ActionRequiredManual)
            ActionRequired = analysis.ActionRequired;
        AppointmentsJson = analysis.Appointments.Count > 0
            ? JsonSerializer.Serialize(analysis.Appointments)
            : null;
    }

    public Appointment[] GetAppointments()
        => string.IsNullOrEmpty(AppointmentsJson)
            ? []
            : JsonSerializer.Deserialize<Appointment[]>(AppointmentsJson) ?? [];
}
