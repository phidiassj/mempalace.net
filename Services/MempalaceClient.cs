using System.Linq.Expressions;
using Microsoft.Extensions.VectorData;
using Microsoft.SemanticKernel.Connectors.SqliteVec;
using Mempalace.Net.Models;

namespace Mempalace.Net.Services;

public sealed class MempalaceClient : IMempalaceClient, IDisposable
{
    private const string GeneralLocation = "general";
    private readonly MempalaceOptions _options;
    private readonly OpenAIEmbeddingProvider _embeddingProvider;
    private readonly SqliteVectorStore _vectorStore;
    private readonly VectorStoreCollection<string, MemoryRecord> _collection;
    private readonly SemaphoreSlim _initializationLock = new(1, 1);
    private bool _isInitialized;

    public MempalaceClient(MempalaceOptions options)
    {
        this._options = options ?? throw new ArgumentNullException(nameof(options));
        this._options.Validate();

        var databasePath = this._options.ResolveDatabasePath();
        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        this._embeddingProvider = new OpenAIEmbeddingProvider(this._options);
        this._vectorStore = new SqliteVectorStore($"Data Source={databasePath}");
        this._collection = this._vectorStore.GetCollection<string, MemoryRecord>(
            this._options.CollectionName,
            MemoryRecord.BuildDefinition(this._options.EmbeddingDimensions));
    }

