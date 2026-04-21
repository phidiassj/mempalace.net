namespace Mempalace.Net.OpenAI.Models;

public sealed class OpenAIImageRequest
{
    public string Prompt { get; set; } = string.Empty;

    public string? ModelId { get; set; }

    public bool ReturnBytes { get; set; } = true;
}
