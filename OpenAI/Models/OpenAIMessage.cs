namespace Mempalace.Net.OpenAI.Models;

public sealed class OpenAIMessage
{
    public string Role { get; set; } = OpenAIMessageRole.User;

    public string? ToolCallId { get; set; }

    public IReadOnlyList<OpenAIMessagePart> Parts { get; set; } = Array.Empty<OpenAIMessagePart>();

    public static OpenAIMessage CreateText(string role, string text)
    {
        return new OpenAIMessage
        {
            Role = role,
            Parts =
            [
                new OpenAIMessagePart
                {
                    Kind = OpenAIMessagePartKind.Text,
                    Text = text
                }
            ]
        };
    }
}
