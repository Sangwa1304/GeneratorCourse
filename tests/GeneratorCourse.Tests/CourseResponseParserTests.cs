using GeneratorCourse.Engine.Services;
using Xunit;

namespace GeneratorCourse.Tests;

public sealed class CourseResponseParserTests
{
    [Fact]
    public void PlanReadyRawBrowserOutputWithoutHashesIsParsed()
    {
        var response = """
            @0 COURSE GENERATION RESPONSE :
            @0.1 Status :
            PLAN_READY

            @0.2 Chapters :
            2

            @0.3 A propos :
            Maîtriser les fondamentaux de l'architecture logicielle en C#.

            @1 PLAN DU COURS :
            @1.1 Chapitre(Introduction et principes SOLID):
            @1.1.1 Sous-Chapitre(Responsabilité unique)
            @1.1.2 Sous-Chapitre(Inversion des dépendances)

            @1.2 Chapitre(Architecture en couches):
            @1.2.1 Sous-Chapitre(Couche Domaine)
            """;

        var parsed = CourseResponseParser.Parse(response);

        Assert.Equal("PLAN_READY", parsed.Status);
        Assert.Equal(2, parsed.Chapter);
        Assert.Equal(0, parsed.Segment);
        Assert.Equal("Maîtriser les fondamentaux de l'architecture logicielle en C#.", parsed.Title);
        Assert.Equal(2, parsed.Chapters.Count);

        Assert.Equal("Introduction et principes SOLID", parsed.Chapters[0].Title);
        Assert.Equal(2, parsed.Chapters[0].SubChapters.Count);
        Assert.Equal("1.1.1", parsed.Chapters[0].SubChapters[0].Code);
        Assert.Equal("Responsabilité unique", parsed.Chapters[0].SubChapters[0].Title);

        Assert.Equal("Architecture en couches", parsed.Chapters[1].Title);
        Assert.Single(parsed.Chapters[1].SubChapters);
    }

    [Fact]
    public void PlanReadyWithMismatchedChapterCountIsRejected()
    {
        var response = """
            @0.1 Status :
            PLAN_READY

            @0.2 Chapters :
            3

            @0.3 A propos :
            But du cours.

            @1 PLAN DU COURS :
            @1.1 Chapitre(Un seul chapitre):
            @1.1.1 Sous-Chapitre(Intro)
            """;

        Assert.Throws<ContentProviderException>(() => CourseResponseParser.Parse(response));
    }

    [Theory]
    [InlineData("CHAPTER_CONTINUES")]
    [InlineData("CHAPTER_COMPLETE")]
    public void ChapterSegmentWithoutHashesIsParsed(string status)
    {
        var response = $$"""
            @0.1 Status :
            {{status}}

            @0.2 Chapter :
            1

            @0.3 Segment :
            2

            @0.4 Title :
            Introduction et principes SOLID

            @0.5 Content :
            Contenu détaillé du sous-chapitre 1.1.2.
            """;

        var parsed = CourseResponseParser.Parse(response);

        Assert.Equal(status, parsed.Status);
        Assert.Equal(1, parsed.Chapter);
        Assert.Equal(2, parsed.Segment);
        Assert.Equal("Introduction et principes SOLID", parsed.Title);
        Assert.Equal("Contenu détaillé du sous-chapitre 1.1.2.", parsed.Content);
    }

    [Fact]
    public void PlanPromptDoesNotContainContext()
    {
        var prompt = CoursePromptBuilder.BuildPlanPrompt("Programmation asynchrone en C#");

        Assert.Contains("SUJET : \"Programmation asynchrone en C#\"", prompt);
        Assert.Contains("## @0.2 Chapters :", prompt);
        Assert.Contains("## @0.3 A propos :", prompt);
        Assert.Contains("# @1 PLAN DU COURS :", prompt);
        Assert.DoesNotContain("CONTEXTE", prompt);
    }

    [Fact]
    public void ChapterPromptIncludesContextAndAccumulatedContent()
    {
        var prompt = CoursePromptBuilder.BuildChapterPrompt(
            "C# Avancé",
            1,
            "Introduction",
            "@1.1 Chapitre(Introduction):",
            2,
            "Texte du segment 1.",
            "Résumé mémoire des échanges précédents.");

        Assert.Contains("CONTEXTE ET MÉMOIRE DU COURS :", prompt);
        Assert.Contains("Résumé mémoire des échanges précédents.", prompt);
        Assert.Contains("Texte du segment 1.", prompt);
    }
}