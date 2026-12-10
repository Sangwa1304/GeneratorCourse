using System.Text;
using System.Text.RegularExpressions;
using GeneratorCourse.Engine.Services;
using Microsoft.Extensions.Configuration;

namespace GeneratorCourse.Engine;

internal static class Program
{
    private static async Task Main()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("GeneratorCourse nécessite Windows.");
            return;
        }

        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.example.json", optional: true)
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
        await using var llm = new ContentProviderManager(http, config);
        await llm.InitializeAsync();

        var memoryPath = config["Paths:MemoryDatabase"] ?? "data/memory/generator-course.db";
        await using var memory = new CourseMemoryStore(memoryPath);
        await memory.InitializeAsync();

        var coursesRoot = Path.GetFullPath(config["Paths:Courses"] ?? "data/courses");
        Directory.CreateDirectory(coursesRoot);

        Console.WriteLine("GeneratorCourse — moteur de génération de contenus.");
        Console.WriteLine("Commandes : exit (quitter).");

        while (true)
        {
            Console.Write("\nSujet du cours > ");
            var subject = Console.ReadLine()?.Trim();
            if (string.IsNullOrWhiteSpace(subject))
                continue;
            if (subject.Equals("exit", StringComparison.OrdinalIgnoreCase))
                break;

            try
            {
                await GenerateCourseAsync(subject, coursesRoot, llm, memory, CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("Génération annulée.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erreur : {ex.Message}");
            }
        }
    }

    private static async Task GenerateCourseAsync(
        string subject,
        string coursesRoot,
        ContentProviderManager llm,
        CourseMemoryStore memory,
        CancellationToken ct)
    {
        var courseDirectory = Path.Combine(coursesRoot, CreateSlug(subject));
        Directory.CreateDirectory(courseDirectory);
        var planPath = Path.Combine(courseDirectory, "plan.md");
        var coursePath = Path.Combine(courseDirectory, "course.md");

        var planPrompt = CoursePromptBuilder.BuildPlanPrompt(subject);
        var planResult = await llm.GenerateAsync(planPrompt, ct);
        var plan = planResult.Response;
        if (plan.Status != "PLAN_READY")
            throw new InvalidOperationException($"Le fournisseur a retourné '{plan.Status}' au lieu de PLAN_READY.");

        await File.WriteAllTextAsync(planPath, plan.Content, new UTF8Encoding(false), ct);
        await memory.SaveConversationAsync("user", subject, ct);
        await memory.SaveConversationAsync("assistant", "Plan du cours généré : " + planPath, ct);
        Console.WriteLine($"\nPlan enregistré : {planPath}");
        if (!string.IsNullOrWhiteSpace(plan.Title))
            Console.WriteLine($"\nÀ propos : {plan.Title}");
        Console.WriteLine("\n" + plan.Content);
        Console.Write("\nValider ce plan et démarrer la génération ? (oui/non) > ");
        if (!IsYes(Console.ReadLine()))
        {
            Console.WriteLine("Plan conservé. Génération des chapitres non démarrée.");
            return;
        }

        var chapters = plan.Chapters.Count > 0
            ? plan.Chapters
                .Select(ch => new { ch.Number, ch.Title })
                .OrderBy(ch => ch.Number)
                .ToArray()
            : Regex.Matches(plan.Content,
                    @"(?im)^##\s+Chapitre\s+(\d+)\s*[—–:-]\s*(.+?)\s*$")
                .Cast<Match>()
                .Select(match => new
                {
                    Number = int.Parse(match.Groups[1].Value),
                    Title = match.Groups[2].Value.Trim()
                })
                .OrderBy(chapter => chapter.Number)
                .ToArray();

        if (chapters.Length == 0)
            throw new InvalidOperationException("Aucun chapitre détecté. Le plan doit utiliser les titres '## @1.1 Chapitre(...)' ou '## Chapitre N — Titre'.");

        await File.WriteAllTextAsync(coursePath,
            $"# {subject}\n\n## Plan validé\n\n{plan.Content}\n\n---\n\n",
            new UTF8Encoding(false), ct);

        foreach (var chapter in chapters)
        {
            Console.WriteLine($"\n=== Chapitre {chapter.Number} : {chapter.Title} ===");
            var accumulated = new StringBuilder();
            var segment = 1;
            var complete = false;

            while (!complete)
            {
                if (segment > 30)
                    throw new InvalidOperationException($"Limite de 30 segments atteinte pour le chapitre {chapter.Number}.");

                var context = await memory.BuildCompactContextAsync($"{subject} {chapter.Title}", 4000, 8, ct);
                var prompt = CoursePromptBuilder.BuildChapterPrompt(
                    subject, chapter.Number, chapter.Title, plan.Content, segment, accumulated.ToString(), context);

                var result = await llm.GenerateAsync(prompt, ct);
                var response = result.Response;

                if (response.Chapter != chapter.Number || response.Segment != segment)
                    throw new InvalidOperationException(
                        $"Séquence incohérente : attendu chapitre {chapter.Number}, segment {segment}; reçu chapitre {response.Chapter}, segment {response.Segment}.");
                if (response.Status is not ("CHAPTER_CONTINUES" or "CHAPTER_COMPLETE"))
                    throw new InvalidOperationException($"Statut inattendu pour le chapitre : {response.Status}.");

                if (accumulated.Length > 0)
                    accumulated.AppendLine().AppendLine();
                accumulated.Append(response.Content);

                var chapterMarkdown = $"# Chapitre {chapter.Number} — {chapter.Title}\n\n{accumulated}\n";
                await File.WriteAllTextAsync(
                    Path.Combine(courseDirectory, $"chapter-{chapter.Number:00}.md"),
                    chapterMarkdown,
                    new UTF8Encoding(false), ct);
                var chapterHeading = segment == 1
                    ? $"## Chapitre {chapter.Number} — {chapter.Title}\n\n"
                    : string.Empty;
                await File.AppendAllTextAsync(coursePath,
                    chapterHeading + response.Content + "\n\n",
                    new UTF8Encoding(false), ct);
                await memory.SaveConversationAsync("assistant",
                    $"Chapitre {chapter.Number}, segment {segment} : {response.Status}", ct);

                Console.WriteLine($"Segment {segment} sauvegardé — {response.Status}.");
                complete = response.Status == "CHAPTER_COMPLETE";
                segment++;
            }
        }

        await File.AppendAllTextAsync(coursePath, "\n---\n\n# Fin du cours\n", new UTF8Encoding(false), ct);
        Console.WriteLine($"\nCours assemblé : {coursePath}");
    }

    private static bool IsYes(string? value) =>
        value?.Trim().Equals("oui", StringComparison.OrdinalIgnoreCase) == true ||
        value?.Trim().Equals("o", StringComparison.OrdinalIgnoreCase) == true ||
        value?.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase) == true;

    private static string CreateSlug(string value)
    {
        var normalized = Regex.Replace(value.Trim().ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
        if (string.IsNullOrWhiteSpace(normalized))
            normalized = "course";
        return normalized.Length > 60 ? normalized[..60].Trim('-') : normalized;
    }
}