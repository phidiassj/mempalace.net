using Mempalace.Net.OpenAI.Models;

namespace Mempalace.Net.OpenAI.Services;

public interface IManualMemoryChatClient
{
    Task<MemoryAwareChatResponse> CompleteAsync(MemoryAwareChatRequest request, CancellationToken cancellationToken = default);
}
