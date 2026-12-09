using System.Text;
using System.Text.RegularExpressions;
using Jarvis.Host.Services;
using Microsoft.Extensions.Configuration;

namespace Jarvis.Host;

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
        await using var llm = new LlmProviderManager(http, config);
        await llm.InitializeAsync();

        var memoryPath = config["Paths:MemoryDatabase"] ?? "data/memory/generator-course.db";
        await using var memory = new JarvisMemoryStore(memoryPath);
        await memory.InitializeAsync();

        var coursesRoot = Path.GetFullPath(config["Paths:Courses"] ?? "data/courses");
        Directory.CreateDirectory(coursesRoot);

        Console.WriteLine("GeneratorCourse — moteur ToolBaz réutilisant l'infrastructure Jarvis.");
        Console.WriteLine("Commandes : exit (quitter), key (changer de fournisseur).");

        while (true)
        {
            Console.Write("\nSujet du cours > ");
            var subject = Console.ReadLine()?.Trim();
            if (string.IsNullOrWhiteSpace(subject))
                continue;
            if (subject.Equals("exit", StringComparison.OrdinalIgnoreCase))
                break;
            if (subject.Equals("key", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Les clés temporaires sont gérées par le gestionnaire Jarvis existant.");
                continue;
            }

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
        LlmProviderManager llm,
        JarvisMemoryStore memory,
        CancellationToken ct)
    {
        var courseDirectory = Path.Combine(coursesRoot, CreateSlug(subject));
        Directory.CreateDirectory(courseDirectory);
        var planPath = Path.Combine(courseDirectory, "plan.md");
        var coursePath = Path.Combine(courseDirectory, "course.md");

        var context = await memory.BuildCompactContextAsync(subject, 4000, 8, 3, ct);
        var planPrompt = JarvisPromptBuilder.BuildPlanPrompt(subject, context);
        var planResult = await llm.CreatePlanAsync(planPrompt, Array.Empty<string>(), ct);
        var plan = planResult.Plan;
        if (plan.Status != "PLAN_READY")
            throw new InvalidOperationException($"Le fournisseur a retourné '{plan.Status}' au lieu de PLAN_READY.");

        await File.WriteAllTextAsync(planPath, plan.Content, new UTF8Encoding(false), ct);
        await memory.SaveConversationAsync("user", subject, ct);
        await memory.SaveConversationAsync("assistant", "Plan du cours généré : " + planPath, ct);
        Console.WriteLine($"\nPlan enregistré : {planPath}");
        Console.WriteLine("\n" + plan.Content);
        Console.Write("\nValider ce plan et démarrer la génération ? (oui/non) > ");
        if (!IsYes(Console.ReadLine()))
        {
            Console.WriteLine("Plan conservé. Génération des chapitres non démarrée.");
            return;
        }

        var chapters = Regex.Matches(plan.Content,
                @"(?im)^##\s+Chapitre\s+(\d+)\s*[—–:-]\s*(.+?)\s*$")
            .Select(match => new
            {
                Number = int.Parse(match.Groups[1].Value),
                Title = match.Groups[2].Value.Trim()
            })
            .OrderBy(chapter => chapter.Number)
            .ToArray();

        if (chapters.Length == 0)
            throw new InvalidOperationException("Aucun chapitre détecté. Le plan doit utiliser les titres '## Chapitre N — Titre'.");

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

                var chapterContext = await memory.BuildCompactContextAsync(
                    $"{subject} — chapitre {chapter.Number} — {chapter.Title}", 2500, 5, 2, ct);
                var prompt = JarvisPromptBuilder.BuildChapterPrompt(
                    subject, chapter.Number, chapter.Title, segment, accumulated.ToString(), chapterContext);

                var result = await llm.CreatePlanAsync(prompt, Array.Empty<string>(), ct);
                var response = result.Plan;

                if (response.Chapter != chapter.Number || response.Segment != segment)
                    throw new InvalidOperationException(
                        $"Séquence incohérente : attendu chapitre {chapter.Number}, segment {segment}; reçu chapitre {response.Chapter}, segment {response.Segment}.");
                if (response.Status is not ("CHAPTER_CONTINUES" or "CHAPTER_COMPLETE"))
                    throw new InvalidOperationException($"Statut inattendu pour le chapitre : {response.Status}.");

                if (accumulated.Length > 0)
                    accumulated.AppendLine().AppendLine();
                accumulated.Append(response.Content);

                var chapterMarkdown = $"## Chapitre {chapter.Number} — {chapter.Title}\n\n{accumulated}\n";
                await File.WriteAllTextAsync(
                    Path.Combine(courseDirectory, $"chapter-{chapter.Number:00}.md"),
                    chapterMarkdown,
                    new UTF8Encoding(false), ct);
                await File.AppendAllTextAsync(coursePath,
                    response.Content + "\n\n",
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
