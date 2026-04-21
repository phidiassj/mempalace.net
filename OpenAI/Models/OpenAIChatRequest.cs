namespace Mempalace.Net.OpenAI.Models;

public sealed class OpenAIChatRequest
{
    public string? UserId { get; set; }

    public string? ModelId { get; set; }

    public IReadOnlyList<OpenAIMessage> Messages { get; set; } = Array.Empty<OpenAIMessage>();

    public IReadOnlyList<OpenAIToolDefinition> Tools { get; set; } = Array.Empty<OpenAIToolDefinition>();

    public int MaxToolCalls { get; set; } = 5;

    public OpenAIJsonSchemaResponseFormat? ResponseFormat { get; set; }
}
