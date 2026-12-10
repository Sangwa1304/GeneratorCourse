using System.Text.RegularExpressions;
using GeneratorCourse.Engine.Models;

namespace GeneratorCourse.Engine.Services;

public static partial class CourseResponseParser
{
    [GeneratedRegex(@"(?im)^[ \t]*(?:#{1,6}[ \t]+)?(?<marker>@(?:0(?:\.\d+)+|1(?!\.)))\b[^\r\n:]*:[ \t]*(?<inline>[^\r\n]*)(?:\r?\n|$)")]
    private static partial Regex TopMarkerRegex();

    [GeneratedRegex(@"(?im)^[ \t]*(?:#{1,6}[ \t]+)?@0(?:\.\d+)+\b")]
    private static partial Regex AnyAtZeroMarkerRegex();

    [GeneratedRegex(@"^[ \t]*(?:#{1,6}[ \t]+)?@1\.(?<chapter>\d+)(?:\.(?<sub>\d+))?(?:\.(?<part>\d+))?[ \t]+(?<title>.+?)[ \t]*:?[ \t]*$", RegexOptions.IgnoreCase)]
    private static partial Regex PlanEntryRegex();

    public static CourseGenerationResponse Parse(string response)
    {
        if (string.IsNullOrWhiteSpace(response)) throw Invalid("Le texte reçu est vide.");
        var text = NormalizeLineEndings(response.Trim());
        if (!AnyAtZeroMarkerRegex().IsMatch(text)) throw Invalid("Aucun marqueur '@0.x' détecté.");
        var sections = ExtractSections(text);
        if (!sections.TryGetValue("@0.1", out var rawStatus) || string.IsNullOrWhiteSpace(rawStatus))
            throw Invalid("Le marqueur '@0.1' (Status) est obligatoire.");
        var status = rawStatus.Trim().ToUpperInvariant();
        return status switch
        {
            "PLAN_READY" => ParsePlanResponse(sections),
            "SUBCHAPTER_CONTINUES" or "SUBCHAPTER_COMPLETE" => ParseSubChapterResponse(status, sections),
            _ => throw Invalid($"Statut inconnu ou interdit : '{status}'.")
        };
    }

    private static CourseGenerationResponse ParsePlanResponse(Dictionary<string, string> sections)
    {
        if (!sections.TryGetValue("@0.2", out var countText) ||
            !int.TryParse(countText.Trim(), out var expectedCount) || expectedCount <= 0)
            throw Invalid("'@0.2' (Chapters) doit contenir un entier positif.");
        if (!sections.TryGetValue("@0.3", out var about) || string.IsNullOrWhiteSpace(about))
            throw Invalid("'@0.3' (A propos) est obligatoire.");
        if (!sections.TryGetValue("@1", out var body) || string.IsNullOrWhiteSpace(body))
            throw Invalid("La section '@1 PLAN DU COURS' est obligatoire.");

        var chapters = ParsePlanChapters(body);
        if (chapters.Count != expectedCount)
            throw Invalid($"'@0.2' annonce {expectedCount} chapitre(s), {chapters.Count} trouvé(s).");
        for (var i = 0; i < chapters.Count; i++)
            if (chapters[i].Number != i + 1) throw Invalid($"Le chapitre {i + 1} est attendu.");
        return new CourseGenerationResponse
        {
            Status = "PLAN_READY", Chapter = expectedCount, Title = about.Trim(),
            Content = body.Trim(), Chapters = chapters
        };
    }

    private static CourseGenerationResponse ParseSubChapterResponse(string status, Dictionary<string, string> sections)
    {
        if (!sections.TryGetValue("@0.2", out var chapterText) ||
            !int.TryParse(chapterText.Trim(), out var chapter) || chapter <= 0)
            throw Invalid("'@0.2' (Chapter) doit être positif.");
        if (!sections.TryGetValue("@0.3", out var subChapter) || !Regex.IsMatch(subChapter.Trim(), @"^\d+\.\d+$"))
            throw Invalid("'@0.3' (SubChapter) doit être au format N.M.");
        if (!sections.TryGetValue("@0.4", out var segmentText) ||
            !int.TryParse(segmentText.Trim(), out var segment) || segment <= 0)
            throw Invalid("'@0.4' (Segment) doit être positif.");
        if (!sections.TryGetValue("@0.5", out var title) || string.IsNullOrWhiteSpace(title))
            throw Invalid("'@0.5' (Title) est obligatoire.");
        if (!sections.TryGetValue("@0.6", out var content) || string.IsNullOrWhiteSpace(content))
            throw Invalid("'@0.6' (Content) ne peut pas être vide.");
        return new CourseGenerationResponse
        {
            Status = status, Chapter = chapter, SubChapter = int.Parse(subChapter.Trim().Split('.')[1]),
            Segment = segment, Title = title.Trim(), Content = content.Trim()
        };
    }

