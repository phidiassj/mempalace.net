using System.Text;
using Mempalace.Net.Models;

namespace Mempalace.Net.Services;

public sealed class LocationCanonicalizer(IMempalaceClient mempalaceClient, MempalaceOptions options) : ILocationCanonicalizer
{
    private const string General = "general";
    private readonly IMempalaceClient _mempalaceClient = mempalaceClient;
    private readonly MempalaceOptions _options = options;

    public async Task<LocationCanonicalizationResult> CanonicalizeAsync(
        LocationCanonicalizationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var catalog = await this._mempalaceClient.GetLocationCatalogAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        var aliases = this._options.LocationAliases ?? [];

        var wing = await this.ResolveLevelAsync(
            LocationLevel.Wing,
            request.Wing,
            catalog.Select(static x => (x.Wing, x.Count)).Where(static x => !string.IsNullOrWhiteSpace(x.Wing)),
            aliases,
            cancellationToken).ConfigureAwait(false);

        var hall = await this.ResolveLevelAsync(
            LocationLevel.Hall,
            request.Hall,
            catalog
                .Where(x => string.Equals(NormalizeKey(x.Wing), wing, StringComparison.Ordinal))
                .Select(static x => (x.Hall, x.Count))
                .Where(static x => !string.IsNullOrWhiteSpace(x.Hall)),
            aliases.Where(x => string.IsNullOrWhiteSpace(x.Wing) || string.Equals(NormalizeKey(x.Wing), wing, StringComparison.Ordinal)),
            cancellationToken).ConfigureAwait(false);

        var room = await this.ResolveLevelAsync(
            LocationLevel.Room,
            request.Room,
            catalog
                .Where(x =>
                    string.Equals(NormalizeKey(x.Wing), wing, StringComparison.Ordinal) &&
                    string.Equals(NormalizeKey(x.Hall), hall, StringComparison.Ordinal))
                .Select(static x => (x.Room, x.Count))
                .Where(static x => !string.IsNullOrWhiteSpace(x.Room)),
            aliases.Where(x =>
                (string.IsNullOrWhiteSpace(x.Wing) || string.Equals(NormalizeKey(x.Wing), wing, StringComparison.Ordinal)) &&
                (string.IsNullOrWhiteSpace(x.Hall) || string.Equals(NormalizeKey(x.Hall), hall, StringComparison.Ordinal))),
            cancellationToken).ConfigureAwait(false);

        return new LocationCanonicalizationResult
        {
            Wing = wing,
            Hall = hall,
            Room = room
        };
    }

    private async Task<string> ResolveLevelAsync(
        string level,
        string? proposedValue,
        IEnumerable<(string Value, int Count)> candidates,
        IEnumerable<LocationAliasEntry> aliases,
        CancellationToken cancellationToken)
    {
        var normalized = NormalizeKey(proposedValue);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return General;
        }

        var candidateGroups = candidates
            .GroupBy(x => NormalizeKey(x.Value), StringComparer.Ordinal)
            .Select(group => new Candidate(group.Key, group.First().Value, group.Sum(static x => x.Count)))
            .Where(static x => !string.IsNullOrWhiteSpace(x.NormalizedValue))
            .ToList();

        var exact = candidateGroups.FirstOrDefault(x => string.Equals(x.NormalizedValue, normalized, StringComparison.Ordinal));
        if (exact is not null)
        {
            return exact.CanonicalValue;
        }

        var aliasHit = aliases
            .Where(x => string.Equals(NormalizeKey(x.Level), level, StringComparison.Ordinal))
            .FirstOrDefault(x => string.Equals(NormalizeKey(x.Alias), normalized, StringComparison.Ordinal));
        if (aliasHit is not null)
        {
            return NormalizeKey(aliasHit.Canonical);
        }

        if (candidateGroups.Count == 0)
        {
            return normalized;
        }

        var scoredCandidates = await ScoreCandidatesAsync(normalized, candidateGroups, cancellationToken).ConfigureAwait(false);
        var top = scoredCandidates.FirstOrDefault();
        var second = scoredCandidates.Skip(1).FirstOrDefault();

        if (top is null)
        {
            return normalized;
        }

        var margin = second is null ? top.TotalScore : top.TotalScore - second.TotalScore;
        if (top.TotalScore < this._options.LocationSimilarityAcceptThreshold || margin < this._options.LocationSimilarityMarginThreshold)
        {
            return normalized;
        }

