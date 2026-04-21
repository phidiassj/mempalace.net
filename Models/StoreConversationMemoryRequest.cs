namespace Mempalace.Net.Models;

public sealed class StoreConversationMemoryRequest
{
    public string UserId { get; set; } = string.Empty;

    public string? ConversationId { get; set; }

    public string MemoryKind { get; set; } = Models.MemoryKind.Episodic;

    public string? Title { get; set; }

    public string? Summary { get; set; }

    public string? Wing { get; set; }

    public string? Hall { get; set; }

    public string? Room { get; set; }

    public IReadOnlyCollection<ConversationTurn> Turns { get; set; } = Array.Empty<ConversationTurn>();

    public IReadOnlyCollection<string> Tags { get; set; } = Array.Empty<string>();
}
