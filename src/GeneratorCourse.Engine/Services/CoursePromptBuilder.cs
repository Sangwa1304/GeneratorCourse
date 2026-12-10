namespace GeneratorCourse.Engine.Services;

public static class CoursePromptBuilder
{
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
        string validatedPlan,
        int segmentNumber,
        string currentChapterAccumulatedContent,
        string context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chapterNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(chapterTitle);
        ArgumentException.ThrowIfNullOrWhiteSpace(validatedPlan);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(segmentNumber);

        var accumulated = string.IsNullOrWhiteSpace(currentChapterAccumulatedContent)
            ? "Aucun contenu déjà rédigé pour ce chapitre (premier segment)."
            : currentChapterAccumulatedContent.Trim();

        var sessionContext = string.IsNullOrWhiteSpace(context)
            ? "Aucun contexte complémentaire."
            : context.Trim();

        return $$"""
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
            <contenu Markdown du segment>

            RÈGLES DE RÉDACTION
            - Utilise "CHAPTER_CONTINUES" s'il reste des sous-chapitres ou des explications à développer pour ce chapitre.
            - Utilise "CHAPTER_COMPLETE" uniquement lorsque l'intégralité du chapitre {{chapterNumber}} et de ses sous-chapitres est terminée.
            - Ne répète pas ce qui figure déjà dans le contenu accumulé du chapitre courant ; poursuis la rédaction de manière fluide.
            - Ne mets aucun marqueur "@0" à l'intérieur de "@0.5 Content :".
            - Développe des explications claires, structurées, avec des exemples concrets et précis.

            SUJET GLOBAL :
            <<<{{subject.Trim()}}>>>

            CONTEXTE ET MÉMOIRE DU COURS :
            <<<{{sessionContext}}>>>

            PLAN VALIDÉ À RESPECTER :
            <<<{{validatedPlan.Trim()}}>>>

            CONTENU DÉJÀ RÉDIGÉ DU CHAPITRE COURANT (SEGMENT PRÉCÉDENT) :
            <<<{{accumulated}}>>>
            """;
    }
}