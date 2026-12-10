using GeneratorCourse.Engine.Models;
using GeneratorCourse.Engine.Services;
using Xunit;

namespace GeneratorCourse.Tests;

public sealed class CourseResponseParserTests
{
    [Fact]
    public void PlanParsesChaptersSubchaptersAndPartsFromRawBrowserText()
    {
        var raw = """
            @0.1 Status :
            PLAN_READY
            @0.2 Chapters :
            1
            @0.3 A propos :
            Maîtriser les fondements et la pratique.
            @1 PLAN DU COURS :
            @1.1 Programmation orientée objet
            Comprendre les principes de conception.
            @1.1.1 Comprendre les classes
            Objectifs : Définir et construire des classes.
            Prérequis : Variables et méthodes.
            Responsabilité : Enseigner la structure et le rôle des classes.
            @1.1.1.1 Définition et rôle
            Objectif : Comprendre l'abstraction.
            Notions obligatoires : classe, instance, état, comportement.
            Activités : Exemple commenté.
            @1.1.1.2 Structure syntaxique
            Objectif : Déclarer une classe.
            Notions obligatoires : champs, propriétés, méthodes, constructeur.
            Activités : Exercice de programmation.
            @1.1.2 Instanciation
            Objectifs : Créer et utiliser des objets.
            Prérequis : Comprendre les classes.
            Responsabilité : Cycle de vie des instances.
            @1.1.2.1 Création des objets
            Notions obligatoires : new, constructeur, référence.
            """;

        var parsed = CourseResponseParser.Parse(raw);
        Assert.Single(parsed.Chapters);
        Assert.Equal("Programmation orientée objet", parsed.Chapters[0].Title);
        Assert.Equal(2, parsed.Chapters[0].SubChapters.Count);
        var sub = parsed.Chapters[0].SubChapters[0];
        Assert.Equal("1.1.1", sub.Code);
        Assert.Contains("Variables et méthodes", sub.Prerequisites);
        Assert.Equal(2, sub.Parts.Count);
        Assert.Equal("1.1.1.1", sub.Parts[0].Code);
        Assert.Contains("classe, instance", sub.Parts[0].RequiredTopics);
        Assert.Single(parsed.Chapters[0].SubChapters[1].Parts);
    }

    [Fact]
    public void RejectsMissingSubchapterParts()
    {
        var raw = """
            @0.1 Status :
            PLAN_READY
            @0.2 Chapters :
            1
            @0.3 A propos :
            But.
            @1 PLAN DU COURS :
            @1.1 Chapitre
            @1.1.1 Sous-chapitre
            Objectifs : apprendre.
            """;
        var parsed = CourseResponseParser.Parse(raw);
        Assert.Empty(parsed.Chapters[0].SubChapters[0].Parts);
    }

    [Theory]
    [InlineData("SUBCHAPTER_CONTINUES")]
    [InlineData("SUBCHAPTER_COMPLETE")]
    public void ParsesSubchapterSegment(string status)
    {
        var raw = $$"""
            @0.1 Status :
            {{status}}
            @0.2 Chapter :
            2
            @0.3 SubChapter :
            2.3
            @0.4 Segment :
            4
            @0.5 Title :
            Analyse approfondie
            @0.6 Content :
            Développement pédagogique détaillé.
            """;
        var parsed = CourseResponseParser.Parse(raw);
        Assert.Equal(status, parsed.Status);
        Assert.Equal(2, parsed.Chapter);
        Assert.Equal(3, parsed.SubChapter);
        Assert.Equal(4, parsed.Segment);
        Assert.Equal("Analyse approfondie", parsed.Title);
    }

    [Fact]
    public void PlanRejectsChapterCountMismatch()
    {
        var raw = """
            @0.1 Status :
            PLAN_READY
            @0.2 Chapters :
            2
            @0.3 A propos :
            But.
            @1 PLAN DU COURS :
            @1.1 Chapitre unique
            @1.1.1 Sous-chapitre
            @1.1.1.1 Partie
            """;
        Assert.Throws<ContentProviderException>(() => CourseResponseParser.Parse(raw));
    }

    [Fact]
    public void PlanPromptIncludesUserSelectedLevelAndHierarchicalContract()
    {
        var prompt = CoursePromptBuilder.BuildPlanPrompt("Architecture logicielle", "Master 2");
        Assert.Contains("Master 2", prompt);
        Assert.Contains("@1.N.M.P", prompt);
        Assert.Contains("architecte pédagogique universitaire", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SubchapterPromptDefinesTeachingResponsibilityAndCompletion()
    {
        var chapter = new PlannedChapter(1, "Fondements", "Comprendre", []);
        var sub = new PlannedSubChapter("1.1.1", "Classes", "Maîtriser les classes", "Bases C#", [
            new PlannedPart("1.1.1.1", "Définition", "Comprendre le concept", "classe, instance")
        ]);
        var prompt = CoursePromptBuilder.BuildSubChapterPrompt(
            "C#", "Licence 1", "Étudiants", chapter, sub, "", 1, false);
        Assert.Contains("Tu n'es ni un résumeur", prompt);
        Assert.Contains("SUBCHAPTER_COMPLETE", prompt);
        Assert.Contains("Licence 1", prompt);
    }
}
