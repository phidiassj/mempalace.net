using Mempalace.Net.OpenAI.Models;

namespace Mempalace.Net.OpenAI.Services;

public interface IMempalaceOpenAIClient
{
    Task<OpenAIChatResponse> ChatAsync(OpenAIChatRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<float>> CreateEmbeddingAsync(string text, string? modelId = null, CancellationToken cancellationToken = default);

    Task<OpenAITranscriptionResult> TranscribeAudioAsync(string audioFilePath, string? modelId = null, CancellationToken cancellationToken = default);

    Task<OpenAIImageResult> GenerateImageAsync(OpenAIImageRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken = default);
}
