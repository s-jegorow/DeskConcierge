using DeskConcierge.Api.Workers;
using DeskConcierge.Core.Abstractions;
using DeskConcierge.Core.Application;
using DeskConcierge.Core.Pipeline;
using DeskConcierge.Infrastructure.Llm;
using DeskConcierge.Infrastructure.Ocr;
using DeskConcierge.Infrastructure.Persistence;
using DeskConcierge.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

var contentRoot = builder.Environment.ContentRootPath;

var dbConnection = new SqliteConnectionStringBuilder(
    builder.Configuration.GetConnectionString("DeskConcierge") ?? "Data Source=data/deskconcierge.db");
dbConnection.DataSource = Path.Combine(contentRoot, dbConnection.DataSource);
Directory.CreateDirectory(Path.GetDirectoryName(dbConnection.DataSource)!);

builder.Services.AddDbContext<DeskConciergeDbContext>(options =>
    options.UseSqlite(dbConnection.ConnectionString));

var storageOptions = builder.Configuration.GetSection("Storage").Get<StorageOptions>() ?? new StorageOptions();
storageOptions.InboxPath = Path.Combine(contentRoot, storageOptions.InboxPath);
storageOptions.StorePath = Path.Combine(contentRoot, storageOptions.StorePath);
builder.Services.AddSingleton(storageOptions);

builder.Services.AddScoped<IDocumentRepository, DocumentRepository>();
builder.Services.AddScoped<IDocumentStorage, InboxDocumentStorage>();
builder.Services.AddScoped<IDocumentArchive, FileSystemDocumentArchive>();
builder.Services.AddScoped<IOcrEngine, TesseractOcrEngine>();
builder.Services.AddScoped<FieldExtractor>();
builder.Services.AddScoped<DocumentPipeline>();
builder.Services.AddScoped<DocumentIntakeService>();
builder.Services.AddScoped<DocumentProcessor>();
builder.Services.AddSingleton<DocumentQueue>();
builder.Services.AddHostedService<DocumentProcessingWorker>();
builder.Services.AddScoped<DocumentReprocessor>();
builder.Services.AddScoped<DatabaseRebuilder>();

var language = builder.Configuration["Language"]?.ToLowerInvariant() == "en" ? "en" : "de";

var ocrOptions = builder.Configuration.GetSection("Ocr").Get<OcrOptions>() ?? new OcrOptions();
builder.Services.AddSingleton(ocrOptions);

var ollamaOptions = builder.Configuration.GetSection("Llm").Get<OllamaOptions>() ?? new OllamaOptions();
ollamaOptions.Language = language;
builder.Services.AddSingleton(ollamaOptions);
builder.Services.AddHttpClient<IDocumentAnalyzer, OllamaDocumentAnalyzer>(client => client.Timeout = TimeSpan.FromMinutes(ollamaOptions.TimeoutMinutes));

var app = builder.Build();

app.Logger.LogInformation("db: {Db}, inbox: {Inbox}, store: {Store}",
    dbConnection.DataSource, storageOptions.InboxPath, storageOptions.StorePath);

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DeskConciergeDbContext>();
    db.Database.Migrate();

    if (!db.Documents.Any())
    {
        var rebuilder = scope.ServiceProvider.GetRequiredService<DatabaseRebuilder>();
        await rebuilder.RebuildAsync();
    }
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", () => new { status = "ok" });

app.MapGet("/api/config", () => new { language });

app.MapPost("/api/documents", async (IFormFile file, DocumentIntakeService intake, CancellationToken ct) =>
{
    await using var stream = file.OpenReadStream();
    var result = await intake.IngestAsync(stream, file.FileName, ct);

    var dto = new
    {
        result.Document.Id,
        result.Document.OriginalPath,
        result.Document.CreatedAt,
        result.Document.ContentHash
    };

    // open question: 409 Conflict or 200 with the existing doc? going with 409 for now
    return result.Outcome == IngestOutcome.Created
        ? Results.Accepted($"/api/documents/{result.Document.Id}", dto)
        : Results.Conflict(dto);
}).DisableAntiforgery();

