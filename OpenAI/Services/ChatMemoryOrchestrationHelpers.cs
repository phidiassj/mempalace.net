using Mempalace.Net.Models;
using Mempalace.Net.OpenAI.Models;

namespace Mempalace.Net.OpenAI.Services;

internal static class ChatMemoryOrchestrationHelpers
{
    public static List<OpenAIMessage> BuildMessages(BuildContextResult context, MemoryAwareChatRequest request)
    {
        var messages = new List<OpenAIMessage>();

        if (!string.IsNullOrWhiteSpace(request.SystemPrompt))
        {
            messages.Add(OpenAIMessage.CreateText(OpenAIMessageRole.System, request.SystemPrompt));
        }

        if (!string.IsNullOrWhiteSpace(context.Context))
        {
            messages.Add(OpenAIMessage.CreateText(
                OpenAIMessageRole.System,
                "Relevant long-term memory context:" + Environment.NewLine + context.Context));
        }

        if (request.RecentMessages.Count > 0)
        {
            messages.Add(OpenAIMessage.CreateText(
                OpenAIMessageRole.System,
                "Recent conversation context follows. Use it as the short-term conversation state and prefer it over long-term memory when resolving references."));
            messages.AddRange(request.RecentMessages);
        }

        if (request.Messages.Count > 0)
        {
            messages.AddRange(request.Messages);
        }
        else
        {
            messages.Add(OpenAIMessage.CreateText(OpenAIMessageRole.User, request.CurrentQuery));
        }

        return messages;
    }

    public static IReadOnlyList<ConversationTurn> BuildTurns(IReadOnlyList<OpenAIMessage> messages, string currentQuery, string responseText)
    {
        var turns = new List<ConversationTurn>();
        foreach (var message in messages.Where(x => x.Role is OpenAIMessageRole.User or OpenAIMessageRole.Assistant))
        {
            var text = FlattenMessage(message);
            if (!string.IsNullOrWhiteSpace(text))
            {
                turns.Add(new ConversationTurn
                {
                    Role = message.Role,
                    Content = text
                });
            }
        }

        if (!turns.Any())
        {
            turns.Add(new ConversationTurn
            {
                Role = OpenAIMessageRole.User,
                Content = currentQuery
            });
        }

        turns.Add(new ConversationTurn
        {
            Role = OpenAIMessageRole.Assistant,
            Content = responseText
        });

        return turns;
    }

    public static string FlattenMessage(OpenAIMessage message)
    {
        var parts = message.Parts.Select(part => part.Kind switch
        {
            OpenAIMessagePartKind.ImageUrl => $"[image:{part.ImageUrl}]",
            OpenAIMessagePartKind.ImageBytes => "[image-bytes]",
            _ => part.Text ?? string.Empty
        });

        return string.Join(Environment.NewLine, parts.Where(static x => !string.IsNullOrWhiteSpace(x)));
    }
}
