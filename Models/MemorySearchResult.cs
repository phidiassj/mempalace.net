namespace Mempalace.Net.Models;

public sealed class MemorySearchResult
{
    public string Id { get; set; } = string.Empty;

    public string UserId { get; set; } = string.Empty;

    public string? ConversationId { get; set; }

    public string MemoryKind { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public string? Wing { get; set; }

    public string? Hall { get; set; }

    public string? Room { get; set; }

    public IReadOnlyList<string> Tags { get; set; } = Array.Empty<string>();

    public DateTimeOffset CreatedAt { get; set; }

    public double? Score { get; set; }
}
