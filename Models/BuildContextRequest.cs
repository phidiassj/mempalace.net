namespace Mempalace.Net.Models;

public sealed class BuildContextRequest
{
    public string UserId { get; set; } = string.Empty;

    public string CurrentQuery { get; set; } = string.Empty;

    public string? ConversationId { get; set; }

    public string? MemoryKind { get; set; }

    public string? Wing { get; set; }

    public string? Hall { get; set; }

    public string? Room { get; set; }

    public DateTimeOffset? CreatedAfter { get; set; }

    public DateTimeOffset? CreatedBefore { get; set; }

    public int? MaxCharacters { get; set; }

    public int? CandidateCount { get; set; }

    public double? MinScore { get; set; }
}
