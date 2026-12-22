using DeskConcierge.Core.Domain;
using DeskConcierge.Infrastructure.Storage;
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
        var archive = new FileSystemDocumentArchive(new StorageOptions { StorePath = store.FullName });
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
        var archive = new FileSystemDocumentArchive(new StorageOptions { StorePath = store.FullName });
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
        var archive = new FileSystemDocumentArchive(new StorageOptions { StorePath = store.FullName });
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
}
