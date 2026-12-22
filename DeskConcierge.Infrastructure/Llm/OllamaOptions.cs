namespace DeskConcierge.Infrastructure.Llm;

public sealed class OllamaOptions
{
    public string Endpoint { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "gemma4:12b";
    public bool Think { get; set; } = false;
    public int TimeoutMinutes { get; set; } = 5;
    public string Language { get; set; } = "de";
}
