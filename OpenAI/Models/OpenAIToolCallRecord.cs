namespace Mempalace.Net.OpenAI.Models;

public sealed class OpenAIToolCallRecord
{
    public string ToolName { get; set; } = string.Empty;

    public string ArgumentsJson { get; set; } = "{}";

    public string Result { get; set; } = string.Empty;
}
