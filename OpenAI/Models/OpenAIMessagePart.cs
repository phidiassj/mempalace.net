namespace Mempalace.Net.OpenAI.Models;

public sealed class OpenAIMessagePart
{
    public string Kind { get; set; } = OpenAIMessagePartKind.Text;

    public string? Text { get; set; }

    public string? ImageUrl { get; set; }

    public byte[]? ImageBytes { get; set; }

    public string? MediaType { get; set; }

    public string? Detail { get; set; }
}
