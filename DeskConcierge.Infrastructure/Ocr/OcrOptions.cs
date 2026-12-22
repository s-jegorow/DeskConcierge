namespace DeskConcierge.Infrastructure.Ocr;

public sealed class OcrOptions
{
    public string Languages { get; set; } = "deu+eng";
    public int PdfDpi { get; set; } = 300;
}
