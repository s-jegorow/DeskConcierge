using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using DeskConcierge.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace DeskConcierge.Infrastructure.Ocr;

public sealed class TesseractOcrEngine : IOcrEngine
{
    private readonly string _languages;
    private readonly int _pdfDpi;
    private readonly ILogger<TesseractOcrEngine> _logger;

    public TesseractOcrEngine(OcrOptions options, ILogger<TesseractOcrEngine> logger)
    {
        _languages = options.Languages;
        _pdfDpi = options.PdfDpi;
        _logger = logger;
    }

    public async Task<OcrResult> ReadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        _logger.LogDebug("ocr start: {FilePath}", filePath);
        var result = Path.GetExtension(filePath).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
            ? await ReadPdfAsync(filePath, cancellationToken)
            : await ReadImageAsync(filePath, cancellationToken);
        _logger.LogDebug("ocr done: {FilePath}, {Words} words, confidence {Confidence:F1}%",
            filePath, CountWords(result.Text), result.MeanConfidence);
        return result;
    }

    private async Task<OcrResult> ReadImageAsync(string filePath, CancellationToken cancellationToken)
    {
        var (tsv, exitCode, error) = await RunAsync("tesseract",
            new[] { filePath, "stdout", "-l", _languages, "tsv" }, cancellationToken);

        if (exitCode != 0)
            throw new OcrException(OcrError.Failed, $"tesseract failed (exit {exitCode}): {error}");

        return ParseTsv(tsv);
    }

    // tesseract can't read pdfs, so rasterize the pages with pdftoppm (poppler) and ocr each one
    private async Task<OcrResult> ReadPdfAsync(string filePath, CancellationToken cancellationToken)
    {
        var workDir = Path.Combine(Path.GetTempPath(), "deskconcierge-pdf", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        try
        {
            var prefix = Path.Combine(workDir, "page");
            var (_, exitCode, error) = await RunAsync("pdftoppm",
                new[] { "-png", "-r", _pdfDpi.ToString(CultureInfo.InvariantCulture), filePath, prefix }, cancellationToken);

            if (exitCode != 0)
                throw new OcrException(OcrError.Failed, $"pdftoppm failed (exit {exitCode}): {error}");

            var pages = Directory.GetFiles(workDir, "page*.png").OrderBy(p => p, StringComparer.Ordinal).ToList();

            var texts = new List<string>();
            var weightedConfidence = 0f;
            var totalWords = 0;
            foreach (var page in pages)
            {
                var result = await ReadImageAsync(page, cancellationToken);
                if (result.Text.Length == 0)
                    continue;
                texts.Add(result.Text);
                // weight each page's mean by its word count so a sparse page doesn't skew the whole
                var wordCount = CountWords(result.Text);
                weightedConfidence += result.MeanConfidence * wordCount;
                totalWords += wordCount;
            }

            var meanConfidence = totalWords > 0 ? weightedConfidence / totalWords : 0f;
            return new OcrResult(string.Join("\n\n", texts), meanConfidence);
        }
        finally
        {
            try { Directory.Delete(workDir, recursive: true); } catch { /* temp cleanup, best effort */ }
        }
    }

    private static async Task<(string StdOut, int ExitCode, string StdErr)> RunAsync(string fileName, string[] arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        Process? started;
        try
        {
            started = Process.Start(startInfo);
        }
        catch (Win32Exception ex)
        {
            throw new OcrException(OcrError.Unavailable, $"{fileName} is not installed or not on the PATH", ex);
        }

        using var process = started
            ?? throw new OcrException(OcrError.Unavailable, $"Could not start the {fileName} process.");

        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            throw;
        }

        return (await stdoutTask, process.ExitCode, await stderrTask);
    }

    private static OcrResult ParseTsv(string tsv)
    {
        var lines = new List<string>();
        var currentLine = new List<string>();
        var currentLineKey = "";
        var confidences = new List<float>();

        // tesseract tsv: tab-separated, header row first, word rows carry the text in the last column
        foreach (var line in tsv.Split('\n').Skip(1))
        {
            var columns = line.Split('\t');
            if (columns.Length < 12)
                continue;

            var text = columns[11].Trim();
            if (text.Length == 0)
                continue;

            var lineKey = $"{columns[2]}-{columns[3]}-{columns[4]}";
            if (lineKey != currentLineKey && currentLine.Count > 0)
            {
                lines.Add(string.Join(' ', currentLine));
                currentLine.Clear();
            }
            currentLineKey = lineKey;
            currentLine.Add(text);

            if (float.TryParse(columns[10], NumberStyles.Float, CultureInfo.InvariantCulture, out var confidence) && confidence >= 0)
                confidences.Add(confidence);
        }

        if (currentLine.Count > 0)
            lines.Add(string.Join(' ', currentLine));

        var meanConfidence = confidences.Count > 0 ? confidences.Average() : 0f;
        return new OcrResult(string.Join('\n', lines), meanConfidence);
    }

    private static int CountWords(string text)
        => text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
}
