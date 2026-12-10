using GeneratorCourse.Engine.Services;
using Xunit;

namespace GeneratorCourse.Tests;

public sealed class CourseResponseParserTests
{
    [Fact]
    public void PlanReadyResponseIsParsed()
    {
        var response = """
            # @0 COURSE GENERATION RESPONSE :
            ## @0.1 Status :
            PLAN_READY

            ## @0.2 Chapter :
            0

            ## @0.3 Segment :
            0

            ## @0.4 Title :
            Plan du cours

            ## @0.5 Content :
            # Plan
            ## Chapitre 1 — Introduction
            Objectifs.
            """;

        var parsed = CourseResponseParser.Parse(response);

        Assert.Equal("PLAN_READY", parsed.Status);
        Assert.Equal(0, parsed.Chapter);
        Assert.Equal(0, parsed.Segment);
        Assert.Contains("Chapitre 1", parsed.Content);
    }

    [Theory]
    [InlineData("CHAPTER_CONTINUES")]
    [InlineData("CHAPTER_COMPLETE")]
    public void ChapterStatusAndSequenceAreParsed(string status)
    {
        var response = $$"""
            # @0 COURSE GENERATION RESPONSE :
            ## @0.1 Status :
            {{status}}

            ## @0.2 Chapter :
            2

            ## @0.3 Segment :
            3

            ## @0.4 Title :
            Architecture

            ## @0.5 Content :
            Contenu du segment.
            """;

        var parsed = CourseResponseParser.Parse(response);

        Assert.Equal(status, parsed.Status);
        Assert.Equal(2, parsed.Chapter);
        Assert.Equal(3, parsed.Segment);
        Assert.Equal("Contenu du segment.", parsed.Content);
    }

    [Fact]
    public void FirstChapterSegmentDoesNotReceivePreviousChapterContent()
    {
        var prompt = CoursePromptBuilder.BuildChapterPrompt(
            "Sujet", 2, "Chapitre suivant", "## Chapitre 1 — Précédent\n## Chapitre 2 — Suivant",
            1, string.Empty);

        Assert.Contains("PLAN VALIDÉ À RESPECTER", prompt);
        Assert.Contains("Sujet global : Sujet", prompt);
        Assert.DoesNotContain("Texte déjà écrit du chapitre précédent.", prompt);
        Assert.DoesNotContain("CONTEXTE DE SESSION", prompt);
    }

    [Fact]
    public void ContinuationReceivesOnlyAccumulatedContentOfCurrentChapter()
    {
        var prompt = CoursePromptBuilder.BuildChapterPrompt(
            "Sujet", 2, "Chapitre courant", "Plan validé",
            2, "Contenu déjà rédigé du chapitre courant.");

        Assert.Contains("Contenu déjà rédigé du chapitre courant.", prompt);
        Assert.DoesNotContain("CONTEXTE DE SESSION", prompt);
    }

    [Fact]
    public void UnknownStatusIsRejected()
    {
        var response = """
            # @0 COURSE GENERATION RESPONSE :
            ## @0.1 Status :
            MAYBE_DONE

            ## @0.2 Chapter :
            1

            ## @0.3 Segment :
            1

            ## @0.4 Title :
            Chapitre

            ## @0.5 Content :
            Contenu.
            """;

        Assert.Throws<ContentProviderException>(() => CourseResponseParser.Parse(response));
    }
}
