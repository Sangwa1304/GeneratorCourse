using System.Text.RegularExpressions;
using GeneratorCourse.Engine.Models;

namespace GeneratorCourse.Engine.Services;

public static partial class CourseResponseParser
{
    // Capture "@0.1 ...", "@0.2 ...", "@0.3 ...", "@0.4 ...", "@0.5 ..." et "@1 ..." en début de ligne, sans "#"
    [GeneratedRegex(@"(?im)^[ \t]*(?<marker>@(?:0(?:\.\d+)+|1))\b[^\r\n:]*:[ \t]*(?<inline>[^\r\n]*)(?:\r?\n|$)")]
    private static partial Regex TopMarkerRegex();

    [GeneratedRegex(@"(?im)^[ \t]*@0(?:\.\d+)+\b")]
    private static partial Regex AnyAtZeroMarkerRegex();

    // Capture "@1.1 Chapitre(Nom du chapitre)" ou "@1.1 Chapitre 1 — Nom"
    [GeneratedRegex(@"(?im)^[ \t]*@1\.(?<num>\d+)\s+Chapitre\s*(?:\((?<paren>[^)]+)\)|[-—:]?\s*(?<plain>[^\r\n:]+))\s*:?\s*$")]
    private static partial Regex ChapterLineRegex();

    // Capture "@1.1.1 Sous-Chapitre(Nom du sous-chapitre)" ou "@1.1.1 Sous-Chapitre : Nom"
    [GeneratedRegex(@"(?im)^[ \t]*@(?<code>1\.\d+\.\d+)\s+Sous-?Chapitre\s*(?:\((?<paren>[^)]+)\)|[-—:]?\s*(?<plain>[^\r\n:]+))\s*:?\s*$")]
    private static partial Regex SubChapterLineRegex();

    public static CourseGenerationResponse Parse(string response)
    {
        if (string.IsNullOrWhiteSpace(response))
            throw Invalid("Le texte reçu est vide.");

        var text = NormalizeLineEndings(response.Trim());

        if (!AnyAtZeroMarkerRegex().IsMatch(text))
            throw Invalid("Aucun marqueur '@0.x' détecté dans la réponse.");

        var sections = ExtractSections(text);

        if (!sections.TryGetValue("@0.1", out var rawStatus) || string.IsNullOrWhiteSpace(rawStatus))
            throw Invalid("Le marqueur '@0.1' (Status) est obligatoire.");

        var status = rawStatus.Trim();

        if (status.Equals("PLAN_READY", StringComparison.OrdinalIgnoreCase))
            return ParsePlanResponse(sections);

        if (status.Equals("CHAPTER_CONTINUES", StringComparison.OrdinalIgnoreCase))
            return ParseChapterResponse("CHAPTER_CONTINUES", sections);

        if (status.Equals("CHAPTER_COMPLETE", StringComparison.OrdinalIgnoreCase))
            return ParseChapterResponse("CHAPTER_COMPLETE", sections);

        throw Invalid($"Statut inconnu ou interdit : '{status}'.");
    }

    private static CourseGenerationResponse ParsePlanResponse(Dictionary<string, string> sections)
    {
        if (!sections.TryGetValue("@0.2", out var chaptersCountText)
            || !int.TryParse(chaptersCountText.Trim(), out var expectedChapterCount)
            || expectedChapterCount <= 0)
        {
            throw Invalid("Le marqueur '@0.2' (Chapters) doit contenir un entier strictement positif.");
        }

        if (!sections.TryGetValue("@0.3", out var aboutText) || string.IsNullOrWhiteSpace(aboutText))
            throw Invalid("Le marqueur '@0.3' (A propos) est obligatoire pour un plan.");

        if (!sections.TryGetValue("@1", out var planBody) || string.IsNullOrWhiteSpace(planBody))
            throw Invalid("La section '@1 PLAN DU COURS' est obligatoire pour un plan.");

        var chapters = ParsePlanChapters(planBody);

        if (chapters.Count == 0)
            throw Invalid("Aucun chapitre '@1.X Chapitre(...)' détecté dans '@1 PLAN DU COURS'.");

        if (chapters.Count != expectedChapterCount)
            throw Invalid($"Incohérence du plan : '@0.2' annonce {expectedChapterCount} chapitre(s), mais {chapters.Count} ont été trouvés.");

        return new CourseGenerationResponse
        {
            Status = "PLAN_READY",
            Chapter = expectedChapterCount,
            Segment = 0,
            Title = aboutText.Trim(),
            Content = planBody.Trim(),
            Chapters = chapters
        };
    }

