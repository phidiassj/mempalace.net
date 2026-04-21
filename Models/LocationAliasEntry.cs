namespace Mempalace.Net.Models;

public sealed class LocationAliasEntry
{
    public string Level { get; set; } = LocationLevel.Room;

    public string Alias { get; set; } = string.Empty;

    public string Canonical { get; set; } = string.Empty;

    public string? Wing { get; set; }

    public string? Hall { get; set; }
}