app.MapGet("/api/documents", async (IDocumentRepository repository, CancellationToken ct) =>
{
    var documents = await repository.GetAllAsync(ct);
    var summaries = documents.Select(d => new
    {
        d.Id,
        d.OriginalPath,
        d.CreatedAt,
        d.ContentHash,
        Status = d.Status.ToString().ToLowerInvariant(),
        d.ErrorCode,
        d.ProcessingStartedAt,
        d.OcrConfidence,
        d.Iban,
        d.Date,
        d.Amount,
        d.InvoiceNumber,
        d.Sender,
        d.DocumentType,
        d.Summary,
        d.ActionRequired,
        Appointments = d.GetAppointments(),
        // full text so the frontend can search across it; move to a server-side query/FTS once the archive grows
        d.OcrText
    });
    return Results.Ok(summaries);
});

// run everything through ocr + llm again, e.g. after switching the model
app.MapPost("/api/documents/reprocess", async (DocumentReprocessor reprocessor, CancellationToken ct) =>
{
    var count = await reprocessor.ReprocessAllAsync(ct);
    return Results.Ok(new { queued = count });
});

app.MapPost("/api/documents/{id:guid}/reprocess", async (Guid id, DocumentReprocessor reprocessor, CancellationToken ct) =>
{
    var queued = await reprocessor.ReprocessAsync(id, ct);
    return queued ? Results.Accepted() : Results.NotFound();
});

app.MapPost("/api/documents/rebuild", async (DatabaseRebuilder rebuilder, CancellationToken ct) =>
{
    var added = await rebuilder.RebuildAsync(ct);
    return Results.Ok(new { added });
});

app.MapGet("/api/documents/{id:guid}", async (Guid id, IDocumentRepository repository, CancellationToken ct) =>
{
    var document = await repository.GetByIdAsync(id, ct);
    return document is null
        ? Results.NotFound()
        : Results.Ok(new
        {
            document.Id,
            document.OriginalPath,
            document.CreatedAt,
            document.ContentHash,
            Status = document.Status.ToString().ToLowerInvariant(),
            document.ErrorCode,
            document.ProcessingStartedAt,
            document.OcrConfidence,
            document.OcrText,
            document.Iban,
            document.IbanConfidence,
            document.Date,
            document.DateConfidence,
            document.Amount,
            document.AmountConfidence,
            document.InvoiceNumber,
            document.InvoiceNumberConfidence,
            document.Sender,
            document.DocumentType,
            document.Summary,
            document.ActionRequired,
            Appointments = document.GetAppointments()
        });
});

// serve the stored original so the frontend can show it; path comes from the db, not the caller
app.MapGet("/api/documents/{id:guid}/original", async (Guid id, IDocumentRepository repository, CancellationToken ct) =>
{
    var document = await repository.GetByIdAsync(id, ct);
    if (document is null || !File.Exists(document.OriginalPath))
        return Results.NotFound();

    var stream = File.OpenRead(document.OriginalPath);
    return Results.File(stream, ContentTypeFor(document.OriginalPath), enableRangeProcessing: true);
});

app.MapPatch("/api/documents/{id:guid}", async (Guid id, UpdateDocumentRequest body, IDocumentRepository repository, IDocumentArchive archive, CancellationToken ct) =>
{
    var document = await repository.GetByIdAsync(id, ct);
    if (document is null)
        return Results.NotFound();

    document.SetActionRequired(body.ActionRequired);
    await repository.UpdateAsync(document, ct);
    await archive.UpdateSidecarAsync(document, ct);
    return Results.NoContent();
});

app.MapDelete("/api/documents/{id:guid}", async (Guid id, IDocumentRepository repository, IDocumentArchive archive, CancellationToken ct) =>
{
    var document = await repository.GetByIdAsync(id, ct);
    if (document is null)
        return Results.NotFound();

    await archive.DeleteAsync(document, ct);
    await repository.DeleteAsync(document, ct);
    return Results.NoContent();
});

// smoke test for the llm stage: paste ocr text, see what the model makes of it
app.MapPost("/api/analyze", async (AnalyzeRequest body, IDocumentAnalyzer analyzer, CancellationToken ct) =>
{
    var analysis = await analyzer.AnalyzeAsync(body.Text, [], ct);
    return analysis is null ? Results.NoContent() : Results.Ok(analysis);
});

app.Run();

static string ContentTypeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
{
    ".pdf" => "application/pdf",
    ".png" => "image/png",
    ".jpg" or ".jpeg" => "image/jpeg",
    ".tif" or ".tiff" => "image/tiff",
    ".webp" => "image/webp",
    _ => "application/octet-stream"
};

record AnalyzeRequest(string Text);
record UpdateDocumentRequest(bool ActionRequired);
