namespace Mempalace.Net.OpenAI.Models;

public sealed class StructuredMemoryChatEnvelope
{
    public string Reply { get; set; } = string.Empty;

    public StructuredMemoryPayload Memory { get; set; } = new();
}
