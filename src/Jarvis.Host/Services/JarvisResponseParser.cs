using System.Text.RegularExpressions;
using Jarvis.Host.Models;

namespace Jarvis.Host.Services;

public static class JarvisResponseParser
{
    public static EvolutionPlan Parse(string response)
    {
        if (string.IsNullOrWhiteSpace(response))
            throw Invalid("Le document Markdown est vide.");

        var markdown = response.Trim();
        if (!markdown.StartsWith("# @0 COURSE GENERATION RESPONSE", StringComparison.Ordinal))
            throw Invalid("L'en-tête '# @0 COURSE GENERATION RESPONSE :' est obligatoire.");

        var status = ReadMarkerSection(markdown, "@0.1")?.Trim();
        var chapterText = ReadMarkerSection(markdown, "@0.2")?.Trim();
        var segmentText = ReadMarkerSection(markdown, "@0.3")?.Trim();
        var title = ReadMarkerSection(markdown, "@0.4")?.Trim();
        var content = ReadMarkerSection(markdown, "@0.5")?.Trim();

        if (string.IsNullOrWhiteSpace(status))
            throw Invalid("La section '@0.1 Status' est obligatoire.");
        if (!int.TryParse(chapterText, out var chapter) || chapter < 0)
            throw Invalid("La section '@0.2 Chapter' doit être un entier positif ou nul.");
        if (!int.TryParse(segmentText, out var segment) || segment < 0)
            throw Invalid("La section '@0.3 Segment' doit être un entier positif ou nul.");
        if (string.IsNullOrWhiteSpace(title))
            throw Invalid("La section '@0.4 Title' est obligatoire.");
        if (string.IsNullOrWhiteSpace(content))
            throw Invalid("La section '@0.5 Content' ne peut pas être vide.");

        if (status.Equals("PLAN_READY", StringComparison.Ordinal))
        {
            if (chapter != 0 || segment != 0)
                throw Invalid("PLAN_READY doit utiliser Chapter=0 et Segment=0.");
        }
        else if (status is not ("CHAPTER_CONTINUES" or "CHAPTER_COMPLETE"))
        {
            throw Invalid($"Statut inconnu ou interdit : '{status}'.");
        }

        return new EvolutionPlan
        {
            Intent = "course_generation",
            Status = status,
            Chapter = chapter,
            Segment = segment,
            Title = title,
            Content = content,
            Explanation = content
        };
    }

    private static string? ReadMarkerSection(string document, string marker)
    {
        var markerLines = Regex.Matches(document,
            @"(?im)^[ \t]*(?:#+[ \t]*)?(?<marker>@0(?:\.\d+)*)(?:[ \t]+|:)[^\r\n]*(?:\r?\n|$)");

        for (var index = 0; index < markerLines.Count; index++)
        {
            var current = markerLines[index];
            if (!string.Equals(current.Groups["marker"].Value, marker, StringComparison.Ordinal))
                continue;

            var contentStart = current.Index + current.Length;
            var contentEnd = document.Length;
            var descendantPrefix = marker + ".";
            for (var nextIndex = index + 1; nextIndex < markerLines.Count; nextIndex++)
            {
                var nextMarker = markerLines[nextIndex].Groups["marker"].Value;
                if (nextMarker.StartsWith(descendantPrefix, StringComparison.Ordinal))
                    continue;
                contentEnd = markerLines[nextIndex].Index;
                break;
            }

            return document[contentStart..contentEnd].Trim();
        }

        return null;
    }

    private static LlmProviderException Invalid(string message) =>
        new("ResponseParser", message + " Aucune suite de génération n'a été déclenchée.", null);
}
