namespace DeskConcierge.Infrastructure.Storage;

public sealed class StorageOptions
{
    public string InboxPath { get; set; } = "data/inbox";
    public string StorePath { get; set; } = "data/store";
}
