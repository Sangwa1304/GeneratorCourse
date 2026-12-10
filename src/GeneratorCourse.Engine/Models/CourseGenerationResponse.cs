namespace GeneratorCourse.Engine.Models;

public sealed class CourseGenerationResponse
{
    public string Status { get; init; } = string.Empty;
    public int Chapter { get; init; }
    public int SubChapter { get; init; }
    public int Segment { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
    public IReadOnlyList<PlannedChapter> Chapters { get; init; } = [];
}

public sealed record CourseMetadata(string Subject, string TeachingLevel, string TargetAudience);

public sealed record PlannedChapter(
    int Number, string Title, string Objectives,
    IReadOnlyList<PlannedSubChapter> SubChapters);

public sealed record PlannedSubChapter(
    string Code, string Title, string Objectives, string Prerequisites,
    IReadOnlyList<PlannedPart> Parts);

public sealed record PlannedPart(
    string Code, string Title, string Objectives, string RequiredTopics);
