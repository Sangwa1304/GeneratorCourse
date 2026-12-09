using System.Text.Json;

namespace Jarvis.Host.Models;

public sealed class EvolutionPlan
{
    public string Intent { get; set; } = "";
    public string Explanation { get; set; } = "";
    public string Status { get; set; } = "";
    public int Chapter { get; set; }
    public int Segment { get; set; }
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
}

public sealed class GeneratedCapability
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string SourceCode { get; set; } = "";
    public string ProposalMarkdown { get; set; } = "";
    public Dictionary<string, string> SourceFiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class PlannedAction
{
    public string Capability { get; set; } = "";
    public JsonElement Input { get; set; }
}
