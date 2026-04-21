using System.Text.Json;
using Mempalace.Net.Models;
using Mempalace.Net.OpenAI.Models;
using Mempalace.Net.Services;

namespace Mempalace.Net.OpenAI.Services;

public sealed class MemoryAwareChatClient(
    IMempalaceClient mempalaceClient,
    IMempalaceOpenAIClient openAiClient,
    ILocationCanonicalizer locationCanonicalizer) : IMemoryAwareChatClient
{
    private readonly IMempalaceClient _mempalaceClient = mempalaceClient;
    private readonly IMempalaceOpenAIClient _openAiClient = openAiClient;
    private readonly ILocationCanonicalizer _locationCanonicalizer = locationCanonicalizer;

    private const string StructuredResponseSchema = """
{
  "type": "object",
  "description": "Structured response for a memory-aware chat turn. reply is the user-facing answer. memory stores the long-term memory metadata for this turn.",
  "properties": {
    "reply": {
      "type": "string",
      "description": "The final natural-language answer shown to the user. Do not include JSON or markdown fences."
    },
    "memory": {
      "type": "object",
      "description": "Metadata describing how this turn should be stored as long-term memory.",
      "properties": {
        "should_store": {
          "type": "boolean",
          "description": "True when this turn contains durable value worth storing as long-term memory. False only for low-value acknowledgements, chit-chat, or clearly disposable turns."
        },
        "kind": {
          "type": "string",
          "enum": ["episodic", "semantic", "task"],
          "description": "episodic = a specific event or discussion that happened in this turn; semantic = a stable fact, preference, profile detail, or reusable knowledge; task = an unfinished action item, plan, commitment, or follow-up state."
        },
        "summary": {
          "type": "string",
          "description": "A concise factual summary of what should be remembered from this turn. Focus on durable information rather than conversational filler."
        },
        "wing": {
          "type": "string",
          "description": "Top-level topic domain. Use a broad category that can group many future conversations, such as life, work, relationship, health, learning, finance, technology, entertainment, or general."
        },
        "hall": {
          "type": "string",
          "description": "Second-level subtopic inside the wing. Use a stable mid-level category, such as project, career, family, sleep, budgeting, programming, or hobbies. It should be narrower than wing but broader than room."
        },
        "room": {
          "type": "string",
          "description": "Most specific ongoing thread, case, project, event, or recurring issue inside the hall. Examples include mempalace, openai-integration, release-issue, sleep-routine, or interview-prep."
        }
      },
      "required": ["should_store", "kind", "summary", "wing", "hall", "room"],
      "additionalProperties": false
    }
  },
  "required": ["reply", "memory"],
  "additionalProperties": false
}
""";

    private const string StructuredOutputPrompt = """
Return valid JSON only. Do not use markdown fences.
Use this schema exactly:
{
  "reply": "final answer for the user",
  "memory": {
    "should_store": true,
    "kind": "episodic",
    "summary": "short summary of this turn",
    "wing": "project",
    "hall": "mempalace",
    "room": "openai-integration"
  }
}
Rules:
- memory.kind must be one of: episodic, semantic, task
- wing is the broad topic domain for long-term organization
- hall is the stable subtopic inside the chosen wing
- room is the most specific ongoing issue, case, project, person, or thread inside the chosen hall
- prefer stable, reusable category names instead of one-off natural sentences
- if a location is unknown, use "general"
- if the turn has no long-term value, set should_store to false
- keep memory.summary concise and factual
""";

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

        var chat = await ExecuteStructuredChatAsync(request, context, cancellationToken).ConfigureAwait(false);

        if (!TryParseStructuredEnvelope(chat.ResponseText, out var envelope))
        {
            return new MemoryAwareChatResponse
            {
                Chat = chat,
                Context = context,
                StructuredOutputSucceeded = false
            };
        }

        chat.ResponseText = envelope.Reply;
        var normalizedMemory = NormalizeMemory(envelope.Memory);
        var canonicalizedLocation = await this._locationCanonicalizer.CanonicalizeAsync(
            new LocationCanonicalizationRequest
            {
                UserId = request.UserId,
                Wing = normalizedMemory.Wing,
                Hall = normalizedMemory.Hall,
                Room = normalizedMemory.Room
            },
            cancellationToken).ConfigureAwait(false);
        normalizedMemory.Wing = canonicalizedLocation.Wing;
        normalizedMemory.Hall = canonicalizedLocation.Hall;
        normalizedMemory.Room = canonicalizedLocation.Room;

        string? storedMemoryId = null;
        normalizedMemory.ShouldStore = ShouldPersistMemory(request, normalizedMemory, envelope.Reply);
        if (normalizedMemory.ShouldStore)
        {
            storedMemoryId = await this._mempalaceClient.StoreConversationMemoryAsync(
                new StoreConversationMemoryRequest
                {
                    UserId = request.UserId,
                    ConversationId = request.ConversationId,
                    MemoryKind = normalizedMemory.Kind,
                    Wing = normalizedMemory.Wing,
                    Hall = normalizedMemory.Hall,
                    Room = normalizedMemory.Room,
                    Summary = normalizedMemory.Summary,
                    Turns = ChatMemoryOrchestrationHelpers.BuildTurns(request.Messages, request.CurrentQuery, envelope.Reply)
                },
                cancellationToken).ConfigureAwait(false);
        }

        return new MemoryAwareChatResponse
        {
            Chat = chat,
            Context = context,
            StoredMemoryId = storedMemoryId,
            StructuredOutputSucceeded = true,
            Memory = normalizedMemory
        };
    }

    private async Task<OpenAIChatResponse> ExecuteStructuredChatAsync(
        MemoryAwareChatRequest request,
        BuildContextResult context,
        CancellationToken cancellationToken)
    {
        var baseMessages = ChatMemoryOrchestrationHelpers.BuildMessages(context, request);

        try
        {
            return await this._openAiClient.ChatAsync(
                new OpenAIChatRequest
                {
                    UserId = request.UserId,
                    Messages = baseMessages,
                    Tools = request.Tools,
                    ResponseFormat = new OpenAIJsonSchemaResponseFormat
                    {
                        Name = "memory_aware_chat",
                        JsonSchema = StructuredResponseSchema,
                        Description = "Structured chat reply with memory persistence metadata.",
                        Strict = true
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            var fallbackMessages = new List<OpenAIMessage>(baseMessages);
            fallbackMessages.Insert(0, OpenAIMessage.CreateText(OpenAIMessageRole.System, StructuredOutputPrompt));

            return await this._openAiClient.ChatAsync(
                new OpenAIChatRequest
                {
                    UserId = request.UserId,
                    Messages = fallbackMessages,
                    Tools = request.Tools
                },
                cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool TryParseStructuredEnvelope(string responseText, out StructuredMemoryChatEnvelope envelope)
    {
        envelope = new StructuredMemoryChatEnvelope();
        if (string.IsNullOrWhiteSpace(responseText))
        {
            return false;
        }

        foreach (var candidate in EnumerateJsonCandidates(responseText))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<StructuredMemoryChatEnvelope>(
                    candidate,
                    new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                if (parsed is null || string.IsNullOrWhiteSpace(parsed.Reply) || parsed.Memory is null)
                {
                    continue;
                }

                envelope = parsed;
                return true;
            }
            catch (JsonException)
            {
            }
        }

        return false;
    }

    private static StructuredMemoryPayload NormalizeMemory(StructuredMemoryPayload? memory)
    {
        memory ??= new StructuredMemoryPayload();

        return new StructuredMemoryPayload
        {
            ShouldStore = memory.ShouldStore,
            Kind = NormalizeKind(memory.Kind),
            Summary = memory.Summary?.Trim() ?? string.Empty,
            Wing = NormalizeLocation(memory.Wing),
            Hall = NormalizeLocation(memory.Hall),
            Room = NormalizeLocation(memory.Room)
        };
    }

    private static string NormalizeKind(string? kind)
    {
        return kind?.Trim().ToLowerInvariant() switch
        {
            global::Mempalace.Net.Models.MemoryKind.Semantic => global::Mempalace.Net.Models.MemoryKind.Semantic,
            global::Mempalace.Net.Models.MemoryKind.Task => global::Mempalace.Net.Models.MemoryKind.Task,
            _ => global::Mempalace.Net.Models.MemoryKind.Episodic
        };
    }

    private static string NormalizeLocation(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "general" : value.Trim();
    }

    private static bool ShouldPersistMemory(MemoryAwareChatRequest request, StructuredMemoryPayload memory, string reply)
    {
        if (!request.PersistMemory)
        {
            return false;
        }

        if (LooksLikeLowValueTurn(request.CurrentQuery, reply, memory.Summary))
        {
            return false;
        }

        return true;
    }

    private static bool LooksLikeLowValueTurn(string currentQuery, string reply, string summary)
    {
        var combined = string.Join(
            "\n",
            new[] { currentQuery, reply, summary }
                .Where(static text => !string.IsNullOrWhiteSpace(text))
                .Select(static text => text.Trim().ToLowerInvariant()));

        if (string.IsNullOrWhiteSpace(combined))
        {
            return true;
        }

        if (combined.Length >= 24)
        {
            return false;
        }

        string[] lowValuePhrases =
        [
            "ok",
            "okay",
            "thanks",
            "thank you",
            "got it",
            "收到",
            "謝謝",
            "感謝",
            "好",
            "好的",
            "嗯",
            "是",
            "不是",
            "了解",
            "知道了"
        ];

        return lowValuePhrases.Any(phrase => string.Equals(combined, phrase, StringComparison.Ordinal));
    }

    private static IEnumerable<string> EnumerateJsonCandidates(string responseText)
    {
        yield return responseText;

        var trimmed = responseText.Trim();
        if (!ReferenceEquals(trimmed, responseText) && !string.Equals(trimmed, responseText, StringComparison.Ordinal))
        {
            yield return trimmed;
        }

        var fenceCandidate = ExtractMarkdownJsonBlock(trimmed);
        if (!string.IsNullOrWhiteSpace(fenceCandidate))
        {
            yield return fenceCandidate;
        }

        var objectCandidate = ExtractFirstJsonObject(trimmed);
        if (!string.IsNullOrWhiteSpace(objectCandidate))
        {
            yield return objectCandidate;
        }
    }

    private static string? ExtractMarkdownJsonBlock(string text)
    {
        const string fence = "```";
        var start = text.IndexOf(fence, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        var end = text.LastIndexOf(fence, StringComparison.Ordinal);
        if (end <= start)
        {
            return null;
        }

        var block = text[(start + fence.Length)..end].Trim();
        if (block.StartsWith("json", StringComparison.OrdinalIgnoreCase))
        {
            block = block[4..].Trim();
        }

        return string.IsNullOrWhiteSpace(block) ? null : block;
    }

    private static string? ExtractFirstJsonObject(string text)
    {
        var start = text.IndexOf('{');
        if (start < 0)
        {
            return null;
        }

        var depth = 0;
        var inString = false;
        var escaping = false;
        for (var index = start; index < text.Length; index++)
        {
            var ch = text[index];
            if (inString)
            {
                if (escaping)
                {
                    escaping = false;
                    continue;
                }

                if (ch == '\\')
                {
                    escaping = true;
                    continue;
                }

                if (ch == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (ch == '"')
            {
                inString = true;
                continue;
            }

            if (ch == '{')
            {
                depth++;
                continue;
            }

            if (ch != '}')
            {
                continue;
            }

            depth--;
            if (depth == 0)
            {
                return text[start..(index + 1)];
            }
        }

        return null;
    }
}
