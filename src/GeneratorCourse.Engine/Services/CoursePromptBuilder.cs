namespace GeneratorCourse.Engine.Services;

public static class CoursePromptBuilder
{
    private const int MaxChapterPromptCharacters = 7_100;

    public static string BuildPlanPrompt(string subject)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        return $$"""
            RÔLE
            Tu es un concepteur pédagogique expert. Tu construis un cours structuré, progressif,
            rigoureux et exploitable en Markdown. Réponds en français.

            OBJECTIF
            Produire uniquement le plan détaillé d'un cours sur le sujet ci-dessous.

            CONTRAT DE SORTIE STRICT
            Retourne uniquement le document suivant. Respecte exactement les marqueurs
            et leur syntaxe Markdown. Aucun texte avant ou après, respecte cette forme :
            # @0 COURSE GENERATION RESPONSE :
            ## @0.1 Status :
            PLAN_READY

            ## @0.2 Chapters :
            <nombre de chapitres>

            ## @0.3 A propos :
            <le but du cours>

            # @1 PLAN DU COURS :
            ## @1.1 (le nom du chapitre):
            objectifs de la branche

            ### @1.1.1 (le nom du sous chapitre):
            objectifs du sous branches

            NB : Le nombre de chapitres doit être égal au nombre indiqué dans (@0.2).
            NB : Le nombre de sous-chapitres est indépendant d'un chapitre à l'autre.
            RÈGLES :
            - Ne mets aucun marqueur @0 dans le contenu.
            - Le plan doit être suffisamment détaillé.

            SUJET : "{{subject.Trim()}}"
            """;
    }

    public static string BuildChapterPrompt(
        string subject,
        int chapterNumber,
        string chapterTitle,
        string chapterProgress,
        int segmentNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chapterNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(chapterTitle);
        ArgumentException.ThrowIfNullOrWhiteSpace(chapterProgress);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(segmentNumber);

        var prompt = $$"""
            RÔLE
            Tu es un auteur pédagogique expert. Tu rédiges le contenu complet, approfondi
            et directement exploitable en Markdown d'un chapitre de cours en français.

            OBJECTIF
            Rédiger le segment {{segmentNumber}} du chapitre {{chapterNumber}} (« {{chapterTitle.Trim()}} »)
            en couvrant fidèlement ses sous-chapitres prévus dans le plan validé.

            CONTRAT DE SORTIE STRICT
            Retourne uniquement le document suivant. Respecte exactement les marqueurs
            et leur syntaxe Markdown. Aucun texte avant ou après :
            # @0 COURSE GENERATION RESPONSE :
            ## @0.1 Status :
            CHAPTER_CONTINUES ou CHAPTER_COMPLETE

            ## @0.2 Chapter :
            {{chapterNumber}}

            ## @0.3 Segment :
            {{segmentNumber}}

            ## @0.4 Title :
            {{chapterTitle.Trim()}}

            ## @0.5 Content :
            <contenu Markdown du segment, ecris le proprement et bien mise en forme parce que cela sera utiliser dans un format pdf>

            RÈGLES DE RÉDACTION
            - Utilise "CHAPTER_CONTINUES" s'il reste des sous-chapitres ou des explications à développer pour ce chapitre.
            - Utilise "CHAPTER_COMPLETE" uniquement lorsque l'intégralité du chapitre {{chapterNumber}} et de ses sous-chapitres est terminée.
            - Ne mets aucun marqueur "@0" à l'intérieur de "@0.5 Content :".
            - Développe des explications claires, structurées, avec des exemples concrets et précis.
            - Couvre chaque sous-chapitre et chacun de ses objectifs avant de retourner CHAPTER_COMPLETE.
            - Les éléments marqués TERMINÉ sont déjà couverts : ne les rédige pas à nouveau.
            - Les éléments marqués À TRAITER doivent être développés dans ce segment ou un segment suivant.

            SUJET GLOBAL :
            <<<{{subject.Trim()}}>>>

            PLAN ET ÉTAT D'AVANCEMENT DU CHAPITRE ACTIF :
            <<<{{chapterProgress.Trim()}}>>>
            """;

        return prompt.Length <= MaxChapterPromptCharacters
            ? prompt
            : prompt[..MaxChapterPromptCharacters];
    }
}