namespace GeneratorCourse.Engine.Models;

public sealed class CourseGenerationResponse
{
    public string Status { get; init; } = string.Empty;

    // Pour PLAN_READY : nombre total de chapitres (@0.2 Chapters).
    // Pour CHAPTER_CONTINUES / CHAPTER_COMPLETE : numéro du chapitre courant (@0.2 Chapter).
    public int Chapter { get; init; }

    // Pour PLAN_READY : 0.
    // Pour CHAPTER_CONTINUES / CHAPTER_COMPLETE : numéro du segment courant (@0.3 Segment).
    public int Segment { get; init; }

    // Pour PLAN_READY : contenu de "@0.3 A propos".
    // Pour CHAPTER_CONTINUES / CHAPTER_COMPLETE : titre du chapitre (@0.4 Title).
    public string Title { get; init; } = string.Empty;

    // Pour PLAN_READY : contenu de "@1 PLAN DU COURS".
    // Pour CHAPTER_CONTINUES / CHAPTER_COMPLETE : contenu du segment (@0.5 Content).
    public string Content { get; init; } = string.Empty;

    public IReadOnlyList<PlannedChapter> Chapters { get; init; } = [];
}

public sealed record PlannedChapter(
    int Number,
    string Title,
    IReadOnlyList<PlannedSubChapter> SubChapters);

public sealed record PlannedSubChapter(
    string Code,
    string Title);