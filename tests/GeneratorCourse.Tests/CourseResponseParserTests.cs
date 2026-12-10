using GeneratorCourse.Engine.Services;
using Xunit;

namespace GeneratorCourse.Tests;

public sealed class CourseResponseParserTests
{
    [Fact]
    public void PlanReadyParsesBareTitlesAndObjectivesFromRawBrowserText()
    {
        var response = """
            @0 COURSE GENERATION RESPONSE :
            @0.1 Status :
            PLAN_READY

            @0.2 Chapters :
            2

            @0.3 A propos :
            Maîtriser les fondamentaux.

            @1 PLAN DU COURS :
            @1.1 Introduction et principes SOLID
            Objectif général : comprendre les principes.
            - Identifier les responsabilités.
            - Comprendre les dépendances.

            @1.1.1 Responsabilité unique
            Expliquer la séparation des responsabilités.
            - Définir une responsabilité.

            @1.1.2 Inversion des dépendances
            Comprendre l'inversion des dépendances.

            @1.2 Architecture en couches
            Comprendre la séparation en couches.

            @1.2.1 Couche Domaine
            Identifier les règles métier.
            """;

        var parsed = CourseResponseParser.Parse(response);

        Assert.Equal(2, parsed.Chapters.Count);
        Assert.Equal("Introduction et principes SOLID", parsed.Chapters[0].Title);
        Assert.Contains("Identifier les responsabilités", parsed.Chapters[0].Objectives);
        Assert.Equal(2, parsed.Chapters[0].SubChapters.Count);
        Assert.Equal("Responsabilité unique", parsed.Chapters[0].SubChapters[0].Title);
        Assert.Contains("séparation des responsabilités", parsed.Chapters[0].SubChapters[0].Objectives);
        Assert.Equal("Inversion des dépendances", parsed.Chapters[0].SubChapters[1].Title);
        Assert.Equal("Architecture en couches", parsed.Chapters[1].Title);
        Assert.Contains("séparation en couches", parsed.Chapters[1].Objectives);
        Assert.Single(parsed.Chapters[1].SubChapters);
    }

    [Fact]
    public void ChapterWithoutSubChaptersIsAccepted()
    {
        var response = """
            @0.1 Status :
            PLAN_READY
            @0.2 Chapters :
            1
            @0.3 A propos :
            But du cours.
            @1 PLAN DU COURS :
            @1.1 Introduction
            Objectif du chapitre.
            """;

        var parsed = CourseResponseParser.Parse(response);
        Assert.Single(parsed.Chapters);
        Assert.Empty(parsed.Chapters[0].SubChapters);
        Assert.Equal("Objectif du chapitre.", parsed.Chapters[0].Objectives);
    }

    [Fact]
    public void PlanWithMarkdownHeadingsParsesChapterAndSubChapterMarkers()
    {
        var response = """
            ## @0.1 Status :
            PLAN_READY

            ## @0.2 Chapters :
            1

            ## @0.3 A propos :
            But du cours.

            # @1 PLAN DU COURS :
            ## @1.1 Introduction
            Objectif du chapitre.

            ### @1.1.1 Fondamentaux
            Objectif du sous-chapitre.
            """;

        var parsed = CourseResponseParser.Parse(response);

        Assert.Single(parsed.Chapters);
        Assert.Equal("Introduction", parsed.Chapters[0].Title);
        Assert.Single(parsed.Chapters[0].SubChapters);
        Assert.Equal("Fondamentaux", parsed.Chapters[0].SubChapters[0].Title);
    }

    [Fact]
    public void PlanWithMismatchedChapterCountIsRejected()
    {
        var response = """
            @0.1 Status :
            PLAN_READY
            @0.2 Chapters :
            2
            @0.3 A propos :
            But du cours.
            @1 PLAN DU COURS :
            @1.1 Un seul chapitre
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
            Introduction
            @0.5 Content :
            Contenu du segment.
            """;
        var parsed = CourseResponseParser.Parse(response);
        Assert.Equal(status, parsed.Status);
        Assert.Equal(1, parsed.Chapter);
        Assert.Equal(2, parsed.Segment);
        Assert.Equal("Introduction", parsed.Title);
        Assert.Equal("Contenu du segment.", parsed.Content);
    }

    [Fact]
    public void PlanPromptRemainsUnchangedAndHasNoContext()
    {
        var prompt = CoursePromptBuilder.BuildPlanPrompt("Programmation asynchrone en C#");
        Assert.Contains("SUJET : \"Programmation asynchrone en C#\"", prompt);
        Assert.Contains("## @0.2 Chapters :", prompt);
        Assert.Contains("## @0.3 A propos :", prompt);
        Assert.Contains("# @1 PLAN DU COURS :", prompt);
        Assert.DoesNotContain("CONTEXTE", prompt);
    }
}
