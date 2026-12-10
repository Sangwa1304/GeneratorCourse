using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GeneratorCourse.Engine.Models;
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
            if (string.IsNullOrWhiteSpace(subject)) continue;
            if (subject.Equals("exit", StringComparison.OrdinalIgnoreCase)) break;

            Console.Write("Niveau d'enseignement (ex. Licence 1, Master 2, Doctorat, Formation professionnelle) > ");
            var level = Console.ReadLine()?.Trim();
            if (string.IsNullOrWhiteSpace(level))
            {
                Console.WriteLine("Le niveau doit être renseigné avant la conception du plan.");
                continue;
            }

            Console.Write("Public cible (Entrée = Étudiants) > ");
            var audience = Console.ReadLine()?.Trim();
            if (string.IsNullOrWhiteSpace(audience)) audience = "Étudiants";

            try { await GenerateCourseAsync(subject, level, audience, coursesRoot, llm, memory, CancellationToken.None); }
            catch (OperationCanceledException) { Console.WriteLine("Génération annulée."); }
            catch (Exception ex) { Console.WriteLine($"Erreur : {ex.Message}"); }
        }
    }

    private static async Task GenerateCourseAsync(string subject, string teachingLevel, string targetAudience,
        string coursesRoot, ContentProviderManager llm, CourseMemoryStore memory, CancellationToken ct)
    {
        var courseDirectory = Path.Combine(coursesRoot, CreateSlug(subject + "-" + teachingLevel));
        Directory.CreateDirectory(courseDirectory);
        var planPath = Path.Combine(courseDirectory, "plan.md");
        var coursePath = Path.Combine(courseDirectory, "course.md");
        var metadata = new CourseMetadata(subject, teachingLevel, targetAudience);
        await File.WriteAllTextAsync(Path.Combine(courseDirectory, "metadata.json"),
            JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true }),
            new UTF8Encoding(false), ct);

        var plan = (await llm.GenerateAsync(
            CoursePromptBuilder.BuildPlanPrompt(subject, teachingLevel, targetAudience), ct)).Response;
        if (plan.Status != "PLAN_READY")
            throw new InvalidOperationException($"Le fournisseur a retourné '{plan.Status}' au lieu de PLAN_READY.");
        if (plan.Chapters.Any(ch => ch.SubChapters.Count == 0 || ch.SubChapters.Any(sub => sub.Parts.Count == 0)))
            throw new InvalidOperationException("Le plan doit contenir au moins un sous-chapitre et une partie par sous-chapitre.");

        await File.WriteAllTextAsync(planPath, plan.Content, new UTF8Encoding(false), ct);
        await memory.SaveConversationAsync("user", $"Sujet : {subject} | Niveau : {teachingLevel} | Public : {targetAudience}", ct);
        await memory.SaveConversationAsync("assistant", "Plan pédagogique généré : " + planPath, ct);
        Console.WriteLine($"\nPlan enregistré : {planPath}\n{plan.Content}");
        Console.Write("\nValider ce plan et démarrer la génération ? (oui/non) > ");
        if (!IsYes(Console.ReadLine()))
        {
            Console.WriteLine("Plan conservé. Génération non démarrée.");
            return;
        }

        await File.WriteAllTextAsync(coursePath,
            $"# {subject}\n\n**Niveau :** {teachingLevel}  \n**Public :** {targetAudience}\n\n## Plan validé\n\n{plan.Content}\n\n---\n\n",
            new UTF8Encoding(false), ct);

        foreach (var chapter in plan.Chapters.OrderBy(x => x.Number))
        {
            Console.WriteLine($"\n=== Chapitre {chapter.Number} : {chapter.Title} ===");
            var chapterBuilder = new StringBuilder($"# Chapitre {chapter.Number} — {chapter.Title}\n\n");
            foreach (var sub in chapter.SubChapters)
            {
                Console.WriteLine($"\n--- Sous-chapitre {sub.Code} : {sub.Title} ---");
                var accumulated = new StringBuilder();
                var segment = 1;
                var complete = false;
                while (!complete)
                {
                    if (segment > 30)
                        throw new InvalidOperationException($"Limite de 30 segments atteinte pour le sous-chapitre {sub.Code}.");
                    var prompt = CoursePromptBuilder.BuildSubChapterPrompt(
                        subject, teachingLevel, targetAudience, chapter, sub,
                        accumulated.ToString(), segment, segment > 1);
                    var response = (await llm.GenerateAsync(prompt, ct)).Response;
                    if (response.Chapter != chapter.Number ||
                        response.SubChapter != int.Parse(sub.Code.Split('.')[2]) ||
                        response.Segment != segment)
                        throw new InvalidOperationException(
                            $"Séquence incohérente pour {sub.Code}, segment {segment} : réponse chapitre {response.Chapter}, sous-chapitre {response.SubChapter}, segment {response.Segment}.");
                    if (response.Status is not ("SUBCHAPTER_CONTINUES" or "SUBCHAPTER_COMPLETE"))
                        throw new InvalidOperationException($"Statut inattendu : {response.Status}.");

                    if (accumulated.Length > 0) accumulated.AppendLine().AppendLine();
                    accumulated.Append(response.Content);
                    var subMarkdown = $"## {sub.Code} — {sub.Title}\n\n{accumulated}\n";
                    var subDirectory = Path.Combine(courseDirectory, "subchapters", $"chapter-{chapter.Number:00}");
                    Directory.CreateDirectory(subDirectory);
                    await File.WriteAllTextAsync(Path.Combine(subDirectory, $"subchapter-{int.Parse(sub.Code.Split('.')[2]):00}.md"),
                        subMarkdown, new UTF8Encoding(false), ct);
                    chapterBuilder.Append(segment == 1 ? $"\n{subMarkdown}" : $"\n{response.Content}\n");
                    await File.WriteAllTextAsync(Path.Combine(courseDirectory, $"chapter-{chapter.Number:00}.md"),
                        chapterBuilder.ToString(), new UTF8Encoding(false), ct);
                    await File.AppendAllTextAsync(coursePath,
                        segment == 1 ? $"## {sub.Code} — {sub.Title}\n\n{response.Content}\n\n" : response.Content + "\n\n",
                        new UTF8Encoding(false), ct);
                    await memory.SaveConversationAsync("assistant",
                        $"Sous-chapitre {sub.Code}, segment {segment} : {response.Status}", ct);
                    Console.WriteLine($"Segment {segment} sauvegardé — {response.Status}.");
                    complete = response.Status == "SUBCHAPTER_COMPLETE";
                    segment++;
                }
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
        if (string.IsNullOrWhiteSpace(normalized)) normalized = "course";
        return normalized.Length > 60 ? normalized[..60].Trim('-') : normalized;
    }
}
