namespace Mempalace.Net.OpenAI.Models;

public sealed class MemoryAwareChatRequest
{
    public string UserId { get; set; } = string.Empty;

    public string CurrentQuery { get; set; } = string.Empty;

    public string? ConversationId { get; set; }

    public string? SystemPrompt { get; set; }

    public IReadOnlyList<OpenAIMessage> Messages { get; set; } = Array.Empty<OpenAIMessage>();

    public IReadOnlyList<OpenAIMessage> RecentMessages { get; set; } = Array.Empty<OpenAIMessage>();

    public IReadOnlyList<OpenAIToolDefinition> Tools { get; set; } = Array.Empty<OpenAIToolDefinition>();

    public string? Wing { get; set; }

    public string? Hall { get; set; }

    public string? Room { get; set; }

    public DateTimeOffset? CreatedAfter { get; set; }

    public DateTimeOffset? CreatedBefore { get; set; }

    public int? MaxContextCharacters { get; set; }

    public double? MinContextScore { get; set; }

    public bool PersistMemory { get; set; } = true;

    public string MemoryKind { get; set; } = global::Mempalace.Net.Models.MemoryKind.Episodic;
}