        return top.CanonicalValue;
    }

    private async Task<List<ScoredCandidate>> ScoreCandidatesAsync(
        string normalizedProposed,
        IReadOnlyList<Candidate> candidates,
        CancellationToken cancellationToken)
    {
        var proposedEmbedding = await this._mempalaceClient.CreateEmbeddingVectorAsync(normalizedProposed, cancellationToken).ConfigureAwait(false);
        var scored = new List<ScoredCandidate>(candidates.Count);

        foreach (var candidate in candidates)
        {
            var lexical = CalculateLexicalSimilarity(normalizedProposed, candidate.NormalizedValue);
            var semantic = 0d;

            if (proposedEmbedding.Count > 0)
            {
                var candidateEmbedding = await this._mempalaceClient.CreateEmbeddingVectorAsync(candidate.NormalizedValue, cancellationToken).ConfigureAwait(false);
                semantic = CalculateCosineSimilarity(proposedEmbedding, candidateEmbedding);
            }

            var usage = 1d - (1d / (candidate.Count + 1d));
            var total = (lexical * this._options.LocationLexicalWeight) +
                        (semantic * this._options.LocationSemanticWeight) +
                        (usage * this._options.LocationUsageWeight);

            scored.Add(new ScoredCandidate(candidate.NormalizedValue, candidate.CanonicalValue, candidate.Count, lexical, semantic, usage, total));
        }

        return scored
            .OrderByDescending(static x => x.TotalScore)
            .ThenByDescending(static x => x.Count)
            .ToList();
    }

    private static double CalculateLexicalSimilarity(string left, string right)
    {
        if (string.Equals(left, right, StringComparison.Ordinal))
        {
            return 1d;
        }

        var leftTokens = Tokenize(left);
        var rightTokens = Tokenize(right);
        var intersection = leftTokens.Intersect(rightTokens, StringComparer.Ordinal).Count();
        var union = leftTokens.Union(rightTokens, StringComparer.Ordinal).Count();
        var jaccard = union == 0 ? 0d : (double)intersection / union;

        var editDistance = ComputeLevenshtein(left, right);
        var maxLength = Math.Max(left.Length, right.Length);
        var editScore = maxLength == 0 ? 1d : 1d - ((double)editDistance / maxLength);

        return (jaccard * 0.55d) + (editScore * 0.45d);
    }

    private static double CalculateCosineSimilarity(IReadOnlyList<float> left, IReadOnlyList<float> right)
    {
        if (left.Count == 0 || right.Count == 0 || left.Count != right.Count)
        {
            return 0d;
        }

        double dot = 0;
        double leftNorm = 0;
        double rightNorm = 0;
        for (var i = 0; i < left.Count; i++)
        {
            dot += left[i] * right[i];
            leftNorm += left[i] * left[i];
            rightNorm += right[i] * right[i];
        }

        if (leftNorm <= 0 || rightNorm <= 0)
        {
            return 0d;
        }

        return dot / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm));
    }

    internal static string NormalizeKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var normalized = value.Trim().Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        var builder = new StringBuilder(normalized.Length);
        var lastWasDash = false;

        foreach (var ch in normalized)
        {
            if (char.IsLetterOrDigit(ch) || ch >= 0x4E00)
            {
                builder.Append(ch);
                lastWasDash = false;
                continue;
            }

            if (char.IsWhiteSpace(ch) || ch is '-' or '_' or '/' or '\\')
            {
                if (!lastWasDash && builder.Length > 0)
                {
                    builder.Append('-');
                    lastWasDash = true;
                }
            }
        }

        return builder.ToString().Trim('-');
    }

    private static string[] Tokenize(string value)
    {
        return value.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static int ComputeLevenshtein(string left, string right)
    {
        if (left.Length == 0)
        {
            return right.Length;
        }

        if (right.Length == 0)
        {
            return left.Length;
        }

        var previous = new int[right.Length + 1];
        var current = new int[right.Length + 1];

        for (var j = 0; j <= right.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
            {
                var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }

    private sealed record Candidate(string NormalizedValue, string CanonicalValue, int Count);

    private sealed record ScoredCandidate(
        string NormalizedValue,
        string CanonicalValue,
        int Count,
        double LexicalScore,
        double SemanticScore,
        double UsageScore,
        double TotalScore);
}
