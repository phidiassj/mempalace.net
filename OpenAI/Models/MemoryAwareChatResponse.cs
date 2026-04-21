using Mempalace.Net.Models;

namespace Mempalace.Net.OpenAI.Models;

public sealed class MemoryAwareChatResponse
{
    public OpenAIChatResponse Chat { get; set; } = new();

    public BuildContextResult Context { get; set; } = new();

    public string? StoredMemoryId { get; set; }

    public bool StructuredOutputSucceeded { get; set; }

    public StructuredMemoryPayload? Memory { get; set; }
}
