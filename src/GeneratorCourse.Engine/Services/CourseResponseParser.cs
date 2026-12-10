using System.Text.RegularExpressions;
using GeneratorCourse.Engine.Models;

namespace GeneratorCourse.Engine.Services;

public static partial class CourseResponseParser
{
    [GeneratedRegex(@"(?im)^[ \t]*(?:#{1,6}[ \t]+)?(?<marker>@(?:0(?:\.\d+)+|1(?!\.)))\b[^\r\n:]*:[ \t]*(?<inline>[^\r\n]*)(?:\r?\n|$)")]
    private static partial Regex TopMarkerRegex();

    [GeneratedRegex(@"(?im)^[ \t]*(?:#{1,6}[ \t]+)?@0(?:\.\d+)+\b")]
    private static partial Regex AnyAtZeroMarkerRegex();

    // Le navigateur renvoie du texte brut : les marqueurs @1.N et @1.N.M
    // sont les seules informations structurelles nécessaires.
    [GeneratedRegex(@"^[ \t]*(?:#{1,6}[ \t]+)?@1\.(?<chapter>\d+)(?:\.(?<sub>\d+))?[ \t]+(?<title>.+?)[ \t]*:?[ \t]*$", RegexOptions.IgnoreCase)]
    private static partial Regex PlanEntryRegex();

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
        if (!sections.TryGetValue("@0.2", out var countText)
            || !int.TryParse(countText.Trim(), out var expectedCount)
            || expectedCount <= 0)
            throw Invalid("Le marqueur '@0.2' (Chapters) doit contenir un entier strictement positif.");

        if (!sections.TryGetValue("@0.3", out var about) || string.IsNullOrWhiteSpace(about))
            throw Invalid("Le marqueur '@0.3' (A propos) est obligatoire pour un plan.");
        if (!sections.TryGetValue("@1", out var body) || string.IsNullOrWhiteSpace(body))
            throw Invalid("La section '@1 PLAN DU COURS' est obligatoire pour un plan.");

        var chapters = ParsePlanChapters(body);
        if (chapters.Count != expectedCount)
            throw Invalid($"Incohérence du plan : '@0.2' annonce {expectedCount} chapitre(s), mais {chapters.Count} ont été trouvés.");

        for (var i = 0; i < chapters.Count; i++)
            if (chapters[i].Number != i + 1)
                throw Invalid($"Numérotation des chapitres invalide : le chapitre {i + 1} est attendu.");

