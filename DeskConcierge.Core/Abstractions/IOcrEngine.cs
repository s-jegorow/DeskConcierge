namespace DeskConcierge.Core.Abstractions;

public interface IOcrEngine
{
    Task<OcrResult> ReadAsync(string filePath, CancellationToken cancellationToken = default);
}

public sealed record OcrResult(string Text, float MeanConfidence);

public enum OcrError
{
    Unavailable,
    Failed
}

public sealed class OcrException : Exception
{
    public OcrError Error { get; }

    public OcrException(OcrError error, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
    }
}
