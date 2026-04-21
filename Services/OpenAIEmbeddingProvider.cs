using System.ClientModel;
using OpenAI;
using OpenAI.Embeddings;

namespace Mempalace.Net.Services;

internal sealed class OpenAIEmbeddingProvider
{
    private readonly EmbeddingClient _embeddingClient;
    private readonly EmbeddingGenerationOptions _embeddingOptions;

    public OpenAIEmbeddingProvider(MempalaceOptions options)
    {
        var clientOptions = new OpenAIClientOptions();

        if (!string.IsNullOrWhiteSpace(options.OpenAIOrganizationId))
        {
            clientOptions.OrganizationId = options.OpenAIOrganizationId;
        }

        if (!string.IsNullOrWhiteSpace(options.OpenAIProjectId))
        {
            clientOptions.ProjectId = options.OpenAIProjectId;
        }

        this._embeddingClient = new EmbeddingClient(options.EmbeddingModelId, new ApiKeyCredential(options.OpenAIApiKey), clientOptions);
        this._embeddingOptions = new EmbeddingGenerationOptions
        {
            Dimensions = options.EmbeddingDimensions
        };
    }

    public async Task<ReadOnlyMemory<float>> GenerateAsync(string text, string? endUserId, CancellationToken cancellationToken)
    {
        this._embeddingOptions.EndUserId = endUserId;

        var embedding = await this._embeddingClient.GenerateEmbeddingAsync(text, this._embeddingOptions, cancellationToken).ConfigureAwait(false);
        return embedding.Value.ToFloats();
    }
}
