# mempalace.net

`mempalace.net` is a .NET component library for long-term, user-scoped conversational memory. It stores summarized conversation turns in SQLite with vector search, then builds compact memory context that can be attached to future chat requests.

The project is inspired by [MemPalace](https://github.com/MemPalace/mempalace), but is implemented as a reusable C# DLL for ASP.NET Core, desktop apps, workers, or any .NET host that needs memory-aware chat without carrying the full conversation history into every request.

## Goals

- Store long-term chat memory by `UserId`, with optional `ConversationId`.
- Retrieve relevant memories by semantic similarity, time range, and optional `wing` / `hall` / `room` filters.
- Keep short, bounded context for model prompts instead of replaying the full chat log.
- Provide both DI-based and direct-initialization usage.
- Wrap OpenAI.NET behind library-owned models and services, so host applications do not need to reference OpenAI SDK types directly.
- Support Windows and Linux through SQLite and .NET.

## Project Structure

```text
mempalace.net/
  DependencyInjection/
    MempalaceServiceCollectionExtensions.cs
  Models/
    BuildContextRequest.cs
    BuildContextResult.cs
    ConversationTurn.cs
    MemoryRecord.cs
    SearchMemoriesRequest.cs
    StoreConversationMemoryRequest.cs
    ...
  Services/
    IMempalaceClient.cs
    MempalaceClient.cs
    ILocationCanonicalizer.cs
    LocationCanonicalizer.cs
    OpenAIEmbeddingProvider.cs
  OpenAI/
    DependencyInjection/
      MempalaceOpenAIServiceCollectionExtensions.cs
    Models/
      MemoryAwareChatRequest.cs
      OpenAIChatRequest.cs
      OpenAIMessage.cs
      OpenAIToolDefinition.cs
      ...
    Services/
      MemoryAwareChatClient.cs
      ManualMemoryChatClient.cs
      MempalaceOpenAIClient.cs
      OpenAICustomHeaderHandler.cs
```

### Core Layer

The core layer stores and retrieves memories:

- `MempalaceClient` persists memories and builds context.
- `OpenAIEmbeddingProvider` creates embeddings with OpenAI.NET.
- `LocationCanonicalizer` reduces near-duplicate `wing`, `hall`, and `room` labels through alias, lexical, semantic, and usage-based scoring.

### OpenAI Layer

The OpenAI layer is still inside the same DLL:

- `MempalaceOpenAIClient` wraps chat, embedding, STT, image generation, model listing, tools, JSON schema response format, and custom endpoint headers.
- `MemoryAwareChatClient` performs memory retrieval, structured chat output, memory extraction, location canonicalization, and storage.
- `ManualMemoryChatClient` performs memory retrieval and chat completion, but leaves memory metadata decisions to the caller.

## Configuration

```json
{
  "Mempalace": {
    "DatabasePath": "App_Data/mempalace.db",
    "OpenAIApiKey": "<your-api-key>",
    "OpenAIBaseEndpoint": "https://api.openai.com/v1",
    "EmbeddingModelId": "text-embedding-3-small",
    "EmbeddingDimensions": 512,
    "ChatModelId": "gpt-5-mini",
    "ImageModelId": "gpt-image-1",
    "SpeechToTextModelId": "whisper-1",
    "CollectionName": "conversation_memories",
    "DefaultTopK": 6
  }
}
```

Important options:

- `DatabasePath`: SQLite database path. Relative paths are resolved from `AppContext.BaseDirectory`.
- `OpenAIApiKey`: API key used by OpenAI.NET and custom OpenAI-compatible endpoints.
- `OpenAIBaseEndpoint`: defaults to OpenAI. Can point to compatible endpoints.
- `AnthropicVersion`: sent as `anthropic-version` when the endpoint host is Anthropic.
- `EmbeddingModelId`: default is `text-embedding-3-small`.
- `EmbeddingDimensions`: default is `512`.
- `DefaultTopK`: default semantic candidate count when building context.

## Dependency Injection

```csharp
using Mempalace.Net;
using Mempalace.Net.DependencyInjection;
using Mempalace.Net.OpenAI.DependencyInjection;

builder.Services
    .AddMempalace(builder.Configuration.GetSection(MempalaceOptions.SectionName))
    .AddMempalaceOpenAI();
```

Inject the services you need:

```csharp
using Mempalace.Net.OpenAI.Models;
using Mempalace.Net.OpenAI.Services;

public sealed class ChatService(IMemoryAwareChatClient chatClient)
{
    public async Task<string> ReplyAsync(string userId, string userText, CancellationToken cancellationToken)
    {
        var response = await chatClient.CompleteAsync(
            new MemoryAwareChatRequest
            {
                UserId = userId,
                CurrentQuery = userText,
                MaxContextCharacters = 3000,
                MinContextScore = 0.65,
                Messages =
                [
                    OpenAIMessage.CreateText(OpenAIMessageRole.User, userText)
                ]
            },
            cancellationToken);

        return response.Chat.ResponseText;
    }
}
```

## Direct Initialization

```csharp
using Mempalace.Net;
using Mempalace.Net.OpenAI.Services;
using Mempalace.Net.Services;

var options = new MempalaceOptions
{
    DatabasePath = "App_Data/mempalace.db",
    OpenAIApiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? "",
    EmbeddingModelId = "text-embedding-3-small",
    EmbeddingDimensions = 512,
    ChatModelId = "gpt-5-mini"
};

var mempalace = new MempalaceClient(options);
var openAi = new MempalaceOpenAIClient(options);
var canonicalizer = new LocationCanonicalizer(mempalace, options);
var memoryChat = new MemoryAwareChatClient(mempalace, openAi, canonicalizer);
```

## Entry Classes

### MemoryAwareChatClient

Use `MemoryAwareChatClient` when you want the component to manage the full long-term memory loop.

It does the following in one call:

- Builds long-term memory context from `UserId` and `CurrentQuery`.
- Sends a structured-output chat request.
- Expects the model to return `reply` and `memory`.
- Canonicalizes `wing`, `hall`, and `room`.
- Stores the turn when the memory is valuable.
- Returns only the user-facing reply in `response.Chat.ResponseText`.

```csharp
using Mempalace.Net.OpenAI.Models;
using Mempalace.Net.OpenAI.Services;

MemoryAwareChatResponse response = await memoryChat.CompleteAsync(
    new MemoryAwareChatRequest
    {
        UserId = "user-123",
        ConversationId = "thread-20260421",
        CurrentQuery = "請記住我正在開發 mempalace.net 的 README",
        SystemPrompt = "You are a concise software assistant.",
        MaxContextCharacters = 3000,
        MinContextScore = 0.65,
        RecentMessages =
        [
            OpenAIMessage.CreateText(OpenAIMessageRole.User, "我們剛剛討論長期記憶設計。"),
            OpenAIMessage.CreateText(OpenAIMessageRole.Assistant, "短期上下文應與長期摘要分開處理。")
        ],
        Messages =
        [
            OpenAIMessage.CreateText(OpenAIMessageRole.User, "請幫我整理下一步。")
        ]
    });

Console.WriteLine(response.Chat.ResponseText);
Console.WriteLine(response.StoredMemoryId);
Console.WriteLine(response.Memory?.Wing);
```

Use `RecentMessages` for short-term continuity. These messages are added to the prompt but are not stored as long-term memory by themselves. Long-term memory context is controlled separately by `MaxContextCharacters`, `MinContextScore`, time filters, and optional `wing` / `hall` / `room`.

### ManualMemoryChatClient

Use `ManualMemoryChatClient` when your application wants to decide memory metadata itself.

It retrieves memory context and calls the model, but it does not require the model to return the structured memory envelope. If `PersistMemory` is true, it stores the turn using the metadata provided in the request.

```csharp
using Mempalace.Net.Models;
using Mempalace.Net.OpenAI.Models;
using Mempalace.Net.OpenAI.Services;

MemoryAwareChatResponse response = await manualChat.CompleteAsync(
    new MemoryAwareChatRequest
    {
        UserId = "user-123",
        CurrentQuery = "我今天完成 README 初稿",
        PersistMemory = true,
        MemoryKind = MemoryKind.Episodic,
        Wing = "technology",
        Hall = "project",
        Room = "mempalace.net",
        MaxContextCharacters = 3000,
        Messages =
        [
            OpenAIMessage.CreateText(OpenAIMessageRole.User, "請幫我產生 commit message。")
        ]
    });

Console.WriteLine(response.Chat.ResponseText);
Console.WriteLine(response.StoredMemoryId);
```

This is useful when your host app already has its own classifier, workflow state, UI form, or post-processing pipeline for memory metadata.

### MempalaceOpenAIClient

Use `MempalaceOpenAIClient` when you only need OpenAI-compatible functionality without memory orchestration.

It wraps OpenAI.NET and exposes library-owned request/response models:

- `ChatAsync`
- `CreateEmbeddingAsync`
- `TranscribeAudioAsync`
- `GenerateImageAsync`
- `ListModelsAsync`

```csharp
using Mempalace.Net.OpenAI.Models;
using Mempalace.Net.OpenAI.Services;

OpenAIChatResponse chat = await openAi.ChatAsync(
    new OpenAIChatRequest
    {
        ModelId = "gpt-5-mini",
        UserId = "user-123",
        Messages =
        [
            OpenAIMessage.CreateText(OpenAIMessageRole.System, "You are a helpful assistant."),
            OpenAIMessage.CreateText(OpenAIMessageRole.User, "用一句話說明 mempalace.net 的用途。")
        ]
    });

Console.WriteLine(chat.ResponseText);
Console.WriteLine($"input={chat.UsageInput}, output={chat.UsageOutput}");
```

Structured JSON output:

```csharp
var result = await openAi.ChatAsync(
    new OpenAIChatRequest
    {
        Messages =
        [
            OpenAIMessage.CreateText(OpenAIMessageRole.User, "Return a task summary.")
        ],
        ResponseFormat = new OpenAIJsonSchemaResponseFormat
        {
            Name = "task_summary",
            Description = "A short task summary.",
            Strict = true,
            JsonSchema = """
            {
              "type": "object",
              "properties": {
                "title": { "type": "string" },
                "summary": { "type": "string" }
              },
              "required": ["title", "summary"],
              "additionalProperties": false
            }
            """
        }
    });
```

Tool calls:

```csharp
var response = await openAi.ChatAsync(
    new OpenAIChatRequest
    {
        Messages =
        [
            OpenAIMessage.CreateText(OpenAIMessageRole.User, "台北現在天氣如何？")
        ],
        Tools =
        [
            new OpenAIToolDefinition
            {
                Name = "get_weather",
                Description = "Get weather by city name.",
                ParametersJsonSchema = """
                {
                  "type": "object",
                  "properties": {
                    "city": { "type": "string" }
                  },
                  "required": ["city"],
                  "additionalProperties": false
                }
                """,
                ExecuteAsync = async (argumentsJson, cancellationToken) =>
                {
                    await Task.Yield();
                    return "台北目前多雲，約 24°C。";
                }
            }
        ]
    });
```

The wrapper executes one tool-use augmentation round, then disables tools for the follow-up model call to reduce repeated tool-call loops.

## Core Memory API

You can use `MempalaceClient` directly without chat orchestration:

```csharp
using Mempalace.Net.Models;
using Mempalace.Net.Services;

await mempalace.StoreConversationMemoryAsync(
    new StoreConversationMemoryRequest
    {
        UserId = "user-123",
        MemoryKind = MemoryKind.Semantic,
        Summary = "The user is building mempalace.net as a reusable .NET component.",
        Wing = "technology",
        Hall = "project",
        Room = "mempalace.net",
        Turns =
        [
            new ConversationTurn
            {
                Role = "user",
                Content = "我要把 mempalace.net 做成獨立 DLL。"
            }
        ]
    });

BuildContextResult context = await mempalace.BuildContextAsync(
    new BuildContextRequest
    {
        UserId = "user-123",
        CurrentQuery = "README 要怎麼寫？",
        MaxCharacters = 3000,
        MinScore = 0.65
    });

Console.WriteLine(context.Context);
```

## Memory Organization

Memories are organized by:

- `UserId`: required multi-user partition.
- `ConversationId`: optional thread/session grouping.
- `MemoryKind`: `episodic`, `semantic`, or `task`.
- `Wing`: broad domain, such as `life`, `work`, `technology`, or `general`.
- `Hall`: stable subtopic inside the wing.
- `Room`: specific ongoing project, issue, person, or thread.

The primary retrieval path is vector similarity. `wing`, `hall`, and `room` can be used as optional filters or model-generated organization hints, but callers do not need to know them before storing or retrieving memory when using `MemoryAwareChatClient`.

## Notes

- The current implementation targets `net10.0`.
- The vector store uses `Microsoft.SemanticKernel.Connectors.SqliteVec`.
- Embeddings are generated through OpenAI.NET with the configured embedding model.
- For short-term chat continuity, keep recent raw turns in your application and pass them through `RecentMessages`.
- For long-term memory, rely on summarized memories retrieved through `MaxContextCharacters` and `MinContextScore`.
