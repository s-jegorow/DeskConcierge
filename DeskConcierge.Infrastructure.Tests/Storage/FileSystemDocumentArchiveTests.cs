using DeskConcierge.Core.Domain;
using DeskConcierge.Infrastructure.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DeskConcierge.Infrastructure.Tests.Storage;

public class FileSystemDocumentArchiveTests
{
    [Fact]
    public async Task FileAsync_MovesOriginalIntoArchiveAndWritesSidecar()
    {
        var inbox = Directory.CreateTempSubdirectory();
        var source = Path.Combine(inbox.FullName, "scan.png");
        await File.WriteAllTextAsync(source, "fake image bytes");

        var document = new Document(source, "a1b2c3d4e5f6aaaa0000000000000000000000000000000000000000000000aa");
        document.ApplyOcr("Bürgeramt Musterstadt Terminbestätigung", 95f);
        document.ApplyAnalysis(new DocumentAnalysis("Bürgeramt Musterstadt", "Behördenbrief", "Terminbestätigung Reisepass.",
            new[] { new Appointment("12.06.2026", "Termin") }, true));

        var store = Directory.CreateTempSubdirectory();
        var archive = new FileSystemDocumentArchive(new StorageOptions { StorePath = store.FullName }, NullLogger<FileSystemDocumentArchive>.Instance);
        var archivedPath = await archive.FileAsync(document);

        try
        {
            Assert.True(File.Exists(archivedPath));
            Assert.False(File.Exists(source));
            Assert.True(File.Exists(archivedPath + ".json"));
            Assert.Contains(Path.Combine(document.CreatedAt.Year.ToString(), "Bürgeramt Musterstadt"), archivedPath);

            var sidecar = await File.ReadAllTextAsync(archivedPath + ".json");
            Assert.Contains("Behördenbrief", sidecar);
            Assert.Contains("12.06.2026", sidecar);
        }
        finally
        {
            inbox.Delete(true);
            store.Delete(true);
        }
    }

    [Fact]
    public async Task DeleteAsync_RemovesOriginalAndSidecar()
    {
        var inbox = Directory.CreateTempSubdirectory();
        var store = Directory.CreateTempSubdirectory();
        var source = Path.Combine(inbox.FullName, "scan.png");
        await File.WriteAllTextAsync(source, "fake image bytes");

        var document = new Document(source, "b1b2c3d4e5f6aaaa0000000000000000000000000000000000000000000000bb");
        var archive = new FileSystemDocumentArchive(new StorageOptions { StorePath = store.FullName }, NullLogger<FileSystemDocumentArchive>.Instance);
        document.Relocate(await archive.FileAsync(document));

        try
        {
            await archive.DeleteAsync(document);

            Assert.False(File.Exists(document.OriginalPath));
            Assert.False(File.Exists(document.OriginalPath + ".json"));
        }
        finally
        {
            inbox.Delete(true);
            store.Delete(true);
        }
    }

    [Fact]
    public async Task UpdateSidecarAsync_WritesChangedValues()
    {
        var inbox = Directory.CreateTempSubdirectory();
        var store = Directory.CreateTempSubdirectory();
        var source = Path.Combine(inbox.FullName, "scan.png");
        await File.WriteAllTextAsync(source, "fake image bytes");

        var document = new Document(source, "c1b2c3d4e5f6aaaa0000000000000000000000000000000000000000000000cc");
        document.ApplyAnalysis(new DocumentAnalysis("Amt", "Bescheid", "Info.", new List<Appointment>(), true));
        var archive = new FileSystemDocumentArchive(new StorageOptions { StorePath = store.FullName }, NullLogger<FileSystemDocumentArchive>.Instance);
        document.Relocate(await archive.FileAsync(document));

        try
        {
            document.SetActionRequired(false);
            await archive.UpdateSidecarAsync(document);

            var sidecar = await File.ReadAllTextAsync(document.OriginalPath + ".json");
            Assert.Contains("\"actionRequired\": false", sidecar);
        }
        finally
        {
            inbox.Delete(true);
            store.Delete(true);
        }
    }

    [Fact]
    public async Task FileAsync_AlreadyArchived_KeepsFileAndMovesOnSenderChange()
    {
        var inbox = Directory.CreateTempSubdirectory();
        var store = Directory.CreateTempSubdirectory();
        var source = Path.Combine(inbox.FullName, "scan.png");
        await File.WriteAllTextAsync(source, "fake image bytes");

        var document = new Document(source, "d1b2c3d4e5f6aaaa0000000000000000000000000000000000000000000000dd");
        document.ApplyAnalysis(new DocumentAnalysis("Amt", "Bescheid", "", new List<Appointment>(), false));
        var archive = new FileSystemDocumentArchive(new StorageOptions { StorePath = store.FullName }, NullLogger<FileSystemDocumentArchive>.Instance);

        try
        {
            var firstPath = await archive.FileAsync(document);
            document.Relocate(firstPath);

            var samePath = await archive.FileAsync(document);
            Assert.Equal(firstPath, samePath);

            document.ApplyAnalysis(new DocumentAnalysis("Stadtwerke", "Rechnung", "", new List<Appointment>(), false));
            var movedPath = await archive.FileAsync(document);

            Assert.NotEqual(firstPath, movedPath);
            Assert.True(File.Exists(movedPath));
            Assert.True(File.Exists(movedPath + ".json"));
            Assert.False(File.Exists(firstPath));
            Assert.False(File.Exists(firstPath + ".json"));
        }
        finally
        {
            inbox.Delete(true);
            store.Delete(true);
        }
    }