    public async Task EnsureCreatedAsync(CancellationToken cancellationToken = default)
    {
        if (this._isInitialized)
        {
            return;
        }

        await this._initializationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (this._isInitialized)
            {
                return;
            }

            await this._collection.EnsureCollectionExistsAsync(cancellationToken).ConfigureAwait(false);
            this._isInitialized = true;
        }
        finally
        {
            this._initializationLock.Release();
        }
    }

    public async Task<string> StoreConversationMemoryAsync(StoreConversationMemoryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.UserId))
        {
            throw new ArgumentException("UserId is required.", nameof(request));
        }

        if (request.Turns.Count == 0)
        {
            throw new ArgumentException("At least one conversation turn is required.", nameof(request));
        }

        await this.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);

        var content = BuildContent(request.Turns, request.Summary);
        var embedding = await this._embeddingProvider.GenerateAsync(content, request.UserId, cancellationToken).ConfigureAwait(false);
        var location = await this.ResolveLocationAsync(request, embedding, cancellationToken).ConfigureAwait(false);
        var record = new MemoryRecord
        {
            Id = Guid.NewGuid().ToString("N"),
            UserId = request.UserId.Trim(),
            ConversationId = request.ConversationId?.Trim() ?? string.Empty,
            MemoryKind = NormalizeValue(request.MemoryKind, MemoryKind.Episodic),
            Title = request.Title?.Trim() ?? BuildDefaultTitle(request.Turns),
            Content = content,
            Wing = location.Wing,
            Hall = location.Hall,
            Room = location.Room,
            Tags = string.Join('|', request.Tags.Where(static x => !string.IsNullOrWhiteSpace(x)).Select(static x => x.Trim())),
            CreatedAt = DateTimeOffset.UtcNow,
            Embedding = embedding
        };

        await this._collection.UpsertAsync(record, cancellationToken).ConfigureAwait(false);
        return record.Id;
    }

    public async Task<IReadOnlyList<MemorySearchResult>> SearchMemoriesAsync(SearchMemoriesRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.UserId))
        {
            throw new ArgumentException("UserId is required.", nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.Query))
        {
            throw new ArgumentException("Query is required.", nameof(request));
        }

        await this.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);

        var embedding = await this._embeddingProvider.GenerateAsync(request.Query, request.UserId, cancellationToken).ConfigureAwait(false);
        return await this.SearchMemoriesByEmbeddingAsync(request, embedding, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LocationCatalogItem>> GetLocationCatalogAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new ArgumentException("UserId is required.", nameof(userId));
        }

        await this.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
        var normalizedUserId = userId.Trim();

        var records = new List<MemoryRecord>();
        await foreach (var record in this._collection.GetAsync(
                           x => x.UserId == normalizedUserId,
                           1000,
                           options: null,
                           cancellationToken).ConfigureAwait(false))
        {
            records.Add(record);
        }

        return records
            .GroupBy(
                x => new
                {
                    Wing = DefaultIfMissing(x.Wing),
                    Hall = DefaultIfMissing(x.Hall),
                    Room = DefaultIfMissing(x.Room)
                })
            .Select(group => new LocationCatalogItem
            {
                Wing = group.Key.Wing,
                Hall = group.Key.Hall,
                Room = group.Key.Room,
                Count = group.Count()
            })
            .OrderByDescending(static x => x.Count)
            .ToList();
    }

    public async Task<IReadOnlyList<float>> CreateEmbeddingVectorAsync(string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<float>();
        }

        var embedding = await this._embeddingProvider.GenerateAsync(text, endUserId: null, cancellationToken).ConfigureAwait(false);
        return embedding.ToArray();
    }

    public Task<BuildContextResult> BuildContextAsync(string userId, string currentQuery, CancellationToken cancellationToken = default)
    {
        return this.BuildContextAsync(new BuildContextRequest
        {
            UserId = userId,
            CurrentQuery = currentQuery
        }, cancellationToken);
    }

    public Task<BuildContextResult> BuildContextAsync(string userId, string currentQuery, int maxCharacters, CancellationToken cancellationToken = default)
    {
        return this.BuildContextAsync(new BuildContextRequest
        {
            UserId = userId,
            CurrentQuery = currentQuery,
            MaxCharacters = maxCharacters
        }, cancellationToken);
    }

    public Task<BuildContextResult> BuildContextAsync(
        string userId,
        string currentQuery,
        DateTimeOffset? createdAfter,
        DateTimeOffset? createdBefore,
        int? maxCharacters = null,
        string? wing = null,
        string? hall = null,
        string? room = null,
        CancellationToken cancellationToken = default)
    {
        return this.BuildContextAsync(new BuildContextRequest
        {
            UserId = userId,
            CurrentQuery = currentQuery,
            CreatedAfter = createdAfter,
            CreatedBefore = createdBefore,
            MaxCharacters = maxCharacters,
            Wing = wing,
            Hall = hall,
            Room = room
        }, cancellationToken);
    }

    public async Task<BuildContextResult> BuildContextAsync(BuildContextRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.UserId))
        {
            throw new ArgumentException("UserId is required.", nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.CurrentQuery))
        {
            throw new ArgumentException("CurrentQuery is required.", nameof(request));
        }

        if (request.MaxCharacters is <= 0)
        {
            throw new ArgumentException("MaxCharacters must be greater than zero when provided.", nameof(request));
        }

        var searchRequest = new SearchMemoriesRequest
        {
            UserId = request.UserId,
            Query = request.CurrentQuery,
            ConversationId = request.ConversationId,
            MemoryKind = request.MemoryKind,
            Wing = request.Wing,
            Hall = request.Hall,
            Room = request.Room,
            TopK = ResolveCandidateCount(request),
            MinScore = request.MinScore
        };

        var candidates = await this.SearchMemoriesAsync(searchRequest, cancellationToken).ConfigureAwait(false);
        var filtered = candidates
            .Where(x => searchRequest.MinScore is null || (x.Score ?? double.MinValue) >= searchRequest.MinScore.Value)
            .Where(x => request.CreatedAfter is null || x.CreatedAt >= request.CreatedAfter.Value)
            .Where(x => request.CreatedBefore is null || x.CreatedAt <= request.CreatedBefore.Value)
            .OrderByDescending(x => x.Score ?? double.MinValue)
            .ThenByDescending(x => x.CreatedAt)
            .ToList();

        return BuildContextResult(filtered, request.MaxCharacters);
    }

    public void Dispose()
    {
        this._initializationLock.Dispose();
        this._collection.Dispose();
        this._vectorStore.Dispose();
    }

    private static string BuildContent(IReadOnlyCollection<ConversationTurn> turns, string? summary)
    {
        var lines = new List<string>();

        if (!string.IsNullOrWhiteSpace(summary))
        {
            lines.Add($"Summary: {summary.Trim()}");
        }

        foreach (var turn in turns)
        {
            if (string.IsNullOrWhiteSpace(turn.Content))
            {
                continue;
            }

            var role = string.IsNullOrWhiteSpace(turn.Role) ? "unknown" : turn.Role.Trim();
            lines.Add($"{role}: {turn.Content.Trim()}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string BuildDefaultTitle(IReadOnlyCollection<ConversationTurn> turns)
    {
        var firstUserTurn = turns.FirstOrDefault(static x => string.Equals(x.Role, "user", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(x.Content));
        var seed = firstUserTurn?.Content ?? turns.FirstOrDefault(static x => !string.IsNullOrWhiteSpace(x.Content))?.Content ?? "Conversation memory";
        return seed.Length <= 80 ? seed : seed[..80];
    }

    private static Expression<Func<MemoryRecord, bool>> BuildFilter(SearchMemoriesRequest request)
    {
        var record = Expression.Parameter(typeof(MemoryRecord), "record");
        Expression body = Expression.Equal(
            Expression.Property(record, nameof(MemoryRecord.UserId)),
            Expression.Constant(request.UserId.Trim()));

        body = AndEquals(body, record, nameof(MemoryRecord.ConversationId), request.ConversationId);
        body = AndEquals(body, record, nameof(MemoryRecord.MemoryKind), request.MemoryKind);
        body = AndEquals(body, record, nameof(MemoryRecord.Wing), request.Wing);
        body = AndEquals(body, record, nameof(MemoryRecord.Hall), request.Hall);
        body = AndEquals(body, record, nameof(MemoryRecord.Room), request.Room);

        return Expression.Lambda<Func<MemoryRecord, bool>>(body, record);
    }

    private static Expression AndEquals(Expression body, ParameterExpression parameter, string propertyName, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return body;
        }

        var normalized = value.Trim();
        var property = Expression.Property(parameter, propertyName);
        var equals = Expression.Equal(property, Expression.Constant(normalized));
        return Expression.AndAlso(body, equals);
    }

    private static IReadOnlyList<string> ParseTags(string serializedTags)
    {
        return serializedTags
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToArray();
    }

    private static string NormalizeValue(string? value, string fallback = "")
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }

    private static string? EmptyToNull(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private async Task<IReadOnlyList<MemorySearchResult>> SearchMemoriesByEmbeddingAsync(
        SearchMemoriesRequest request,
        ReadOnlyMemory<float> embedding,
        CancellationToken cancellationToken)
    {
        var options = new VectorSearchOptions<MemoryRecord>
        {
            Filter = BuildFilter(request)
        };

        var results = new List<MemorySearchResult>();
        await foreach (var result in this._collection.SearchAsync(embedding, request.TopK ?? this._options.DefaultTopK, options, cancellationToken).ConfigureAwait(false))
        {
            results.Add(new MemorySearchResult
            {
                Id = result.Record.Id,
                UserId = result.Record.UserId,
                ConversationId = string.IsNullOrWhiteSpace(result.Record.ConversationId) ? null : result.Record.ConversationId,
                MemoryKind = result.Record.MemoryKind,
                Title = result.Record.Title,
                Content = result.Record.Content,
                Wing = EmptyToNull(result.Record.Wing),
                Hall = EmptyToNull(result.Record.Hall),
                Room = EmptyToNull(result.Record.Room),
                Tags = ParseTags(result.Record.Tags),
                CreatedAt = result.Record.CreatedAt,
                Score = result.Score
            });
        }

        return results;
    }

    private async Task<(string Wing, string Hall, string Room)> ResolveLocationAsync(
        StoreConversationMemoryRequest request,
        ReadOnlyMemory<float> embedding,
        CancellationToken cancellationToken)
    {
        var explicitWing = NormalizeValue(request.Wing);
        var explicitHall = NormalizeValue(request.Hall);
        var explicitRoom = NormalizeValue(request.Room);

        if (!string.IsNullOrWhiteSpace(explicitWing) &&
            !string.IsNullOrWhiteSpace(explicitHall) &&
            !string.IsNullOrWhiteSpace(explicitRoom))
        {
            return (explicitWing, explicitHall, explicitRoom);
        }

        var similarMemories = await this.SearchMemoriesByEmbeddingAsync(
            new SearchMemoriesRequest
            {
                UserId = request.UserId,
                Query = "location-inference",
                ConversationId = request.ConversationId,
                MemoryKind = request.MemoryKind,
                Wing = string.IsNullOrWhiteSpace(explicitWing) ? null : explicitWing,
                Hall = string.IsNullOrWhiteSpace(explicitHall) ? null : explicitHall,
                Room = string.IsNullOrWhiteSpace(explicitRoom) ? null : explicitRoom,
                TopK = 8
            },
            embedding,
            cancellationToken).ConfigureAwait(false);

        if (similarMemories.Count == 0)
        {
            return (
                DefaultIfMissing(explicitWing),
                DefaultIfMissing(explicitHall),
                DefaultIfMissing(explicitRoom));
        }

        var resolvedWing = !string.IsNullOrWhiteSpace(explicitWing)
            ? explicitWing
            : VoteLocation(similarMemories, static x => x.Wing);

        var resolvedHall = !string.IsNullOrWhiteSpace(explicitHall)
            ? explicitHall
            : VoteLocation(
                similarMemories.Where(x => string.Equals(DefaultIfMissing(x.Wing), resolvedWing, StringComparison.Ordinal)).ToList(),
                static x => x.Hall);

        var resolvedRoom = !string.IsNullOrWhiteSpace(explicitRoom)
            ? explicitRoom
            : VoteLocation(
                similarMemories.Where(x =>
                    string.Equals(DefaultIfMissing(x.Wing), resolvedWing, StringComparison.Ordinal) &&
                    string.Equals(DefaultIfMissing(x.Hall), resolvedHall, StringComparison.Ordinal)).ToList(),
                static x => x.Room);

        return (
            DefaultIfMissing(resolvedWing),
            DefaultIfMissing(resolvedHall),
            DefaultIfMissing(resolvedRoom));
    }

    private static string VoteLocation(IReadOnlyList<MemorySearchResult> memories, Func<MemorySearchResult, string?> selector)
    {
        if (memories.Count == 0)
        {
            return GeneralLocation;
        }

        var winner = memories
            .Select(memory => new
            {
                Value = DefaultIfMissing(selector(memory)),
                Weight = Math.Max(memory.Score ?? 0d, 0.0001d)
            })
            .GroupBy(x => x.Value, StringComparer.Ordinal)
            .Select(group => new
            {
                Value = group.Key,
                Weight = group.Sum(x => x.Weight),
                Count = group.Count()
            })
            .OrderByDescending(x => x.Weight)
            .ThenByDescending(x => x.Count)
            .FirstOrDefault();

        return winner?.Value ?? GeneralLocation;
    }

    private static string DefaultIfMissing(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? GeneralLocation : value.Trim();
    }

    private static int ResolveCandidateCount(BuildContextRequest request)
    {
        if (request.CandidateCount is > 0)
        {
            return request.CandidateCount.Value;
        }

        return request.MaxCharacters is > 0 ? 20 : 10;
    }

    private static BuildContextResult BuildContextResult(IReadOnlyList<MemorySearchResult> memories, int? maxCharacters)
    {
        var selectedMemories = new List<MemorySearchResult>();
        var snippets = new List<string>();
        var totalCharacters = 0;
        var truncated = false;

        foreach (var memory in memories)
        {
            var snippet = FormatContextSnippet(memory);
            if (maxCharacters is > 0 && selectedMemories.Count > 0 && totalCharacters + snippet.Length > maxCharacters.Value)
            {
                truncated = true;
                break;
            }

            if (maxCharacters is > 0 && selectedMemories.Count == 0 && snippet.Length > maxCharacters.Value)
            {
                snippet = snippet[..maxCharacters.Value];
                truncated = true;
            }

            selectedMemories.Add(memory);
            snippets.Add(snippet);
            totalCharacters += snippet.Length;
        }

        return new BuildContextResult
        {
            Context = string.Join(Environment.NewLine + Environment.NewLine, snippets),
            TotalCharacters = totalCharacters,
            IsTruncated = truncated,
            Memories = selectedMemories
        };
    }

    private static string FormatContextSnippet(MemorySearchResult memory)
    {
        var headerParts = new List<string> { $"[{memory.MemoryKind}]" };

        if (!string.IsNullOrWhiteSpace(memory.Wing))
        {
            headerParts.Add($"Wing={memory.Wing}");
        }

        if (!string.IsNullOrWhiteSpace(memory.Hall))
        {
            headerParts.Add($"Hall={memory.Hall}");
        }

        if (!string.IsNullOrWhiteSpace(memory.Room))
        {
            headerParts.Add($"Room={memory.Room}");
        }

        headerParts.Add($"At={memory.CreatedAt:O}");

        return string.Join(" ", headerParts) + Environment.NewLine + memory.Content.Trim();
    }
}
