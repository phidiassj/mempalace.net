namespace Mempalace.Net.Models;

public sealed class BuildContextResult
{
    public string Context { get; set; } = string.Empty;

    public int TotalCharacters { get; set; }

    public bool IsTruncated { get; set; }

    public IReadOnlyList<MemorySearchResult> Memories { get; set; } = Array.Empty<MemorySearchResult>();
}