    [Fact]
    public async Task ReadSidecarsAsync_RestoresArchivedDocument()
    {
        var inbox = Directory.CreateTempSubdirectory();
        var store = Directory.CreateTempSubdirectory();
        var source = Path.Combine(inbox.FullName, "scan.png");
        await File.WriteAllTextAsync(source, "fake image bytes");

        var document = new Document(source, "e1b2c3d4e5f6aaaa0000000000000000000000000000000000000000000000ee");
        document.ApplyOcr("Stadtwerke Musterstadt Rechnung", 91f);
        document.ApplyExtraction(new ExtractedFields { Iban = new ExtractedField("DE89370400440532013000", 0.95f) });
        document.ApplyAnalysis(new DocumentAnalysis("Stadtwerke Musterstadt", "Rechnung", "Strom.",
            new[] { new Appointment("30.06.2026", "Zahlungsziel") }, true));
        var archive = new FileSystemDocumentArchive(new StorageOptions { StorePath = store.FullName }, NullLogger<FileSystemDocumentArchive>.Instance);
        document.Relocate(await archive.FileAsync(document));

        try
        {
            var restored = Assert.Single(await archive.ReadSidecarsAsync());

            Assert.Equal(document.Id, restored.Id);
            Assert.Equal(document.ContentHash, restored.ContentHash);
            Assert.Equal(document.CreatedAt, restored.CreatedAt);
            Assert.Equal(document.OriginalPath, restored.OriginalPath);
            Assert.Equal(DocumentStatus.Done, restored.Status);
            Assert.Equal("DE89370400440532013000", restored.Iban);
            Assert.Equal(0.95f, restored.IbanConfidence);
            Assert.Equal("Stadtwerke Musterstadt", restored.Sender);
            Assert.True(restored.ActionRequired);
            Assert.Equal("30.06.2026", Assert.Single(restored.GetAppointments()).Date);
        }
        finally
        {
            inbox.Delete(true);
            store.Delete(true);
        }
    }

    [Fact]
    public async Task ReadSidecarsAsync_SkipsBrokenAndReadsOldFormat()
    {
        var store = Directory.CreateTempSubdirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(store.FullName, "broken.pdf"), "x");
            await File.WriteAllTextAsync(Path.Combine(store.FullName, "broken.pdf.json"), "{\"id\":\"ade8");
            await File.WriteAllTextAsync(Path.Combine(store.FullName, "old.pdf"), "x");
            await File.WriteAllTextAsync(Path.Combine(store.FullName, "old.pdf.json"), """
                { "id": "ade88267-ebde-4bd8-87cd-cfc26230550e", "contentHash": "hash-old", "uploadedAt": "2026-12-22T23:32:13+00:00",
                  "analysis": { "type": "Bescheid", "appointments": [{ "Date": "30.06.2026", "Subject": "Frist" }] } }
                """);
            var archive = new FileSystemDocumentArchive(new StorageOptions { StorePath = store.FullName }, NullLogger<FileSystemDocumentArchive>.Instance);

            var document = Assert.Single(await archive.ReadSidecarsAsync());

            Assert.Equal("30.06.2026", Assert.Single(document.GetAppointments()).Date);
        }
        finally
        {
            store.Delete(true);
        }
    }

    [Fact]
    public async Task ReadSidecarsAsync_KeepsManualActionRequired()
    {
        var inbox = Directory.CreateTempSubdirectory();
        var store = Directory.CreateTempSubdirectory();
        var source = Path.Combine(inbox.FullName, "scan.png");
        await File.WriteAllTextAsync(source, "fake image bytes");

        var document = new Document(source, "f1b2c3d4e5f6aaaa0000000000000000000000000000000000000000000000ff");
        document.ApplyAnalysis(new DocumentAnalysis("Amt", "Bescheid", "Info.", new List<Appointment>(), true));
        document.SetActionRequired(false);
        var archive = new FileSystemDocumentArchive(new StorageOptions { StorePath = store.FullName }, NullLogger<FileSystemDocumentArchive>.Instance);
        await archive.FileAsync(document);

        try
        {
            var restored = Assert.Single(await archive.ReadSidecarsAsync());

            Assert.False(restored.ActionRequired);
            Assert.True(restored.ActionRequiredManual);
        }
        finally
        {
            inbox.Delete(true);
            store.Delete(true);
        }
    }
}
