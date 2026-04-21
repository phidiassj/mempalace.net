using Microsoft.Extensions.VectorData;

namespace Mempalace.Net.Models;

public sealed class MemoryRecord
{
    public string Id { get; set; } = string.Empty;

    public string UserId { get; set; } = string.Empty;

    public string ConversationId { get; set; } = string.Empty;

    public string MemoryKind { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public string Wing { get; set; } = string.Empty;

    public string Hall { get; set; } = string.Empty;

    public string Room { get; set; } = string.Empty;

    public string Tags { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public ReadOnlyMemory<float> Embedding { get; set; }

    public static VectorStoreCollectionDefinition BuildDefinition(int embeddingDimensions)
    {
        return new VectorStoreCollectionDefinition
        {
            Properties =
            [
                new VectorStoreKeyProperty(nameof(Id), typeof(string)),
                new VectorStoreDataProperty(nameof(UserId), typeof(string)) { IsIndexed = true },
                new VectorStoreDataProperty(nameof(ConversationId), typeof(string)) { IsIndexed = true },
                new VectorStoreDataProperty(nameof(MemoryKind), typeof(string)) { IsIndexed = true },
                new VectorStoreDataProperty(nameof(Title), typeof(string)),
                new VectorStoreDataProperty(nameof(Content), typeof(string)),
                new VectorStoreDataProperty(nameof(Wing), typeof(string)) { IsIndexed = true },
                new VectorStoreDataProperty(nameof(Hall), typeof(string)) { IsIndexed = true },
                new VectorStoreDataProperty(nameof(Room), typeof(string)) { IsIndexed = true },
                new VectorStoreDataProperty(nameof(Tags), typeof(string)),
                new VectorStoreDataProperty(nameof(CreatedAt), typeof(DateTimeOffset)) { IsIndexed = true },
                new VectorStoreVectorProperty(nameof(Embedding), typeof(ReadOnlyMemory<float>), embeddingDimensions)
            ]
        };
    }
}
