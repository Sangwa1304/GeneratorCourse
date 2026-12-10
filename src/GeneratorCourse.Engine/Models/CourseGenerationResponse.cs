namespace GeneratorCourse.Engine.Models;

public sealed class CourseGenerationResponse
{
    public string Status { get; init; } = string.Empty;
    public int Chapter { get; init; }
    public int Segment { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Content { get; init; } = string.Empty;
    public IReadOnlyList<PlannedChapter> Chapters { get; init; } = [];
}

public sealed record PlannedChapter(
    int Number,
    string Title,
    string Objectives,
    IReadOnlyList<PlannedSubChapter> SubChapters);

public sealed record PlannedSubChapter(
    string Code,
    string Title,
    string Objectives);
