using Mempalace.Net.Models;
using Mempalace.Net.OpenAI.Models;
using Mempalace.Net.Services;

namespace Mempalace.Net.OpenAI.Services;

public sealed class ManualMemoryChatClient(IMempalaceClient mempalaceClient, IMempalaceOpenAIClient openAiClient) : IManualMemoryChatClient
{
    private readonly IMempalaceClient _mempalaceClient = mempalaceClient;
    private readonly IMempalaceOpenAIClient _openAiClient = openAiClient;

    public async Task<MemoryAwareChatResponse> CompleteAsync(MemoryAwareChatRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var context = await this._mempalaceClient.BuildContextAsync(
            new BuildContextRequest
            {
                UserId = request.UserId,
                CurrentQuery = request.CurrentQuery,
                ConversationId = request.ConversationId,
                CreatedAfter = request.CreatedAfter,
                CreatedBefore = request.CreatedBefore,
                MaxCharacters = request.MaxContextCharacters,
                MinScore = request.MinContextScore,
                Wing = request.Wing,
                Hall = request.Hall,
                Room = request.Room
            },
            cancellationToken).ConfigureAwait(false);

        var messages = ChatMemoryOrchestrationHelpers.BuildMessages(context, request);
        var chat = await this._openAiClient.ChatAsync(
            new OpenAIChatRequest
            {
                UserId = request.UserId,
                Messages = messages,
                Tools = request.Tools
            },
            cancellationToken).ConfigureAwait(false);

        string? storedMemoryId = null;
        if (request.PersistMemory)
        {
            storedMemoryId = await this._mempalaceClient.StoreConversationMemoryAsync(
                new StoreConversationMemoryRequest
                {
                    UserId = request.UserId,
                    ConversationId = request.ConversationId,
                    MemoryKind = request.MemoryKind,
                    Wing = request.Wing,
                    Hall = request.Hall,
                    Room = request.Room,
                    Summary = request.CurrentQuery,
                    Turns = ChatMemoryOrchestrationHelpers.BuildTurns(request.Messages, request.CurrentQuery, chat.ResponseText)
                },
                cancellationToken).ConfigureAwait(false);
        }

        return new MemoryAwareChatResponse
        {
            Chat = chat,
            Context = context,
            StoredMemoryId = storedMemoryId
        };
    }
}
