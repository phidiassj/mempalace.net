using System.ClientModel;
using System.ClientModel.Primitives;
using global::OpenAI;
using global::OpenAI.Audio;
using global::OpenAI.Chat;
using global::OpenAI.Embeddings;
using global::OpenAI.Images;
using global::OpenAI.Models;
using Mempalace.Net.OpenAI.Models;
using Serilog;
using System.Text;

namespace Mempalace.Net.OpenAI.Services;

public sealed class MempalaceOpenAIClient : IMempalaceOpenAIClient
{
    private static readonly ILogger Logger = Log.ForContext<MempalaceOpenAIClient>();
    private readonly ApiKeyCredential _credential;
    private readonly OpenAIClientOptions _options;
    private readonly MempalaceOptions _mempalaceOptions;

    public MempalaceOpenAIClient(MempalaceOptions options)
    {
        this._mempalaceOptions = options ?? throw new ArgumentNullException(nameof(options));
        this._mempalaceOptions.Validate();
        this._credential = new ApiKeyCredential(this._mempalaceOptions.OpenAIApiKey);
        this._options = BuildClientOptions(this._mempalaceOptions);
    }

    public async Task<OpenAIChatResponse> ChatAsync(OpenAIChatRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Messages.Count == 0)
        {
            throw new ArgumentException("At least one message is required.", nameof(request));
        }

        var usedModel = request.ModelId ?? this._mempalaceOptions.ChatModelId;
        var client = new ChatClient(usedModel, this._credential, this._options);
        var conversation = request.Messages.Select(MapMessage).ToList();
        var toolCalls = new List<OpenAIToolCallRecord>();

        var lastAssistantText = string.Empty;
        var assistantTextSegments = new List<string>();
        var totalInput = 0;
        var totalOutput = 0;
        var remainingToolCalls = Math.Max(0, request.MaxToolCalls);
        var continueLoop = false;
        var includeTools = request.Tools.Count > 0;
        var round = 0;

        do
        {
            round++;
            continueLoop = false;
            var chatOptions = BuildChatOptions(request, includeTools);
            var completion = await client.CompleteChatAsync(conversation, chatOptions, cancellationToken).ConfigureAwait(false);
            totalInput += completion.Value.Usage.InputTokenCount;
            totalOutput += completion.Value.Usage.OutputTokenCount;
            var completionText = ExtractCompletionText(completion.Value.Content);
            if (!string.IsNullOrWhiteSpace(completionText))
            {
                assistantTextSegments.Add(completionText);
            }

            Logger.Information(
                "[MempalaceOpenAIClient.ChatAsync] Round={Round}, RequestedModel={RequestedModel}, FinishReason={FinishReason}, ContentLength={ContentLength}, ContentPartCount={ContentPartCount}, ToolCallCount={ToolCallCount}, UsageInput={UsageInput}, UsageOutput={UsageOutput}, ContentPreview={ContentPreview}",
                round,
                usedModel,
                completion.Value.FinishReason.ToString(),
                completionText.Length,
                completion.Value.Content.Count,
                completion.Value.ToolCalls.Count,
                completion.Value.Usage.InputTokenCount,
                completion.Value.Usage.OutputTokenCount,
                BuildPreview(completionText));

            switch (completion.Value.FinishReason)
            {
                case ChatFinishReason.Stop:
                    lastAssistantText = !string.IsNullOrWhiteSpace(completionText)
                        ? completionText
                        : string.Join(Environment.NewLine, assistantTextSegments.Where(static x => !string.IsNullOrWhiteSpace(x)));
                    break;
                case ChatFinishReason.ToolCalls when remainingToolCalls > 0:
                    conversation.Add(new AssistantChatMessage(completion.Value));
                    foreach (var toolCall in completion.Value.ToolCalls)
                    {
                        var definition = request.Tools.FirstOrDefault(x => string.Equals(x.Name, toolCall.FunctionName, StringComparison.Ordinal));
                        var argumentsJson = toolCall.FunctionArguments.ToString();
                        var toolResult = definition is null
                            ? $"Unknown tool: {toolCall.FunctionName}"
                            : await definition.ExecuteAsync(argumentsJson, cancellationToken).ConfigureAwait(false);

                        Logger.Information(
                            "[MempalaceOpenAIClient.ChatAsync] ToolCall Round={Round}, ToolName={ToolName}, ArgumentsPreview={ArgumentsPreview}, ResultLength={ResultLength}, ResultPreview={ResultPreview}",
                            round,
                            toolCall.FunctionName,
                            BuildPreview(argumentsJson),
                            toolResult?.Length ?? 0,
                            BuildPreview(toolResult));

                        toolCalls.Add(new OpenAIToolCallRecord
                        {
                            ToolName = toolCall.FunctionName,
                            ArgumentsJson = argumentsJson,
                            Result = toolResult ?? string.Empty
                        });

                        conversation.Add(new ToolChatMessage(toolCall.Id, toolResult ?? string.Empty));
                    }

                    remainingToolCalls--;
                    includeTools = false;
                    continueLoop = completion.Value.ToolCalls.Count > 0;
                    break;
                case ChatFinishReason.ToolCalls:
                    lastAssistantText = !string.IsNullOrWhiteSpace(completionText)
                        ? completionText
                        : "The model requested additional tool calls after tool use was disabled.";
                    break;
                case ChatFinishReason.Length:
                    lastAssistantText = "Incomplete model output due to max tokens or token limit exceeded.";
                    break;
                case ChatFinishReason.ContentFilter:
                    lastAssistantText = "Omitted content due to a content filter flag.";
                    break;
                default:
                    lastAssistantText = completion.Value.FinishReason.ToString();
                    break;
            }
        }
        while (continueLoop);