    private static List<PlannedChapter> ParsePlanChapters(string body)
    {
        var lines = NormalizeLineEndings(body).Split('\n');
        var entries = new List<PlanEntry>();
        for (var i = 0; i < lines.Length; i++)
        {
            var match = PlanEntryRegex().Match(lines[i]);
            if (!match.Success) continue;
            var title = match.Groups["title"].Value.Trim().TrimEnd(':').Trim();
            if (title.Length >= 2 && title[0] == '(' && title[^1] == ')') title = title[1..^1].Trim();
            if (title.Length == 0) throw Invalid($"Titre vide ligne {i + 1}.");
            entries.Add(new PlanEntry(int.Parse(match.Groups["chapter"].Value),
                match.Groups["sub"].Success ? int.Parse(match.Groups["sub"].Value) : null,
                match.Groups["part"].Success ? int.Parse(match.Groups["part"].Value) : null, title, i));
        }
        if (entries.Count == 0) throw Invalid("Aucun marqueur de chapitre '@1.N' détecté.");

        var chapters = new List<PlannedChapter>();
        var cursor = 0;
        var expectedChapter = 1;
        while (cursor < entries.Count)
        {
            var ch = entries[cursor];
            if (ch.Sub is not null || ch.Part is not null) throw Invalid($"Chapitre parent manquant avant '{ch.Code}'.");
            if (ch.Chapter != expectedChapter++) throw Invalid("Numérotation des chapitres non séquentielle.");
            var chEnd = cursor + 1;
            while (chEnd < entries.Count && entries[chEnd].Sub is not null && entries[chEnd].Chapter == ch.Chapter) chEnd++;
            if (chEnd < entries.Count && entries[chEnd].Chapter == ch.Chapter) throw Invalid("Structure de chapitre invalide.");

            var subs = new List<PlannedSubChapter>();
            var subCursor = cursor + 1;
            var expectedSub = 1;
            while (subCursor < chEnd)
            {
                var sub = entries[subCursor];
                if (sub.Part is not null || sub.Sub != expectedSub++) throw Invalid($"Numérotation invalide du sous-chapitre '{sub.Code}'.");
                var subEnd = subCursor + 1;
                while (subEnd < chEnd && entries[subEnd].Sub == sub.Sub && entries[subEnd].Part is not null) subEnd++;
                var parts = new List<PlannedPart>();
                var partCursor = subCursor + 1;
                var expectedPart = 1;
                while (partCursor < subEnd)
                {
                    var part = entries[partCursor];
                    if (part.Part != expectedPart++) throw Invalid($"Numérotation invalide de la partie '{part.Code}'.");
                    var end = partCursor + 1 < subEnd ? entries[partCursor + 1].LineIndex : subEnd < chEnd ? entries[subEnd].LineIndex : chEnd < entries.Count ? entries[chEnd].LineIndex : lines.Length;
                    var detail = Read(lines, part.LineIndex + 1, end);
                    parts.Add(new PlannedPart(part.Code, part.Title, detail, detail));
                    partCursor++;
                }
                var subObjectiveEnd = subCursor + 1 < subEnd ? entries[subCursor + 1].LineIndex :
                    subEnd < chEnd ? entries[subEnd].LineIndex : chEnd < entries.Count ? entries[chEnd].LineIndex :
                    chEnd < entries.Count ? entries[chEnd].LineIndex : lines.Length;
                var subDetails = Read(lines, sub.LineIndex + 1, subObjectiveEnd);
                var prereq = ExtractLabeledValue(subDetails, "Prérequis");
                subs.Add(new PlannedSubChapter(sub.Code, sub.Title, subDetails, prereq, parts));
                subCursor = subEnd;
            }
            var chapterEndLine = chEnd < entries.Count ? entries[chEnd].LineIndex : lines.Length;
            var chapterObjectives = Read(lines, ch.LineIndex + 1,
                chEnd > cursor + 1 ? entries[cursor + 1].LineIndex : chapterEndLine);
            chapters.Add(new PlannedChapter(ch.Chapter, ch.Title, chapterObjectives, subs));
            cursor = chEnd;
        }
        return chapters;
    }

    private static string ExtractLabeledValue(string text, string label)
    {
        var match = Regex.Match(text, $@"(?im)^\s*{Regex.Escape(label)}\s*:\s*(.+)$");
        return match.Success ? match.Groups[1].Value.Trim() : "Non précisés";
    }

    private static string Read(string[] lines, int start, int end) =>
        string.Join("\n", lines.Skip(start).Take(Math.Max(0, end - start)).Select(x => x.Trim())).Trim();

    private sealed record PlanEntry(int Chapter, int? Sub, int? Part, string Title, int LineIndex)
    {
        public string Code => Part is not null ? $"1.{Chapter}.{Sub}.{Part}" :
            Sub is not null ? $"1.{Chapter}.{Sub}" : $"1.{Chapter}";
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
                (true, true) => $"{inline}\n{block}", (false, true) => block,
                (true, false) => inline, _ => string.Empty
            };
        }
        return result;
    }

    private static string NormalizeLineEndings(string value) => value.Replace("\r\n", "\n").Replace('\r', '\n');
    private static ContentProviderException Invalid(string message) =>
        new("ResponseParser", message + " Aucune suite de génération n'a été déclenchée.", null);
}
