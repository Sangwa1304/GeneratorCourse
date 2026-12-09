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
