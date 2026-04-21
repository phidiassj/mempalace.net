namespace Mempalace.Net.Models;

public sealed class LocationCanonicalizationRequest
{
    public string UserId { get; set; } = string.Empty;

    public string? Wing { get; set; }

    public string? Hall { get; set; }

    public string? Room { get; set; }
}
