namespace Mempalace.Net.Models;

public sealed class SearchMemoriesRequest
{
    public string UserId { get; set; } = string.Empty;

    public string Query { get; set; } = string.Empty;

    public string? ConversationId { get; set; }

    public string? MemoryKind { get; set; }

    public string? Wing { get; set; }

    public string? Hall { get; set; }

    public string? Room { get; set; }

    public int? TopK { get; set; }

    public double? MinScore { get; set; }
}