        return new OpenAIChatResponse
        {
            ModelId = usedModel,
            ResponseText = !string.IsNullOrWhiteSpace(lastAssistantText)
                ? lastAssistantText
                : string.Join(Environment.NewLine, assistantTextSegments.Where(static x => !string.IsNullOrWhiteSpace(x))),
            UsageInput = totalInput,
            UsageOutput = totalOutput,
            ToolCalls = toolCalls
        };
    }

    private static ChatCompletionOptions BuildChatOptions(OpenAIChatRequest request, bool includeTools)
    {
        var options = new ChatCompletionOptions();

        if (includeTools && request.Tools.Count > 0)
        {
            options.ToolChoice = ChatToolChoice.CreateAutoChoice();
            foreach (var tool in request.Tools)
            {
                options.Tools.Add(ChatTool.CreateFunctionTool(
                    tool.Name,
                    tool.Description,
                    BinaryData.FromString(tool.ParametersJsonSchema)));
            }
        }

        if (request.ResponseFormat is not null)
        {
            options.ResponseFormat = ChatResponseFormat.CreateJsonSchemaFormat(
                request.ResponseFormat.Name,
                BinaryData.FromString(request.ResponseFormat.JsonSchema),
                request.ResponseFormat.Description,
                request.ResponseFormat.Strict);
        }

        return options;
    }

    public async Task<IReadOnlyList<float>> CreateEmbeddingAsync(string text, string? modelId = null, CancellationToken cancellationToken = default)
    {
        var client = new EmbeddingClient(modelId ?? this._mempalaceOptions.EmbeddingModelId, this._credential, this._options);
        var response = await client.GenerateEmbeddingAsync(
            text,
            new EmbeddingGenerationOptions
            {
                Dimensions = this._mempalaceOptions.EmbeddingDimensions
            },
            cancellationToken).ConfigureAwait(false);

        return response.Value.ToFloats().ToArray();
    }

    public async Task<OpenAITranscriptionResult> TranscribeAudioAsync(string audioFilePath, string? modelId = null, CancellationToken cancellationToken = default)
    {
        var client = new AudioClient(modelId ?? this._mempalaceOptions.SpeechToTextModelId, this._credential, this._options);
        await using var stream = File.OpenRead(audioFilePath);
        var transcription = await client.TranscribeAudioAsync(
            stream,
            Path.GetFileName(audioFilePath),
            new AudioTranscriptionOptions
            {
                ResponseFormat = AudioTranscriptionFormat.Verbose,
                TimestampGranularities = AudioTimestampGranularities.Word | AudioTimestampGranularities.Segment
            },
            cancellationToken).ConfigureAwait(false);

        return new OpenAITranscriptionResult
        {
            ModelId = modelId ?? this._mempalaceOptions.SpeechToTextModelId,
            Text = transcription.Value.Text
        };
    }

    public async Task<OpenAIImageResult> GenerateImageAsync(OpenAIImageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var client = new ImageClient(request.ModelId ?? this._mempalaceOptions.ImageModelId, this._credential, this._options);
        var generated = await client.GenerateImageAsync(
            request.Prompt,
            new ImageGenerationOptions
            {
                Quality = GeneratedImageQuality.High,
                Size = GeneratedImageSize.W1024xH1024,
                Style = GeneratedImageStyle.Vivid,
                ResponseFormat = request.ReturnBytes ? GeneratedImageFormat.Bytes : GeneratedImageFormat.Uri
            },
            cancellationToken).ConfigureAwait(false);

        return new OpenAIImageResult
        {
            Bytes = generated.Value.ImageBytes?.ToArray(),
            Url = generated.Value.ImageUri
        };
    }

    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        var client = new OpenAIModelClient(this._credential, this._options);
        var response = await client.GetModelsAsync(cancellationToken).ConfigureAwait(false);

        return response.Value
            .Select(x => x.Id)
            .Where(static x => !string.IsNullOrWhiteSpace(x))
            .ToArray();
    }

    private static ChatMessage MapMessage(OpenAIMessage message)
    {
        var parts = message.Parts.Select(MapPart).ToArray();

        return message.Role switch
        {
            OpenAIMessageRole.System => new SystemChatMessage(parts),
            OpenAIMessageRole.Developer => new SystemChatMessage(parts),
            OpenAIMessageRole.Assistant => new AssistantChatMessage(parts),
            OpenAIMessageRole.Tool => new ToolChatMessage(message.ToolCallId ?? string.Empty, parts),
            _ => new UserChatMessage(parts)
        };
    }

    private static ChatMessageContentPart MapPart(OpenAIMessagePart part)
    {
        return part.Kind switch
        {
            OpenAIMessagePartKind.ImageUrl => ChatMessageContentPart.CreateImagePart(
                new Uri(part.ImageUrl ?? throw new InvalidOperationException("ImageUrl is required."), UriKind.Absolute),
                MapDetail(part.Detail)),
            OpenAIMessagePartKind.ImageBytes => ChatMessageContentPart.CreateImagePart(
                new Uri(BuildDataUrl(
                    part.ImageBytes ?? throw new InvalidOperationException("ImageBytes are required."),
                    part.MediaType ?? "image/png"), UriKind.Absolute),
                MapDetail(part.Detail)),
            _ => ChatMessageContentPart.CreateTextPart(part.Text ?? string.Empty)
        };
    }

    private static ChatImageDetailLevel? MapDetail(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail))
        {
            return null;
        }

        var normalized = detail.Trim().ToLowerInvariant();
        if (normalized == "auto")
        {
            return null;
        }

        return normalized switch
        {
            "high" => ChatImageDetailLevel.High,
            "low" => ChatImageDetailLevel.Low,
            _ => null
        };
    }

    private static string ExtractCompletionText(IEnumerable<ChatMessageContentPart> parts)
    {
        var builder = new StringBuilder();
        foreach (var part in parts)
        {
            if (!string.IsNullOrWhiteSpace(part.Text))
            {
                if (builder.Length > 0)
                {
                    builder.AppendLine();
                }

                builder.Append(part.Text);
            }
        }

        return builder.ToString();
    }

    private static string BuildPreview(string? text, int maxLength = 500)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "(empty)";
        }

        var normalized = text.Replace("\r", "\\r").Replace("\n", "\\n");
        return normalized.Length <= maxLength
            ? normalized
            : normalized[..maxLength] + "...";
    }

    private static string BuildDataUrl(byte[] bytes, string mediaType)
    {
        return $"data:{mediaType};base64,{Convert.ToBase64String(bytes)}";
    }

    private static OpenAIClientOptions BuildClientOptions(MempalaceOptions options)
    {
        OpenAIClientOptions clientOptions;
        if (!string.Equals(options.OpenAIBaseEndpoint, "https://api.openai.com/v1", StringComparison.OrdinalIgnoreCase))
        {
            var handler = new OpenAICustomHeaderHandler(
                options.OpenAIApiKey,
                options.OpenAIBaseEndpoint,
                options.AnthropicVersion)
            {
                InnerHandler = new HttpClientHandler()
            };
            var httpClient = new HttpClient(handler, disposeHandler: true)
            {
                BaseAddress = new Uri(options.OpenAIBaseEndpoint),
                Timeout = TimeSpan.FromSeconds(60)
            };

            clientOptions = new OpenAIClientOptions
            {
                Endpoint = new Uri(options.OpenAIBaseEndpoint),
                Transport = new HttpClientPipelineTransport(httpClient)
            };
        }
        else
        {
            clientOptions = new OpenAIClientOptions();
        }

        if (!string.IsNullOrWhiteSpace(options.OpenAIOrganizationId))
        {
            clientOptions.OrganizationId = options.OpenAIOrganizationId;
        }

        if (!string.IsNullOrWhiteSpace(options.OpenAIProjectId))
        {
            clientOptions.ProjectId = options.OpenAIProjectId;
        }

        return clientOptions;
    }
}