        return new CourseGenerationResponse
        {
            Status = "PLAN_READY",
            Chapter = expectedCount,
            Segment = 0,
            Title = about.Trim(),
            Content = body.Trim(),
            Chapters = chapters
        };
    }

    private static CourseGenerationResponse ParseChapterResponse(string status, Dictionary<string, string> sections)
    {
        if (!sections.TryGetValue("@0.2", out var chapterText)
            || !int.TryParse(chapterText.Trim(), out var chapter) || chapter <= 0)
            throw Invalid("Le marqueur '@0.2' (Chapter) doit être un entier strictement positif.");
        if (!sections.TryGetValue("@0.3", out var segmentText)
            || !int.TryParse(segmentText.Trim(), out var segment) || segment <= 0)
            throw Invalid("Le marqueur '@0.3' (Segment) doit être un entier strictement positif.");
        if (!sections.TryGetValue("@0.4", out var title) || string.IsNullOrWhiteSpace(title))
            throw Invalid("Le marqueur '@0.4' (Title) est obligatoire.");
        if (!sections.TryGetValue("@0.5", out var content) || string.IsNullOrWhiteSpace(content))
            throw Invalid("Le marqueur '@0.5' (Content) ne peut pas être vide.");

        return new CourseGenerationResponse
        {
            Status = status, Chapter = chapter, Segment = segment,
            Title = title.Trim(), Content = content.Trim()
        };
    }

    private static List<PlannedChapter> ParsePlanChapters(string planBody)
    {
        var lines = NormalizeLineEndings(planBody).Split('\n');
        var entries = new List<PlanEntry>();

        for (var i = 0; i < lines.Length; i++)
        {
            var match = PlanEntryRegex().Match(lines[i]);
            if (!match.Success)
                continue;

            var title = match.Groups["title"].Value.Trim();
            if (title.EndsWith(':'))
                title = title[..^1].Trim();
            if (title.Length >= 2 && title[0] == '(' && title[^1] == ')')
                title = title[1..^1].Trim();
            if (string.IsNullOrWhiteSpace(title))
                throw Invalid($"Titre vide pour le marqueur de plan à la ligne {i + 1}.");

            entries.Add(new PlanEntry(
                int.Parse(match.Groups["chapter"].Value),
                match.Groups["sub"].Success ? int.Parse(match.Groups["sub"].Value) : null,
                title, i));
        }

        if (entries.Count == 0)
            throw Invalid("Aucun marqueur de chapitre '@1.N' détecté dans le plan.");

        var chapters = new List<PlannedChapter>();
        var chapterNumbers = new HashSet<int>();
        for (var index = 0; index < entries.Count;)
        {
            var chapterEntry = entries[index];
            if (chapterEntry.SubNumber is not null)
                throw Invalid($"Le sous-chapitre '{chapterEntry.Code}' apparaît sans chapitre parent.");
            if (!chapterNumbers.Add(chapterEntry.ChapterNumber))
                throw Invalid($"Le chapitre {chapterEntry.ChapterNumber} est déclaré plusieurs fois.");

            var nextChapterIndex = index + 1;
            while (nextChapterIndex < entries.Count && entries[nextChapterIndex].SubNumber is not null)
            {
                if (entries[nextChapterIndex].ChapterNumber != chapterEntry.ChapterNumber)
                    throw Invalid($"Le sous-chapitre '{entries[nextChapterIndex].Code}' n'appartient pas au chapitre courant.");
                nextChapterIndex++;
            }

            var chapterObjectivesEnd = index + 1 < nextChapterIndex
                ? entries[index + 1].LineIndex
                : nextChapterIndex < entries.Count ? entries[nextChapterIndex].LineIndex : lines.Length;
            var chapterObjectives = ReadObjectives(lines, chapterEntry.LineIndex + 1, chapterObjectivesEnd);
            var subChapters = new List<PlannedSubChapter>();
            var expectedSubNumber = 1;
            for (var subIndex = index + 1; subIndex < nextChapterIndex; subIndex++)
            {
                var sub = entries[subIndex];
                if (sub.SubNumber != expectedSubNumber)
                    throw Invalid($"Numérotation invalide des sous-chapitres du chapitre {chapterEntry.ChapterNumber} : {expectedSubNumber} attendu.");
                var end = subIndex + 1 < nextChapterIndex
                    ? entries[subIndex + 1].LineIndex
                    : nextChapterIndex < entries.Count ? entries[nextChapterIndex].LineIndex : lines.Length;
                var objectives = ReadObjectives(lines, sub.LineIndex + 1, end);
                subChapters.Add(new PlannedSubChapter(sub.Code, sub.Title, objectives));
                expectedSubNumber++;
            }

            chapters.Add(new PlannedChapter(chapterEntry.ChapterNumber, chapterEntry.Title,
                chapterObjectives, subChapters));
            index = nextChapterIndex;
        }

        return chapters;
    }

    private static string ReadObjectives(string[] lines, int start, int end)
    {
        var content = lines.Skip(start).Take(end - start).Select(line => line.Trim());
        return string.Join("\n", content).Trim();
    }

    private sealed record PlanEntry(int ChapterNumber, int? SubNumber, string Title, int LineIndex)
    {
        public string Code => SubNumber is null
            ? $"1.{ChapterNumber}"
            : $"1.{ChapterNumber}.{SubNumber}";
    }

    private static Dictionary<string, string> ExtractSections(string text)
    {
        var matches = TopMarkerRegex().Matches(text);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < matches.Count; i++)
        {
            var current = matches[i];
            var marker = current.Groups["marker"].Value.Trim();
            var inline = current.Groups["inline"].Value.Trim();
            var start = current.Index + current.Length;
            var end = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
            var block = text[start..end].Trim();
            result[marker] = (!string.IsNullOrWhiteSpace(inline), !string.IsNullOrWhiteSpace(block)) switch
            {
                (true, true) => $"{inline}\n{block}",
                (false, true) => block,
                (true, false) => inline,
                _ => string.Empty
            };
        }
        return result;
    }

    private static string NormalizeLineEndings(string value) =>
        value.Replace("\r\n", "\n").Replace('\r', '\n');

    private static ContentProviderException Invalid(string message) =>
        new("ResponseParser", message + " Aucune suite de génération n'a été déclenchée.", null);
}