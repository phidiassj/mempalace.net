using Mempalace.Net.Models;

namespace Mempalace.Net.Services;

public interface IMempalaceClient
{
    Task EnsureCreatedAsync(CancellationToken cancellationToken = default);

    Task<string> StoreConversationMemoryAsync(StoreConversationMemoryRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MemorySearchResult>> SearchMemoriesAsync(SearchMemoriesRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LocationCatalogItem>> GetLocationCatalogAsync(string userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<float>> CreateEmbeddingVectorAsync(string text, CancellationToken cancellationToken = default);

    Task<BuildContextResult> BuildContextAsync(string userId, string currentQuery, CancellationToken cancellationToken = default);

    Task<BuildContextResult> BuildContextAsync(string userId, string currentQuery, int maxCharacters, CancellationToken cancellationToken = default);

    Task<BuildContextResult> BuildContextAsync(
        string userId,
        string currentQuery,
        DateTimeOffset? createdAfter,
        DateTimeOffset? createdBefore,
        int? maxCharacters = null,
        string? wing = null,
        string? hall = null,
        string? room = null,
        CancellationToken cancellationToken = default);

    Task<BuildContextResult> BuildContextAsync(BuildContextRequest request, CancellationToken cancellationToken = default);
}
