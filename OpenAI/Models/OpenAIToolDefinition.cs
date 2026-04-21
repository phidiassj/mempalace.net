namespace Mempalace.Net.OpenAI.Models;

public sealed class OpenAIToolDefinition
{
    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string ParametersJsonSchema { get; set; } = "{\"type\":\"object\",\"properties\":{}}";

    public Func<string, CancellationToken, Task<string>> ExecuteAsync { get; set; } =
        static (_, _) => Task.FromResult(string.Empty);
}
