using System.ComponentModel.DataAnnotations;

using Mempalace.Net.Models;

namespace Mempalace.Net;

public sealed class MempalaceOptions
{
    public const string SectionName = "Mempalace";

    [Required]
    public string DatabasePath { get; set; } = Path.Combine("App_Data", "mempalace.db");

    [Required]
    public string OpenAIApiKey { get; set; } = string.Empty;

    [Required]
    public string EmbeddingModelId { get; set; } = "text-embedding-3-small";

    [Required]
    public string ChatModelId { get; set; } = "gpt-5-mini";

    [Required]
    public string ImageModelId { get; set; } = "gpt-image-1";

    [Required]
    public string SpeechToTextModelId { get; set; } = "whisper-1";

    [Required]
    public string OpenAIBaseEndpoint { get; set; } = "https://api.openai.com/v1";

    [Range(1, 3072)]
    public int EmbeddingDimensions { get; set; } = 512;

    [Required]
    public string CollectionName { get; set; } = "conversation_memories";

    [Range(1, 50)]
    public int DefaultTopK { get; set; } = 6;

    [Range(0, 1)]
    public double LocationSimilarityAcceptThreshold { get; set; } = 0.82d;

    [Range(0, 1)]
    public double LocationSimilarityMarginThreshold { get; set; } = 0.08d;

    [Range(0, 1)]
    public double LocationLexicalWeight { get; set; } = 0.35d;

    [Range(0, 1)]
    public double LocationSemanticWeight { get; set; } = 0.5d;

    [Range(0, 1)]
    public double LocationUsageWeight { get; set; } = 0.15d;

    public IReadOnlyList<LocationAliasEntry> LocationAliases { get; set; } = Array.Empty<LocationAliasEntry>();

    public string? OpenAIOrganizationId { get; set; }

    public string? OpenAIProjectId { get; set; }

    public string AnthropicVersion { get; set; } = "2023-06-01";

    public string ResolveDatabasePath()
    {
        return Path.IsPathRooted(this.DatabasePath)
            ? this.DatabasePath
            : Path.GetFullPath(this.DatabasePath, AppContext.BaseDirectory);
    }

    public void Validate()
    {
        Validator.ValidateObject(this, new ValidationContext(this), validateAllProperties: true);

        if (string.IsNullOrWhiteSpace(this.OpenAIApiKey))
        {
            throw new ValidationException($"{nameof(this.OpenAIApiKey)} must be configured.");
        }
    }
}
