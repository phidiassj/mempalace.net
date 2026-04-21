namespace Mempalace.Net.OpenAI.Models;

public sealed class OpenAIChatResponse
{
    public string ModelId { get; set; } = string.Empty;

    public string ResponseText { get; set; } = string.Empty;

    public int UsageInput { get; set; }

    public int UsageOutput { get; set; }

    public IReadOnlyList<OpenAIToolCallRecord> ToolCalls { get; set; } = Array.Empty<OpenAIToolCallRecord>();
}