    private static CourseGenerationResponse ParseChapterResponse(string normalizedStatus, Dictionary<string, string> sections)
    {
        if (!sections.TryGetValue("@0.2", out var chapterText)
            || !int.TryParse(chapterText.Trim(), out var chapter)
            || chapter <= 0)
        {
            throw Invalid("Le marqueur '@0.2' (Chapter) doit être un entier strictement positif.");
        }

        if (!sections.TryGetValue("@0.3", out var segmentText)
            || !int.TryParse(segmentText.Trim(), out var segment)
            || segment <= 0)
        {
            throw Invalid("Le marqueur '@0.3' (Segment) doit être un entier strictement positif.");
        }

        if (!sections.TryGetValue("@0.4", out var title) || string.IsNullOrWhiteSpace(title))
            throw Invalid("Le marqueur '@0.4' (Title) est obligatoire.");

        if (!sections.TryGetValue("@0.5", out var content) || string.IsNullOrWhiteSpace(content))
            throw Invalid("Le marqueur '@0.5' (Content) ne peut pas être vide.");

        return new CourseGenerationResponse
        {
            Status = normalizedStatus,
            Chapter = chapter,
            Segment = segment,
            Title = title.Trim(),
            Content = content.Trim()
        };
    }

    private static List<PlannedChapter> ParsePlanChapters(string planBody)
    {
        var chapters = new List<PlannedChapter>();
        var currentChapterNumber = 0;
        string? currentChapterTitle = null;
        var currentSubChapters = new List<PlannedSubChapter>();

        using var reader = new StringReader(planBody);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
                continue;

            var chapterMatch = ChapterLineRegex().Match(trimmed);
            if (chapterMatch.Success)
            {
                if (currentChapterTitle is not null)
                {
                    chapters.Add(new PlannedChapter(
                        currentChapterNumber,
                        currentChapterTitle,
                        [.. currentSubChapters]));
                    currentSubChapters.Clear();
                }

                currentChapterNumber = int.Parse(chapterMatch.Groups["num"].Value);
                currentChapterTitle = ExtractMatchedName(chapterMatch);
                continue;
            }

            var subMatch = SubChapterLineRegex().Match(trimmed);
            if (subMatch.Success && currentChapterTitle is not null)
            {
                var code = subMatch.Groups["code"].Value;
                var subTitle = ExtractMatchedName(subMatch);
                currentSubChapters.Add(new PlannedSubChapter(code, subTitle));
            }
        }

        if (currentChapterTitle is not null)
        {
            chapters.Add(new PlannedChapter(
                currentChapterNumber,
                currentChapterTitle,
                [.. currentSubChapters]));
        }

        return chapters;
    }

    private static string ExtractMatchedName(Match match)
    {
        var paren = match.Groups["paren"].Value.Trim();
        if (!string.IsNullOrWhiteSpace(paren))
            return paren;

        return match.Groups["plain"].Value.Trim();
    }

    private static Dictionary<string, string> ExtractSections(string text)
    {
        var matches = TopMarkerRegex().Matches(text);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < matches.Count; i++)
        {
            var current = matches[i];
            var marker = current.Groups["marker"].Value.Trim();
            var inlineValue = current.Groups["inline"].Value.Trim();

            var bodyStart = current.Index + current.Length;
            var bodyEnd = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
            var blockValue = text[bodyStart..bodyEnd].Trim();

            var combined = (!string.IsNullOrWhiteSpace(inlineValue), !string.IsNullOrWhiteSpace(blockValue)) switch
            {
                (true, true) => $"{inlineValue}\n{blockValue}",
                (false, true) => blockValue,
                (true, false) => inlineValue,
                _ => string.Empty
            };

            result[marker] = combined;
        }

        return result;
    }

    private static string NormalizeLineEndings(string value) =>
        value.Replace("\r\n", "\n").Replace('\r', '\n');

    private static ContentProviderException Invalid(string message) =>
        new("ResponseParser", message + " Aucune suite de génération n'a été déclenchée.", null);
}