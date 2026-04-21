namespace Mempalace.Net.OpenAI.Models;

public sealed class StructuredMemoryPayload
{
    public bool ShouldStore { get; set; }

    public string Kind { get; set; } = global::Mempalace.Net.Models.MemoryKind.Episodic;

    public string Summary { get; set; } = string.Empty;

    public string Wing { get; set; } = "general";

    public string Hall { get; set; } = "general";

    public string Room { get; set; } = "general";
}
