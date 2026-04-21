namespace Mempalace.Net.OpenAI.Models;

public sealed class OpenAIJsonSchemaResponseFormat
{
    public string Name { get; set; } = "structured_output";

    public string JsonSchema { get; set; } = "{\"type\":\"object\"}";

    public string? Description { get; set; }

    public bool? Strict { get; set; } = true;
}
